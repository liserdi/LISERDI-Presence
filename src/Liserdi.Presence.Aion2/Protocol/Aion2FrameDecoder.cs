using System.Buffers.Binary;
using K4os.Compression.LZ4;
using Liserdi.Presence.Aion2.Models;

namespace Liserdi.Presence.Aion2.Protocol;

/// <summary>
/// Incremental decoder for the AION 2 TCP application stream. It waits for the game's
/// heartbeat signature before frame parsing, supports nested LZ4 bundles and bounds
/// all buffers so unrelated or malformed traffic cannot grow memory without limit.
/// </summary>
public sealed class Aion2FrameDecoder
{
    private const int MaximumFrameBytes = 65_535;
    private const int MaximumBundleBytes = 8 * 1024 * 1024;
    private const int MaximumBufferedBytes = 2 * 1024 * 1024;
    private const int MaximumBundleDepth = 4;

    private static readonly byte[][] Heartbeats =
    [
        [0x0E, 0x00, 0x36],
        [0x06, 0x00, 0x36]
    ];

    private byte[] _buffer = new byte[64 * 1024];
    private int _length;
    private bool _synchronized;

    public event Action<Aion2CharacterIdentity>? IdentityDetected;
    public event Action<Aion2SessionDataUpdate>? SessionDataDetected;

    public long FramesDecoded { get; private set; }
    public long InvalidFrames { get; private set; }
    public long InvalidBundles { get; private set; }

    public void Feed(ReadOnlySpan<byte> data, DateTimeOffset receivedAtUtc)
    {
        if (data.IsEmpty)
        {
            return;
        }

        if (_length + data.Length > MaximumBufferedBytes)
        {
            Reset();
            if (data.Length > MaximumBufferedBytes)
            {
                data = data[^MaximumBufferedBytes..];
            }
        }

        EnsureCapacity(_length + data.Length);
        data.CopyTo(_buffer.AsSpan(_length));
        _length += data.Length;
        Drain(receivedAtUtc);
    }

    public void Reset()
    {
        _length = 0;
        _synchronized = false;
    }

    private void Drain(DateTimeOffset receivedAtUtc)
    {
        while (_length > 0)
        {
            if (!_synchronized)
            {
                var heartbeatOffset = FindHeartbeat(_buffer.AsSpan(0, _length));
                if (heartbeatOffset < 0)
                {
                    KeepTail(2);
                    return;
                }

                RemovePrefix(heartbeatOffset);
                _synchronized = true;
            }

            if (_buffer[0] == 0)
            {
                RemovePrefix(1);
                continue;
            }

            if (!TryGetFrameSize(_buffer.AsSpan(0, _length), out var frameSize, out var prefixLength))
            {
                if (_length < 5)
                {
                    return;
                }

                InvalidFrames++;
                Resynchronize();
                continue;
            }

            if (frameSize > MaximumFrameBytes)
            {
                InvalidFrames++;
                Resynchronize();
                continue;
            }

            if (frameSize > _length)
            {
                return;
            }

            ProcessFrame(_buffer.AsSpan(0, frameSize), prefixLength, receivedAtUtc, 0);
            FramesDecoded++;
            RemovePrefix(frameSize);
        }
    }

    private void ProcessFrame(
        ReadOnlySpan<byte> frame,
        int prefixLength,
        DateTimeOffset receivedAtUtc,
        int depth)
    {
        var offset = prefixLength;
        if (offset < frame.Length && frame[offset] is >= 0xF0 and <= 0xFE)
        {
            offset++;
        }

        if (offset + 2 > frame.Length)
        {
            return;
        }

        if (frame[offset] == 0xFF && frame[offset + 1] == 0xFF)
        {
            DecodeBundle(frame[(offset + 2)..], receivedAtUtc, depth);
            return;
        }

        var opcode = (ushort)((frame[offset] << 8) | frame[offset + 1]);
        var body = frame[(offset + 2)..];

        if (opcode == 0x3336 &&
            Aion2IdentityParser.TryParseSelfInfo(body, receivedAtUtc, out var directIdentity) &&
            directIdentity is not null)
        {
            IdentityDetected?.Invoke(directIdentity);
            return;
        }

        if (opcode == 0x2136 && TryParseMapLoad(body, out var mapId))
        {
            SessionDataDetected?.Invoke(new Aion2SessionDataUpdate(mapId, null, receivedAtUtc));
            return;
        }

        if (opcode == 0x0297 && TryParsePartySize(body, out var partySize))
        {
            SessionDataDetected?.Invoke(new Aion2SessionDataUpdate(null, partySize, receivedAtUtc));
            return;
        }

        // Identity and session updates can also appear inside aggregate server messages.
        FindEmbeddedIdentity(body, receivedAtUtc);
        FindEmbeddedSessionData(body, receivedAtUtc);
    }

    private void DecodeBundle(
        ReadOnlySpan<byte> bundle,
        DateTimeOffset receivedAtUtc,
        int depth)
    {
        if (depth >= MaximumBundleDepth || bundle.Length < 5)
        {
            InvalidBundles++;
            return;
        }

        var rawLength = BinaryPrimitives.ReadUInt32LittleEndian(bundle[..4]);
        if (rawLength is 0 or > MaximumBundleBytes)
        {
            InvalidBundles++;
            return;
        }

        var decompressed = new byte[(int)rawLength];
        int decodedLength;
        try
        {
            decodedLength = LZ4Codec.Decode(bundle[4..], decompressed);
        }
        catch (Exception exception) when (exception is ArgumentException or IndexOutOfRangeException)
        {
            InvalidBundles++;
            return;
        }

        if (decodedLength <= 0 || decodedLength > decompressed.Length)
        {
            InvalidBundles++;
            return;
        }

        WalkBundleFrames(decompressed.AsSpan(0, decodedLength), receivedAtUtc, depth + 1);
    }

