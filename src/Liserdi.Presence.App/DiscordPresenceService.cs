using System.IO;
using System.Text.Json;
using Liserdi.Presence.Aion2.Models;

namespace Liserdi.Presence.App;

internal sealed class DiscordPresenceService : IAsyncDisposable
{
    private DiscordIpcClient? _client;
    private string? _applicationId;
    private string? _publishedStateKey;
    private string? _sessionIdentityKey;
    private DateTimeOffset? _sessionStartedAtUtc;
    private DateTimeOffset _retryAfter = DateTimeOffset.MinValue;
    private DateTimeOffset _lastIpcProbeAtUtc = DateTimeOffset.MinValue;

    public string Status { get; private set; } = "Потрібен Application ID.";

    public bool IsConnected => _client?.IsConnected == true;

    public async Task CheckConnectionAsync(CancellationToken cancellationToken = default)
    {
        if (_client is null ||
            DateTimeOffset.UtcNow - _lastIpcProbeAtUtc < TimeSpan.FromSeconds(10))
        {
            return;
        }

        try
        {
            await _client.PingAsync(cancellationToken).ConfigureAwait(false);
            _lastIpcProbeAtUtc = DateTimeOffset.UtcNow;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is IOException or TimeoutException or JsonException)
        {
            await DisconnectAsync().ConfigureAwait(false);
            _retryAfter = DateTimeOffset.UtcNow.AddSeconds(5);
            Status = $"Втрачено зв’язок із Discord. Перепідключаюся… ({exception.Message})";
        }
    }

    public async Task RefreshAsync(
        string applicationId,
        Aion2RuntimeSnapshot snapshot,
        PresenceSettings settings,
        CancellationToken cancellationToken = default)
    {
        var identity = snapshot.Identity;

        if (!PresenceSettingsStore.IsValidApplicationId(applicationId))
        {
            await ClearAndDisconnectAsync(cancellationToken).ConfigureAwait(false);
            Status = "Вкажи Application ID із Discord Developer Portal.";
            return;
        }

        if (!string.Equals(_applicationId, applicationId, StringComparison.Ordinal))
        {
            await ClearAndDisconnectAsync(cancellationToken).ConfigureAwait(false);
            _applicationId = applicationId;
            _retryAfter = DateTimeOffset.MinValue;
        }

        if (_client is { IsConnected: false })
        {
            await DisconnectAsync().ConfigureAwait(false);
        }

        if (_client is null)
        {
            if (DateTimeOffset.UtcNow < _retryAfter)
            {
                return;
            }

            try
            {
                _client = await DiscordIpcClient.ConnectAsync(applicationId, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception) when (
                exception is IOException or UnauthorizedAccessException or TimeoutException)
            {
                _retryAfter = DateTimeOffset.UtcNow.AddSeconds(5);
                Status = exception is DiscordRpcException
                    ? $"Discord: {exception.Message}"
                    : "Не бачу Discord Desktop. Запусти Discord — повторю підключення автоматично.";
                return;
            }
        }

        if (identity is null)
        {
            _sessionIdentityKey = null;
            _sessionStartedAtUtc = null;

            if (_publishedStateKey is not null && _client is not null)
            {
                try
                {
                    await _client.ClearPresenceAsync(cancellationToken).ConfigureAwait(false);
                    _publishedStateKey = null;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception) when (
                    exception is IOException or TimeoutException or JsonException)
                {
                    await DisconnectAsync().ConfigureAwait(false);
                    _retryAfter = DateTimeOffset.UtcNow.AddSeconds(5);
                    Status = "Втрачено зв’язок із Discord. Перепідключаюся…";
                    return;
                }
            }

            Status = "Discord підключено · очікую на активну сесію AION 2.";
            return;
        }

        var identityKey = $"{identity.CharacterName}|{identity.ServerId}|{identity.ClassId}";
        if (!string.Equals(_sessionIdentityKey, identityKey, StringComparison.Ordinal))
        {
            _sessionIdentityKey = identityKey;
            _sessionStartedAtUtc = identity.DetectedAtUtc;
        }

        var sessionStartedAtUtc = _sessionStartedAtUtc ?? identity.DetectedAtUtc;
        var stateKey = BuildStateKey(snapshot, settings);
        if (string.Equals(_publishedStateKey, stateKey, StringComparison.Ordinal))
        {
            Status = $"Discord підключено · {identity.ClassNameUk}";
            return;
        }

        try
        {
            await _client!.SetAion2PresenceAsync(
                    snapshot,
                    settings,
                    sessionStartedAtUtc,
                    cancellationToken)
                .ConfigureAwait(false);

            _publishedStateKey = stateKey;
            Status = $"Discord підключено · {identity.ClassNameUk}";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is IOException or TimeoutException or JsonException)
        {
            await DisconnectAsync().ConfigureAwait(false);
            _retryAfter = DateTimeOffset.UtcNow.AddSeconds(5);
            Status = $"Втрачено зв'язок із Discord. Перепідключаюся… ({exception.Message})";
        }
    }

    private static string BuildStateKey(
        Aion2RuntimeSnapshot snapshot,
        PresenceSettings settings)
    {
        var identity = snapshot.Identity!;
        var apiData = snapshot.ApiData;

        return string.Join(
            "|",
            identity.CharacterName,
            identity.ServerId,
            identity.ClassId,
            settings.ShowCharacterName ? identity.CharacterName : string.Empty,
            settings.ShowServer ? apiData?.ServerName : string.Empty,
            settings.ShowCombatPower ? apiData?.CombatPower?.ToString() : string.Empty,
            settings.ShowItemLevel ? snapshot.EffectiveItemLevel?.ToString() : string.Empty,
            settings.ShowFaction ? apiData?.FactionName : string.Empty,
            settings.ShowLocation ? snapshot.CurrentMapId?.ToString() : string.Empty,
            snapshot.ActivePlayerActivity?.Kind.ToString() ?? string.Empty,
            settings.ShowPartySize ? snapshot.PartySize?.ToString() : string.Empty,
            settings.ShowCharacterLevel ? apiData?.CharacterLevel?.ToString() : string.Empty,
            settings.ShowRegion ? identity.Region : string.Empty,
            settings.ShowClassIcon,
            settings.ShowSessionTimer);
    }

    private async Task ClearAndDisconnectAsync(CancellationToken cancellationToken)
    {
        if (_client is not null)
        {
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(1));
                await _client.ClearPresenceAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (Exception exception) when (
                exception is IOException or OperationCanceledException or TimeoutException)
            {
                // Clearing is best-effort when Discord is closing or unavailable.
            }
        }

        await DisconnectAsync().ConfigureAwait(false);
        _applicationId = null;
        _publishedStateKey = null;
        _retryAfter = DateTimeOffset.MinValue;
    }

    private async Task DisconnectAsync()
    {
        if (_client is not null)
        {
            await _client.DisposeAsync().ConfigureAwait(false);
            _client = null;
        }

        _publishedStateKey = null;
        _lastIpcProbeAtUtc = DateTimeOffset.MinValue;
    }

    public async ValueTask DisposeAsync()
    {
        await ClearAndDisconnectAsync(CancellationToken.None).ConfigureAwait(false);
    }
}
