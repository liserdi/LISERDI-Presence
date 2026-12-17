using Liserdi.Presence.Aion2.Models;
using System.Buffers.Binary;
using System.IO;
using System.IO.Pipes;
using System.Text.Json;

namespace Liserdi.Presence.App;

/// <summary>
/// Minimal Discord desktop IPC client for Rich Presence only.
/// It never requests OAuth scopes or reads Discord account data.
/// </summary>
internal sealed class DiscordIpcClient : IAsyncDisposable
{
    private const int RpcVersion = 1;
    private const int HandshakeOpcode = 0;
    private const int FrameOpcode = 1;
    private const int CloseOpcode = 2;
    private const int PingOpcode = 3;
    private const int PongOpcode = 4;
    private const int MaximumPayloadLength = 1024 * 1024;

    private readonly NamedPipeClientStream _pipe;

    private DiscordIpcClient(NamedPipeClientStream pipe) => _pipe = pipe;

    public bool IsConnected => _pipe.IsConnected;

    public static async Task<DiscordIpcClient> ConnectAsync(
        string applicationId,
        CancellationToken cancellationToken)
    {
        Exception? lastError = null;

        for (var index = 0; index < 10; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var pipe = new NamedPipeClientStream(
                ".",
                $"discord-ipc-{index}",
                PipeDirection.InOut,
                PipeOptions.Asynchronous);

            try
            {
                using (var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    connectTimeout.CancelAfter(TimeSpan.FromMilliseconds(350));
                    await pipe.ConnectAsync(connectTimeout.Token).ConfigureAwait(false);
                }

                await WriteFrameAsync(
                    pipe,
                    HandshakeOpcode,
                    new { v = RpcVersion, client_id = applicationId },
                    cancellationToken).ConfigureAwait(false);

                using var handshakeTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                handshakeTimeout.CancelAfter(TimeSpan.FromSeconds(3));

                var handshake = await ReadProtocolFrameAsync(pipe, handshakeTimeout.Token).ConfigureAwait(false);
                if (handshake.Opcode != FrameOpcode)
                {
                    throw new IOException("Discord повернув неочікувану відповідь на handshake.");
                }

                ThrowIfRpcError(handshake.Payload);

                using var document = JsonDocument.Parse(handshake.Payload);
                var eventName = document.RootElement.TryGetProperty("evt", out var eventElement)
                    ? eventElement.GetString()
                    : null;

                if (!string.Equals(eventName, "READY", StringComparison.Ordinal))
                {
                    throw new IOException("Discord не підтвердив готовність Rich Presence.");
                }

                return new DiscordIpcClient(pipe);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                lastError = new TimeoutException("Час очікування Discord IPC вичерпано.");
                pipe.Dispose();
            }
            catch (DiscordRpcException)
            {
                pipe.Dispose();
                throw;
            }
            catch (Exception exception) when (
                exception is IOException or UnauthorizedAccessException or JsonException)
            {
                lastError = exception;
                pipe.Dispose();
            }
        }

        throw new IOException(
            "Не вдалося знайти активний Discord IPC. Переконайся, що Discord Desktop запущений.",
            lastError);
    }