    private void WalkBundleFrames(
        ReadOnlySpan<byte> data,
        DateTimeOffset receivedAtUtc,
        int depth)
    {
        var offset = 0;
        while (offset < data.Length)
        {
            if (data[offset] == 0)
            {
                offset++;
                continue;
            }

            if (!TryGetFrameSize(data[offset..], out var frameSize, out var prefixLength) ||
                frameSize > data.Length - offset ||
                frameSize > MaximumFrameBytes)
            {
                InvalidFrames++;
                return;
            }

            ProcessFrame(data.Slice(offset, frameSize), prefixLength, receivedAtUtc, depth);
            offset += frameSize;
            FramesDecoded++;
        }
    }

    private static bool TryParseMapLoad(ReadOnlySpan<byte> body, out int mapId)
    {
        mapId = 0;
        if (body.Length < 8)
        {
            return false;
        }

        // First u32 is the map-load counter; the second is the map identifier.
        var candidate = BinaryPrimitives.ReadUInt32LittleEndian(body[4..8]);
        if (candidate is 0 or > 9_999_999)
        {
            return false;
        }

        mapId = (int)candidate;
        return true;
    }

    private static bool TryParsePartySize(ReadOnlySpan<byte> body, out int partySize)
    {
        partySize = 0;
        if (body.Length < 25)
        {
            return false;
        }

        // Party roster begins with a fixed key and a length-prefixed party name.
        var offset = 4;
        var partyNameLength = body[offset++];
        if (partyNameLength > 64 || offset + partyNameLength + 18 > body.Length)
        {
            return false;
        }

        offset += partyNameLength;
        var reportedSize = body[offset];
        if (reportedSize is < 1 or > 12)
        {
            return false;
        }

        // Skip the party size and fixed dungeon/leader metadata to reach the roster count.
        offset += 1 + 4 + 2 + 8 + 3;
        if (!Aion2IdentityParser.TryReadVarUInt(body, ref offset, out var memberCount) ||
            memberCount is < 1 or > 12 ||
            memberCount != reportedSize)
        {
            return false;
        }

        partySize = (int)reportedSize;
        return true;
    }

    private void FindEmbeddedIdentity(ReadOnlySpan<byte> body, DateTimeOffset receivedAtUtc)
    {
        for (var index = 0; index + 3 < body.Length; index++)
        {
            if (body[index] != 0x33 || body[index + 1] != 0x36)
            {
                continue;
            }

            if (Aion2IdentityParser.TryParseSelfInfo(body[(index + 2)..], receivedAtUtc, out var identity) &&
                identity is not null)
            {
                IdentityDetected?.Invoke(identity);
                return;
            }
        }
    }

    private void FindEmbeddedSessionData(ReadOnlySpan<byte> body, DateTimeOffset receivedAtUtc)
    {
        for (var index = 0; index + 2 < body.Length; index++)
        {
            var opcode = (ushort)((body[index] << 8) | body[index + 1]);
            var embeddedBody = body[(index + 2)..];

            if (opcode == 0x2136 && TryParseMapLoad(embeddedBody, out var mapId))
            {
                SessionDataDetected?.Invoke(new Aion2SessionDataUpdate(
                    mapId, null, receivedAtUtc));
                index += 9;
            }
            else if (opcode == 0x0297 && TryParsePartySize(embeddedBody, out var partySize))
            {
                SessionDataDetected?.Invoke(new Aion2SessionDataUpdate(
                    null, partySize, receivedAtUtc));
                index += 25;
            }
        }
    }

    private static bool TryGetFrameSize(
        ReadOnlySpan<byte> data,
        out int frameSize,
        out int prefixLength)
    {
        frameSize = 0;
        prefixLength = 0;

        var shift = 0;
        uint declaredLength = 0;
        for (var index = 0; index < 5; index++)
        {
            if (index >= data.Length)
            {
                return false;
            }

            var current = data[index];
            declaredLength |= (uint)(current & 0x7F) << shift;
            prefixLength++;

            if ((current & 0x80) == 0)
            {
                var computed = (long)declaredLength + prefixLength - 4;
                if (computed < prefixLength + 2 || computed > int.MaxValue)
                {
                    return false;
                }

                frameSize = (int)computed;
                return true;
            }

            shift += 7;
        }

        return false;
    }

    private static int FindHeartbeat(ReadOnlySpan<byte> data)
    {
        var best = -1;
        foreach (var signature in Heartbeats)
        {
            var index = data.IndexOf(signature);
            if (index >= 0 && (best < 0 || index < best))
            {
                best = index;
            }
        }

        return best;
    }

    private void Resynchronize()
    {
        var next = FindHeartbeat(_buffer.AsSpan(1, Math.Max(0, _length - 1)));
        if (next >= 0)
        {
            RemovePrefix(next + 1);
            return;
        }

        _synchronized = false;
        KeepTail(2);
    }

    private void KeepTail(int count)
    {
        if (_length <= count)
        {
            return;
        }

        var start = _length - count;
        Buffer.BlockCopy(_buffer, start, _buffer, 0, count);
        _length = count;
    }

    private void RemovePrefix(int count)
    {
        if (count <= 0)
        {
            return;
        }

        if (count >= _length)
        {
            _length = 0;
            return;
        }

        Buffer.BlockCopy(_buffer, count, _buffer, 0, _length - count);
        _length -= count;
    }

    private void EnsureCapacity(int required)
    {
        if (required <= _buffer.Length)
        {
            return;
        }

        Array.Resize(ref _buffer, Math.Min(MaximumBufferedBytes, Math.Max(required, _buffer.Length * 2)));
    }
}
