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
    private CancellationTokenSource? _profileRefreshLoopCancellation;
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
        _capture.ProtocolRecordObserved += OnProtocolRecordObserved;
    }

    public event Action<Aion2RuntimeSnapshot>? SnapshotChanged;
    public event Action<ushort, int, DateTimeOffset>? ProtocolRecordObserved;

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
        CancellationTokenSource refreshLoop;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_started)
            {
                return;
            }

            _started = true;
            refreshLoop = new CancellationTokenSource();
            _profileRefreshLoopCancellation = refreshLoop;
        }

        _ = Task.Run(StartCaptureSafely);
        _ = Task.Run(() => RefreshProfileLoopAsync(refreshLoop));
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
                CurrentMapId = null,
                CurrentMapContentCode = null,
                PartySize = null,
                PartyCapacity = null,
                SessionDataUpdatedAtUtc = null,
                ItemLevel = null,
                CombatPower = null,
                PlayerActivity = null,
                ApiMessage = message
            };
            updated = _current;
        }

        pending?.Cancel();
        SnapshotChanged?.Invoke(updated);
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

    public async Task RefreshNowAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_started)
            {
                throw new InvalidOperationException("Захоплення AION 2 ще не запущено.");
            }
        }

        // Re-arm passive capture and discard stale TCP reassembly state.
        // This does not force the game server to resend a map or identity record.
        await Task.Run(_capture.Restart, cancellationToken).ConfigureAwait(false);

        Aion2CharacterIdentity? identity;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            identity = _current.Identity;
        }

        if (identity is not null)
        {
            _api.InvalidateCharacterCache();
            await LoadProfileAsync(identity, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task RefreshProfileLoopAsync(CancellationTokenSource refreshLoop)
    {
        var cancellationToken = refreshLoop.Token;
        using var timer = new PeriodicTimer(ProfileRefreshInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                Aion2CharacterIdentity? identity;
                lock (_gate)
                {
                    if (_disposed || !_started)
                    {
                        return;
                    }

                    identity = _current.Identity;
                }

                // Refresh public profile data on a clock, not only when the game
                // happens to repeat its self-info packet (often after a zone change).
                if (identity is null)
                {
                    continue;
                }

                _api.InvalidateCharacterCache();
                await LoadProfileAsync(identity, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Normal shutdown or capture restart.
        }
        finally
        {
            refreshLoop.Dispose();
        }
    }

    private void OnProtocolRecordObserved(ushort opcode, int frameLength, DateTimeOffset observedAtUtc)
    {
        ProtocolRecordObserved?.Invoke(opcode, frameLength, observedAtUtc);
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
            var mapChanged =
                update.MapId is int newMapId &&
                newMapId != _current.CurrentMapId;

            var contentTypeChanged =
                update.MapContentCode is byte newContentCode &&
                newContentCode != _current.CurrentMapContentCode;

            var mapContextChanged = mapChanged || contentTypeChanged;
            var nextMapId = update.MapId ?? _current.CurrentMapId;
            var nextContentCode = update.MapContentCode ?? (mapChanged
                ? null
                : _current.CurrentMapContentCode);

            var playerActivity = update.ClearPlayerActivity || mapContextChanged
                ? null
                : update.PlayerActivity ?? _current.PlayerActivity;

            // Gathering packets are emitted for resource-node interactions. Do not
            // advertise that activity while the player is inside an instance/dungeon.
            if (playerActivity?.Kind == Aion2PlayerActivityKind.Gathering &&
                Aion2MapCatalog.IsDungeonOrInstance(nextMapId, nextContentCode))
            {
                playerActivity = null;
            }

            updated = _current with
            {
                CurrentMapId = nextMapId,
                CurrentMapContentCode = nextContentCode,
                PartySize = update.ClearParty ? null : update.PartySize ?? _current.PartySize,
                PartyCapacity = update.ClearParty ? null : update.PartyCapacity ?? _current.PartyCapacity,
                // A roster without our own row must not erase a previously known value.
                ItemLevel = update.ItemLevel ?? _current.ItemLevel,
                CombatPower = update.CombatPower ?? _current.CombatPower,
                SessionDataUpdatedAtUtc = update.ObservedAtUtc,
                PlayerActivity = playerActivity
            };
            _current = updated;
        }

        SnapshotChanged?.Invoke(updated);
    }

    private void OnIdentityDetected(Aion2CharacterIdentity identity)
    {
        var identityKey = $"{identity.CharacterName}|{identity.ServerId}|{identity.ClassId}";
        Aion2RuntimeSnapshot? updated = null;

        lock (_gate)
        {
            if (_current.Identity is { } active &&
                string.Equals(_lastIdentityKey, identityKey, StringComparison.Ordinal))
            {
                // Repeated self-info records are common. Keep the session start, map and
                // activity; only refresh the public profile when it is due.
                var now = DateTimeOffset.UtcNow;
                if (now - _lastProfileAttemptUtc < FailedRetryInterval ||
                    (_current.ApiData is { } data && now - data.RetrievedAtUtc < ProfileRefreshInterval))
                {
                    return;
                }

                identity = active;
            }
            else
            {
                _lastIdentityKey = identityKey;
                // The current map belongs to the game client session, not to a character.
                // Keep it across alt switches until a new map-load record arrives.
                updated = _current.WithNewCharacter(identity);
                _current = updated;
            }
        }

        if (updated is not null)
        {
            SnapshotChanged?.Invoke(updated);
        }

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
                ApiMessage = "Додаткові дані персонажа оновлено."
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
        catch (Exception exception)
        {
            // Includes HTTP timeouts, which would otherwise be lost in this background task.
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
        CancellationTokenSource? refreshLoop;
        lock (_gate)
        {
            if (!_started)
            {
                return;
            }

            _started = false;
            pending = _profileCancellation;
            _profileCancellation = null;
            refreshLoop = _profileRefreshLoopCancellation;
            _profileRefreshLoopCancellation = null;
        }

        pending?.Cancel();
        refreshLoop?.Cancel();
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
        _capture.ProtocolRecordObserved -= OnProtocolRecordObserved;
        _capture.Dispose();
        _api.Dispose();
    }
}