    public async Task PingAsync(CancellationToken cancellationToken)
    {
        if (!_pipe.IsConnected)
        {
            throw new IOException("З’єднання з Discord втрачено.");
        }

        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            nonce = Guid.NewGuid().ToString("N")
        });
        await WriteRawFrameAsync(_pipe, PingOpcode, payload, cancellationToken).ConfigureAwait(false);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));

        while (true)
        {
            var response = await ReadFrameAsync(_pipe, timeout.Token).ConfigureAwait(false);
            switch (response.Opcode)
            {
                case PongOpcode when response.Payload.AsSpan().SequenceEqual(payload):
                    return;
                case PongOpcode:
                    continue;
                case PingOpcode:
                    await WriteRawFrameAsync(_pipe, PongOpcode, response.Payload, timeout.Token)
                        .ConfigureAwait(false);
                    break;
                case FrameOpcode:
                    // Ignore unsolicited RPC events while waiting for the matching PONG.
                    break;
                case CloseOpcode:
                    throw new IOException("Discord закрив IPC-з’єднання.");
                default:
                    throw new IOException("Discord повернув невідомий IPC opcode під час перевірки зв’язку.");
            }
        }
    }

    public async Task SetAion2PresenceAsync(
        Aion2RuntimeSnapshot snapshot,
        PresenceSettings settings,
        DateTimeOffset sessionStartedAtUtc,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(settings);

        var identity = snapshot.Identity
            ?? throw new InvalidOperationException("Немає підтвердженого персонажа AION 2.");
        var detailsText = PresenceTextFormatter.BuildDetailsText(snapshot, settings);
        var stateText = PresenceTextFormatter.BuildStateText(snapshot, settings);

        var activity = new Dictionary<string, object?>
        {
            ["type"] = 0
        };

        if (!string.IsNullOrWhiteSpace(detailsText))
        {
            activity["details"] = detailsText;
        }

        if (!string.IsNullOrWhiteSpace(stateText))
        {
            activity["state"] = stateText;
        }

        if (settings.ShowSessionTimer)
        {
            activity["timestamps"] = new { start = sessionStartedAtUtc.ToUnixTimeSeconds() };
        }

        var assets = BuildAssets(snapshot, settings);
        if (assets is not null)
        {
            activity["assets"] = assets;
        }

        activity["buttons"] = BuildButtons();

        await SendCommandAsync(activity, cancellationToken).ConfigureAwait(false);
    }

    internal static IReadOnlyList<Dictionary<string, string>> BuildButtons()
    {
        return
        [
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["label"] = "Завантажити LISERDI Presence",
                ["url"] = "https://github.com/liserdi/LISERDI-Presence-Releases/releases/latest"
            },
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["label"] = "Наш Discord",
                ["url"] = "https://discord.gg/JMUQSKepZr"
            }
        ];
    }

    internal static Dictionary<string, object?>? BuildAssets(
        Aion2RuntimeSnapshot snapshot,
        PresenceSettings settings)
    {
        if (!settings.ShowClassIcon || snapshot.Identity is null)
        {
            return null;
        }

        var selectedClass = Aion2ClassCatalog.Find(snapshot.Identity.ClassId);
        if (selectedClass is null || string.IsNullOrWhiteSpace(selectedClass.DiscordAssetKey))
        {
            return null;
        }

        // No large_image is intentional: Discord uses the app icon configured in General Information.
        // The uploaded class Art Asset is shown as the small overlay on top of that app icon.
        return new Dictionary<string, object?>
        {
            ["small_image"] = selectedClass.DiscordAssetKey,
            ["small_text"] = PresenceTextFormatter.BuildTooltipText(snapshot, settings)
        };
    }

    private static string? LocalizeRegion(string? source) => source?.Trim().ToLowerInvariant() switch
    {
        "eu" => "Європа",
        "nae" => "Північна Америка · схід",
        "naw" => "Північна Америка · захід",
        "la" => "Південна Америка",
        "as" => "Азія",
        _ => null
    };

    private static string? LocalizeFaction(string? source) => source?.Trim() switch
    {
        "Elyos" => "Елійці",
        "Asmodian" => "Асмодійці",
        _ => null
    };

    private static string LimitDiscordText(string value)
    {
        const int maximumLength = 128;
        return value.Length <= maximumLength
            ? value
            : value[..(maximumLength - 1)] + "…";
    }

    public async Task ClearPresenceAsync(CancellationToken cancellationToken)
    {
        await SendCommandAsync(null, cancellationToken).ConfigureAwait(false);
    }

    private async Task SendCommandAsync(object? activity, CancellationToken cancellationToken)
    {
        if (!_pipe.IsConnected)
        {
            throw new IOException("З'єднання з Discord втрачено.");
        }

        var request = new
        {
            cmd = "SET_ACTIVITY",
            args = new
            {
                pid = Environment.ProcessId,
                activity
            },
            nonce = Guid.NewGuid().ToString("D")
        };

        await WriteFrameAsync(_pipe, FrameOpcode, request, cancellationToken).ConfigureAwait(false);

        using var responseTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        responseTimeout.CancelAfter(TimeSpan.FromSeconds(3));

        var response = await ReadProtocolFrameAsync(_pipe, responseTimeout.Token).ConfigureAwait(false);
        if (response.Opcode != FrameOpcode)
        {
            throw new IOException("Discord повернув неочікуваний RPC frame.");
        }

        ThrowIfRpcError(response.Payload);
    }

    private static Task WriteFrameAsync(
        Stream stream,
        int opcode,
        object payload,
        CancellationToken cancellationToken)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(payload);
        return WriteRawFrameAsync(stream, opcode, json, cancellationToken);
    }

    private static async Task WriteRawFrameAsync(
        Stream stream,
        int opcode,
        ReadOnlyMemory<byte> payload,
        CancellationToken cancellationToken)
    {
        var header = new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0, 4), opcode);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4, 4), payload.Length);

        await stream.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        if (!payload.IsEmpty)
        {
            await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        }

        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<(int Opcode, byte[] Payload)> ReadProtocolFrameAsync(
        Stream stream,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            var frame = await ReadFrameAsync(stream, cancellationToken).ConfigureAwait(false);
            if (frame.Opcode == PingOpcode)
            {
                await WriteRawFrameAsync(stream, PongOpcode, frame.Payload, cancellationToken)
                    .ConfigureAwait(false);
                continue;
            }

            if (frame.Opcode == PongOpcode)
            {
                continue;
            }

            return frame;
        }
    }

    private static async Task<(int Opcode, byte[] Payload)> ReadFrameAsync(
        Stream stream,
        CancellationToken cancellationToken)
    {
        var header = new byte[8];
        await ReadExactlyAsync(stream, header, cancellationToken).ConfigureAwait(false);

        var opcode = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(0, 4));
        var payloadLength = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4, 4));

        if (payloadLength < 0 || payloadLength > MaximumPayloadLength)
        {
            throw new InvalidDataException("Discord IPC повернув некоректний розмір повідомлення.");
        }

        var payload = new byte[payloadLength];
        await ReadExactlyAsync(stream, payload, cancellationToken).ConfigureAwait(false);
        return (opcode, payload);
    }

    private static async Task ReadExactlyAsync(
        Stream stream,
        Memory<byte> buffer,
        CancellationToken cancellationToken)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer[offset..], cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                throw new EndOfStreamException("Discord закрив IPC-з'єднання.");
            }

            offset += read;
        }
    }

    private static void ThrowIfRpcError(byte[] payload)
    {
        using var document = JsonDocument.Parse(payload);
        var root = document.RootElement;

        if (!root.TryGetProperty("evt", out var eventElement) ||
            !string.Equals(eventElement.GetString(), "ERROR", StringComparison.Ordinal))
        {
            return;
        }

        var message = root.TryGetProperty("data", out var dataElement) &&
                      dataElement.TryGetProperty("message", out var messageElement)
            ? messageElement.GetString()
            : null;

        throw new DiscordRpcException(
            string.IsNullOrWhiteSpace(message)
                ? "Discord відхилив запит Rich Presence."
                : message);
    }

    public ValueTask DisposeAsync()
    {
        if (_pipe.IsConnected)
        {
            try
            {
                var header = new byte[8];
                BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0, 4), CloseOpcode);
                _pipe.Write(header, 0, header.Length);
                _pipe.Flush();
            }
            catch (IOException)
            {
                // The Discord client may already have closed the pipe.
            }
        }

        _pipe.Dispose();
        return ValueTask.CompletedTask;
    }
}

internal sealed class DiscordRpcException(string message) : IOException(message);
