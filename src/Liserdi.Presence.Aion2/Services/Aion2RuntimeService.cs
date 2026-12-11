using Liserdi.Presence.Aion2.Capture;
using Liserdi.Presence.Aion2.Models;

namespace Liserdi.Presence.Aion2.Services;

/// <summary>
/// Coordinates passive session identification with read-only public profile enrichment.
/// The application receives immutable snapshots and never talks directly to Npcap or HTTP.
/// </summary>
public sealed class Aion2RuntimeService : IDisposable
{
    private static readonly TimeSpan ProfileRefreshInterval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan FailedRetryInterval = TimeSpan.FromSeconds(30);

    private readonly object _gate = new();
    private readonly NpcapCaptureService _capture;
    private readonly Aion2PublicApiClient _api;
    private Aion2RuntimeSnapshot _current = Aion2RuntimeSnapshot.Initial;
    private CancellationTokenSource? _profileCancellation;
    private string? _lastIdentityKey;
    private DateTimeOffset _lastProfileAttemptUtc = DateTimeOffset.MinValue;
    private bool _started;
    private bool _disposed;

    public Aion2RuntimeService(
        NpcapCaptureService? capture = null,
        Aion2PublicApiClient? api = null)
    {
        _capture = capture ?? new NpcapCaptureService();
        _api = api ?? new Aion2PublicApiClient();

        _capture.StatusChanged += OnCaptureStatusChanged;
        _capture.IdentityDetected += OnIdentityDetected;
        _capture.SessionDataDetected += OnSessionDataDetected;
    }

    public event Action<Aion2RuntimeSnapshot>? SnapshotChanged;

