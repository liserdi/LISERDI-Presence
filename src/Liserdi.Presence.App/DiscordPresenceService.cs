using System.IO;
using System.Text.Json;
using Liserdi.Presence.Aion2.Models;

namespace Liserdi.Presence.App;

internal sealed class DiscordPresenceService : IAsyncDisposable
{
    // Re-sending the same activity (with the same start time) detects a restarted Discord.
    private static readonly TimeSpan RepublishInterval = TimeSpan.FromSeconds(60);

    private DiscordIpcClient? _client;
    private string? _publishedStateKey;
    private string? _sessionIdentityKey;
    private DateTimeOffset? _sessionStartedAtUtc;
    private DateTimeOffset _retryAfter = DateTimeOffset.MinValue;
    private DateTimeOffset _publishedAtUtc = DateTimeOffset.MinValue;
    private bool _republishDue;

    public string Status { get; private set; } = "Підключаюся до Discord…";

    public bool IsConnected => _client?.IsConnected == true;

    public Task CheckConnectionAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _republishDue = _publishedStateKey is not null &&
            DateTimeOffset.UtcNow - _publishedAtUtc >= RepublishInterval;
        return Task.CompletedTask;
    }

    public async Task RefreshAsync(
        Aion2RuntimeSnapshot snapshot,
        PresenceSettings settings,
        CancellationToken cancellationToken = default)
    {
        var identity = snapshot.Identity;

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
                _client = await DiscordIpcClient.ConnectAsync(DiscordApplication.ApplicationId, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception) when (
                exception is IOException or UnauthorizedAccessException or TimeoutException
                    or OperationCanceledException)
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
                    exception is IOException or TimeoutException or JsonException or OperationCanceledException)
                {
                    await DropConnectionAsync().ConfigureAwait(false);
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
        if (!_republishDue && string.Equals(_publishedStateKey, stateKey, StringComparison.Ordinal))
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
            _publishedAtUtc = DateTimeOffset.UtcNow;
            _republishDue = false;
            Status = $"Discord підключено · {identity.ClassNameUk}";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is IOException or TimeoutException or JsonException or OperationCanceledException)
        {
            // A response timeout leaves an unread frame in the pipe, so reconnect.
            await DropConnectionAsync().ConfigureAwait(false);
        }
    }

    private async Task DropConnectionAsync()
    {
        await DisconnectAsync().ConfigureAwait(false);
        _retryAfter = DateTimeOffset.UtcNow.AddSeconds(5);
        Status = "Втрачено зв’язок із Discord. Перепідключаюся…";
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
            settings.ShowCombatPower ? snapshot.EffectiveCombatPower?.ToString() : string.Empty,
            settings.ShowItemLevel ? snapshot.EffectiveItemLevel?.ToString() : string.Empty,
            settings.ShowFaction ? apiData?.FactionName : string.Empty,
            settings.ShowLegion ? apiData?.LegionName : string.Empty,
            settings.ShowLocation
                ? $"{snapshot.CurrentMapId}:{snapshot.CurrentMapContentCode}:{snapshot.LocationLabelUk}"
                : string.Empty,
            snapshot.ActivePlayerActivity?.Kind.ToString() ?? string.Empty,
            settings.ShowPartySize ? snapshot.PartySize?.ToString() : string.Empty,
            settings.ShowCharacterLevel ? apiData?.CharacterLevel?.ToString() : string.Empty,
            settings.ShowRegion ? identity.Region : string.Empty,
            settings.ShowClassIcon,
            settings.ShowSessionTimer);
    }

    private async Task DisconnectAsync()
    {
        if (_client is not null)
        {
            await _client.DisposeAsync().ConfigureAwait(false);
            _client = null;
        }

        _publishedStateKey = null;
        _republishDue = false;
    }

    public async ValueTask DisposeAsync()
    {
        if (_client is not null)
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                await _client.ClearPresenceAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (Exception exception) when (
                exception is IOException or OperationCanceledException or TimeoutException)
            {
                // Clearing is best-effort when Discord is closing or unavailable.
            }
        }

        await DisconnectAsync().ConfigureAwait(false);
    }
}
