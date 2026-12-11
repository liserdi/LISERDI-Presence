using System.IO;
using System.Text.Json;
using Liserdi.Presence.Core.Models;

namespace Liserdi.Presence.App;

internal sealed class DiscordPresenceService : IAsyncDisposable
{
    private DiscordIpcClient? _client;
    private string? _applicationId;
    private DateTimeOffset? _publishedSessionStart;
    private DateTimeOffset _lastPublishedAt = DateTimeOffset.MinValue;
    private DateTimeOffset _retryAfter = DateTimeOffset.MinValue;

    public string Status { get; private set; } = "Потрібен Application ID.";

    public async Task RefreshAsync(
        string applicationId,
        GameSessionSnapshot snapshot,
        CancellationToken cancellationToken = default)
    {
        if (!snapshot.IsRunning || snapshot.StartedAt is null)
        {
            await ClearAndDisconnectAsync(cancellationToken).ConfigureAwait(false);
            Status = "Очікую запуску AION 2.";
            return;
        }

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
                _publishedSessionStart = null;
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

        var now = DateTimeOffset.UtcNow;
        var sessionStartedAt = snapshot.StartedAt.Value;
        var shouldPublish = _publishedSessionStart != sessionStartedAt ||
                            now - _lastPublishedAt >= TimeSpan.FromSeconds(30);

        if (!shouldPublish)
        {
            Status = "Підключено · AION 2 відображається у профілі Discord.";
            return;
        }

        try
        {
            await _client!.SetAion2PresenceAsync(sessionStartedAt, cancellationToken)
                .ConfigureAwait(false);

            _publishedSessionStart = sessionStartedAt;
            _lastPublishedAt = now;
            Status = "Підключено · AION 2 відображається у профілі Discord.";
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
        _publishedSessionStart = null;
        _lastPublishedAt = DateTimeOffset.MinValue;
        _retryAfter = DateTimeOffset.MinValue;
    }

    private async Task DisconnectAsync()
    {
        if (_client is not null)
        {
            await _client.DisposeAsync().ConfigureAwait(false);
            _client = null;
        }

        _publishedSessionStart = null;
        _lastPublishedAt = DateTimeOffset.MinValue;
    }

    public async ValueTask DisposeAsync()
    {
        await ClearAndDisconnectAsync(CancellationToken.None).ConfigureAwait(false);
    }
}