    public Aion2RuntimeSnapshot CurrentSnapshot
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    public void Start()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_started)
            {
                return;
            }

            _started = true;
        }

        _ = Task.Run(StartCaptureSafely);
    }

    private void StartCaptureSafely()
    {
        try
        {
            _capture.Start();
        }
        catch (Exception exception)
        {
            OnCaptureStatusChanged(new NpcapCaptureStatus(
                NpcapCaptureState.Error,
                $"Не вдалося запустити захоплення Npcap: {exception.Message}",
                0));
        }
    }

    public void ClearActiveCharacter(string message = "Очікую на активного персонажа AION 2.")
    {
        CancellationTokenSource? pending;
        Aion2RuntimeSnapshot updated;

        lock (_gate)
        {
            if (_current.Identity is null)
            {
                return;
            }

            pending = _profileCancellation;
            _profileCancellation = null;
            _lastIdentityKey = null;
            _current = _current with
            {
                Identity = null,
                ApiData = null,
                DaevanionBoards = [],
                CurrentMapId = null,
                PartySize = null,
                SessionDataUpdatedAtUtc = null,
                ItemLevel = null,
                ApiMessage = message
            };
            updated = _current;
        }

        pending?.Cancel();
        SnapshotChanged?.Invoke(updated);
    }

    public async Task LoadAllDaevanionBoardsAsync(CancellationToken cancellationToken = default)
    {
        Aion2CharacterIdentity? identity;
        Aion2ApiCharacterData? apiData;
        lock (_gate)
        {
            identity = _current.Identity;
            apiData = _current.ApiData;
        }

        if (identity is null || apiData is null)
        {
            return;
        }

        PublishForIdentity(identity, snapshot => snapshot with
        {
            ApiMessage = "Завантажую всі дошки Деавайоніону. Це може потребувати кількох запитів…"
        });

        try
        {
            var boards = await _api.GetAllDaevanionBoardsAsync(apiData, cancellationToken)
                .ConfigureAwait(false);
            PublishForIdentity(identity, snapshot => snapshot with
            {
                DaevanionBoards = boards,
                ApiMessage = $"Завантажено дошки Деавайоніону: {boards.Count}."
            });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Aion2ApiException exception)
        {
            PublishForIdentity(identity, snapshot => snapshot with
            {
                ApiMessage = $"Не вдалося завантажити дошки Деавайоніону: {exception.Message}"
            });
            throw;
        }
    }

    public Task RefreshApiAsync(CancellationToken cancellationToken = default)
    {
        Aion2CharacterIdentity? identity;
        lock (_gate)
        {
            identity = _current.Identity;
        }

        if (identity is null)
        {
            return Task.CompletedTask;
        }

        _api.InvalidateCharacterCache();
        return LoadProfileAsync(identity, cancellationToken);
    }

    private void OnCaptureStatusChanged(NpcapCaptureStatus status)
    {
        Aion2RuntimeSnapshot updated;
        lock (_gate)
        {
            updated = _current with { CaptureStatus = status };
            _current = updated;
        }

        SnapshotChanged?.Invoke(updated);
    }

    private void OnSessionDataDetected(Aion2SessionDataUpdate update)
    {
        Aion2RuntimeSnapshot updated;
        lock (_gate)
        {
            updated = _current with
            {
                CurrentMapId = update.MapId ?? _current.CurrentMapId,
                PartySize = update.PartySize ?? _current.PartySize,
                ItemLevel = update.PartySize is not null ? update.ItemLevel : _current.ItemLevel,
                SessionDataUpdatedAtUtc = update.ObservedAtUtc
            };
            _current = updated;
        }

        SnapshotChanged?.Invoke(updated);
    }

    private void OnIdentityDetected(Aion2CharacterIdentity identity)
    {
        var identityKey = $"{identity.CharacterName}|{identity.ServerId}|{identity.ClassId}";
        Aion2RuntimeSnapshot updated;

        lock (_gate)
        {
            if (string.Equals(_lastIdentityKey, identityKey, StringComparison.Ordinal))
            {
                if (_current.ApiData is not null &&
                    DateTimeOffset.UtcNow - _current.ApiData.RetrievedAtUtc < ProfileRefreshInterval)
                {
                    return;
                }

                if (_current.ApiData is null &&
                    DateTimeOffset.UtcNow - _lastProfileAttemptUtc < FailedRetryInterval)
                {
                    // Repeated self-info records are common. Do not emit duplicate UI updates or API requests.
                    return;
                }
            }

            _lastIdentityKey = identityKey;
            updated = _current with
            {
                Identity = identity,
                ApiData = null,
                DaevanionBoards = [],
                CurrentMapId = null,
                PartySize = null,
                SessionDataUpdatedAtUtc = null,
                ItemLevel = null,
                ApiMessage = "Персонажа визначено. Завантажую публічний профіль NCSOFT…"
            };
            _current = updated;
        }

        SnapshotChanged?.Invoke(updated);
        _ = LoadProfileAsync(identity, CancellationToken.None);
    }

    private async Task LoadProfileAsync(
        Aion2CharacterIdentity identity,
        CancellationToken cancellationToken)
    {
        CancellationTokenSource linked;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _profileCancellation?.Cancel();
            // The previous request owns and disposes its token source in its own finally block.
            linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _profileCancellation = linked;
            _lastProfileAttemptUtc = DateTimeOffset.UtcNow;
        }

        try
        {
            var data = await _api.GetCharacterAsync(identity, linked.Token).ConfigureAwait(false);
            PublishForIdentity(identity, snapshot => snapshot with
            {
                ApiData = data,
                ApiMessage = "Профіль, характеристики та спорядження оновлено."
            });
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        {
            // A character switch or application shutdown cancelled this request.
        }
        catch (Aion2ApiException exception)
        {
            PublishForIdentity(identity, snapshot => snapshot with
            {
                ApiMessage = $"Не вдалося оновити профіль: {exception.Message}"
            });
        }
        catch (HttpRequestException exception)
        {
            PublishForIdentity(identity, snapshot => snapshot with
            {
                ApiMessage = $"Немає зв'язку з API NCSOFT: {exception.Message}"
            });
        }
        finally
        {
            lock (_gate)
            {
                if (ReferenceEquals(_profileCancellation, linked))
                {
                    _profileCancellation = null;
                }
            }

            linked.Dispose();
        }
    }

    private void PublishForIdentity(
        Aion2CharacterIdentity identity,
        Func<Aion2RuntimeSnapshot, Aion2RuntimeSnapshot> update)
    {
        Aion2RuntimeSnapshot? updated = null;

        lock (_gate)
        {
            if (_disposed || _current.Identity is null ||
                !string.Equals(_current.Identity.CharacterName, identity.CharacterName, StringComparison.Ordinal) ||
                !string.Equals(_current.Identity.ServerId, identity.ServerId, StringComparison.Ordinal) ||
                !string.Equals(_current.Identity.ClassId, identity.ClassId, StringComparison.Ordinal))
            {
                return;
            }

            _current = update(_current);
            updated = _current;
        }

        SnapshotChanged?.Invoke(updated);
    }

    public void Stop()
    {
        CancellationTokenSource? pending;
        lock (_gate)
        {
            if (!_started)
            {
                return;
            }

            _started = false;
            pending = _profileCancellation;
            _profileCancellation = null;
        }

        pending?.Cancel();
        _capture.Stop();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        Stop();
        _capture.StatusChanged -= OnCaptureStatusChanged;
        _capture.IdentityDetected -= OnIdentityDetected;
        _capture.SessionDataDetected -= OnSessionDataDetected;
        _capture.Dispose();
        _api.Dispose();
    }
}
