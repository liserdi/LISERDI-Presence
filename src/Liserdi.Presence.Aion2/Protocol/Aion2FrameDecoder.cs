using System.Buffers.Binary;
using System.Text;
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

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    private byte[] _buffer = new byte[64 * 1024];
    private int _length;
    private bool _synchronized;
    private bool _redirected;
    private Aion2CharacterIdentity? _currentIdentity;
    private long? _pendingCombatPower;
    private DateTimeOffset? _pendingCombatPowerAtUtc;
    private int? _pendingItemLevel;
    private DateTimeOffset? _pendingItemLevelAtUtc;

    private static readonly TimeSpan PreIdentityStatWindow = TimeSpan.FromSeconds(2);

    public event Action<Aion2CharacterIdentity>? IdentityDetected;
    public event Action<Aion2SessionDataUpdate>? SessionDataDetected;
    public event Action? ServerRedirectDetected;
    public event Action<ushort, int, DateTimeOffset>? ProtocolRecordObserved;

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
        _redirected = false;
    }

    private void Drain(DateTimeOffset receivedAtUtc)
    {
        while (_length > 0 && !_redirected)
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
            if (_redirected)
            {
                _length = 0;
                return;
            }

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
        ProtocolRecordObserved?.Invoke(opcode, frame.Length, receivedAtUtc);

        // 16 36 announces the next game server before the current TCP flow closes.
        // Do not retain or parse its address; only signal that capture must follow the handoff.
        if (opcode == 0x1636)
        {
            _redirected = true;
            ServerRedirectDetected?.Invoke();
            return;
        }

        if (opcode == 0x3336 &&
            Aion2IdentityParser.TryParseSelfInfo(body, receivedAtUtc, out var directIdentity) &&
            directIdentity is not null)
        {
            PublishIdentity(directIdentity);
            return;
        }

        if (opcode == 0x5636 && TryParseCombatPower(body, out var combatPower))
        {
            PublishCombatPower(combatPower, receivedAtUtc);
            return;
        }

        if (opcode == 0x1D56 && TryParseItemLevel(body, out var itemLevel))
        {
            PublishItemLevel(itemLevel, receivedAtUtc);
            return;
        }

        if (opcode == 0x2136 && TryParseMapLoad(body, out var mapId, out var contentCode))
        {
            SessionDataDetected?.Invoke(new Aion2SessionDataUpdate(
                mapId, null, null, receivedAtUtc, MapContentCode: contentCode));
            return;
        }

        if (opcode == 0x0092 &&
            TryParsePartyInfo(body, receivedAtUtc, out var partyInfo, out _))
        {
            SessionDataDetected?.Invoke(partyInfo);
            return;
        }

        if (TryParsePartyClear(opcode, body))
        {
            SessionDataDetected?.Invoke(new Aion2SessionDataUpdate(
                null, null, null, receivedAtUtc, ClearParty: true));
            return;
        }

        if (opcode == 0x0297 &&
            TryParseGroupFinderRoomUpdate(body, receivedAtUtc, out var groupFinderUpdate, out _))
        {
            SessionDataDetected?.Invoke(groupFinderUpdate);
            return;
        }

        if (Aion2ActivityParser.TryParse(opcode, body, receivedAtUtc, out var activityUpdate, out _))
        {
            SessionDataDetected?.Invoke(activityUpdate);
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
            if (_redirected)
            {
                return;
            }
        }
    }

    private void PublishIdentity(Aion2CharacterIdentity identity)
    {
        var isNewCharacter = _currentIdentity is null ||
            !string.Equals(_currentIdentity.CharacterName, identity.CharacterName, StringComparison.Ordinal) ||
            !string.Equals(_currentIdentity.ServerId, identity.ServerId, StringComparison.Ordinal) ||
            !string.Equals(_currentIdentity.ClassId, identity.ClassId, StringComparison.Ordinal);

        _currentIdentity = identity;
        IdentityDetected?.Invoke(identity);

        if (!isNewCharacter)
        {
            return;
        }

        var combatPower = IsFreshBeforeIdentity(_pendingCombatPowerAtUtc, identity.DetectedAtUtc)
            ? _pendingCombatPower
            : null;
        var itemLevel = IsFreshBeforeIdentity(_pendingItemLevelAtUtc, identity.DetectedAtUtc)
            ? _pendingItemLevel
            : null;

        if (combatPower is not null || itemLevel is not null)
        {
            SessionDataDetected?.Invoke(new Aion2SessionDataUpdate(
                null,
                null,
                itemLevel,
                identity.DetectedAtUtc,
                CombatPower: combatPower));
        }
    }

    private static bool IsFreshBeforeIdentity(
        DateTimeOffset? observedAtUtc,
        DateTimeOffset identityDetectedAtUtc) =>
        observedAtUtc is DateTimeOffset observed &&
        observed <= identityDetectedAtUtc &&
        identityDetectedAtUtc - observed <= PreIdentityStatWindow;

    private void PublishCombatPower(long combatPower, DateTimeOffset observedAtUtc)
    {
        _pendingCombatPower = combatPower;
        _pendingCombatPowerAtUtc = observedAtUtc;
        SessionDataDetected?.Invoke(new Aion2SessionDataUpdate(
            null, null, null, observedAtUtc, CombatPower: combatPower));
    }

    private void PublishItemLevel(int itemLevel, DateTimeOffset observedAtUtc)
    {
        _pendingItemLevel = itemLevel;
        _pendingItemLevelAtUtc = observedAtUtc;
        SessionDataDetected?.Invoke(new Aion2SessionDataUpdate(
            null, null, itemLevel, observedAtUtc));
    }

    private static bool TryParseCombatPower(ReadOnlySpan<byte> body, out long combatPower)
    {
        combatPower = 0;
        if (body.Length < 16)
        {
            return false;
        }

        var current = BinaryPrimitives.ReadUInt64LittleEndian(body[..8]);
        if (current is 0 or > 10_000_000)
        {
            return false;
        }

        combatPower = (long)current;
        return true;
    }

    private static bool TryParseItemLevel(ReadOnlySpan<byte> body, out int itemLevel)
    {
        itemLevel = 0;
        if (body.Length < 8)
        {
            return false;
        }

        var current = BinaryPrimitives.ReadUInt32LittleEndian(body[..4]);
        if (current is 0 or > 50_000)
        {
            return false;
        }

        itemLevel = (int)current;
        return true;
    }

    private static bool TryParseMapLoad(
        ReadOnlySpan<byte> body,
        out int mapId,
        out byte? contentCode)
    {
        mapId = 0;
        contentCode = null;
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

        // Verified Global protocol field: content type is a u8 at body offset 43.
        if (body.Length > 43 && Aion2MapCatalog.IsKnownContentCode(body[43]))
        {
            contentCode = body[43];
        }

        return true;
    }

    private bool TryParseGroupFinderRoomUpdate(
        ReadOnlySpan<byte> body,
        DateTimeOffset observedAtUtc,
        out Aion2SessionDataUpdate update,
        out int recordBytesConsumed)
    {
        update = null!;
        recordBytesConsumed = 0;

        // Verified 02 97 Group Finder room:
        // room, title, size, dungeon, stage, faction, leader, packed public bit,
        // join type, state, slot count, slots, affixes, reason.
        if (body.Length < 32)
        {
            return false;
        }

        var offset = 0;
        var roomId = BinaryPrimitives.ReadUInt32LittleEndian(body[offset..]);
        offset += 4;
        if (roomId == 0 ||
            !TrySkipPartyString(body, ref offset, 256, allowEmpty: true) ||
            offset + 4 + 2 + 8 > body.Length)
        {
            return false;
        }

        var roomSize = body[offset++];
        if (roomSize is < 1 or > 20)
        {
            return false;
        }

        offset += 4; // Dungeon id.
        offset += 2; // Stage and faction.
        offset += 8; // Leader character id.

        byte packedBools = 0;
        var bitsRemaining = 0;
        if (!TryReadPartyBool(body, ref offset, ref packedBools, ref bitsRemaining) ||
            offset + 2 > body.Length)
        {
            return false;
        }

        offset += 2; // Join type and room state.

        if (!Aion2IdentityParser.TryReadVarUInt(body, ref offset, out var slotCount) ||
            slotCount is < 1 or > 20)
        {
            return false;
        }

        int? ownItemLevel = null;
        for (var index = 0; index < slotCount; index++)
        {
            if (!TryReadGroupFinderSlot(
                    body,
                    ref offset,
                    ref packedBools,
                    ref bitsRemaining,
                    out var memberName,
                    out var homeServerId,
                    out var classCode,
                    out var level,
                    out var itemLevel,
                    out var characterId))
            {
                return false;
            }

            if (characterId != 0 &&
                homeServerId is ushort serverId &&
                IsActiveCharacter(memberName, serverId, classCode, level) &&
                itemLevel is >= 1 and <= 50_000)
            {
                ownItemLevel = (int)itemLevel;
            }
        }

        if (!Aion2IdentityParser.TryReadVarUInt(body, ref offset, out var affixCount) ||
            affixCount > 16 ||
            affixCount * 4 > body.Length - offset)
        {
            return false;
        }

        offset += (int)affixCount * 4;
        if (offset >= body.Length)
        {
            return false;
        }

        offset++; // Room change reason.
        if (offset != body.Length)
        {
            return false;
        }

        recordBytesConsumed = offset;
        // 02 97 describes a Group Finder room, not the live party. Its room
        // capacity is deliberately not published as the current party size.
        update = new Aion2SessionDataUpdate(null, null, ownItemLevel, observedAtUtc);
        return true;
    }

    private static bool TryReadGroupFinderSlot(
        ReadOnlySpan<byte> body,
        ref int offset,
        ref byte packedBools,
        ref int bitsRemaining,
        out string name,
        out ushort? homeServerId,
        out uint classCode,
        out uint level,
        out uint itemLevel,
        out ulong characterId)
    {
        name = string.Empty;
        homeServerId = null;
        classCode = 0;
        level = 0;
        itemLevel = 0;
        characterId = 0;

        if (offset + 10 > body.Length)
        {
            return false;
        }

        var mask = body[offset++];
        var slot = body[offset++];
        if ((mask & ~0x1E) != 0 || slot is < 1 or > 20)
        {
            return false;
        }

        characterId = BinaryPrimitives.ReadUInt64LittleEndian(body[offset..]);
        offset += 8;

        if (!TryReadPartyString(body, ref offset, 256, allowEmpty: true, out name) ||
            offset + 12 > body.Length)
        {
            return false;
        }

        classCode = BinaryPrimitives.ReadUInt32LittleEndian(body[offset..]);
        level = BinaryPrimitives.ReadUInt32LittleEndian(body[(offset + 4)..]);
        itemLevel = BinaryPrimitives.ReadUInt32LittleEndian(body[(offset + 8)..]);
        offset += 12;

        if ((mask & 0x02) != 0 &&
            !TryReadPartyBool(body, ref offset, ref packedBools, ref bitsRemaining))
        {
            return false;
        }

        if (!TryReadPartyBool(body, ref offset, ref packedBools, ref bitsRemaining))
        {
            return false;
        }

        if ((mask & 0x04) != 0)
        {
            if (offset + 2 > body.Length)
            {
                return false;
            }

            homeServerId = BinaryPrimitives.ReadUInt16LittleEndian(body[offset..]);
            offset += 2;
        }

        if ((mask & 0x08) != 0)
        {
            if (offset + 2 > body.Length)
            {
                return false;
            }

            offset += 2; // Current server can be a temporary 4xxx instance server.
        }

        if (offset + 10 > body.Length)
        {
            return false;
        }

        offset++; // Requested role.
        offset += 8; // Combat power.
        offset++; // Tickets.

        if ((mask & 0x10) != 0)
        {
            if (offset + 8 > body.Length)
            {
                return false;
            }

            offset += 8; // Revive items.
        }

        if (offset + 2 > body.Length)
        {
            return false;
        }

        offset += 2; // Mentoring and latency.
        return true;
    }

    private bool TryParsePartyInfo(
        ReadOnlySpan<byte> body,
        DateTimeOffset observedAtUtc,
        out Aion2SessionDataUpdate update,
        out int recordBytesConsumed)
    {
        update = null!;
        recordBytesConsumed = 0;

        // Verified 00 92 PartyInfo_NT: mask, party/leader ids, capacity, rules,
        // optional nine-byte block, member count, full member records, reason.
        if (body.Length < 26)
        {
            return false;
        }

        var mask = body[0];
        var offset = 1;
        var partyId = BinaryPrimitives.ReadUInt64LittleEndian(body[offset..]);
        offset += 8;
        var leaderId = BinaryPrimitives.ReadUInt64LittleEndian(body[offset..]);
        offset += 8;
        var capacity = BinaryPrimitives.ReadUInt32LittleEndian(body[offset..]);
        offset += 4;

        if (partyId == 0 || leaderId == 0 || capacity != 5 ||
            offset + 4 > body.Length)
        {
            return false;
        }

        offset += 4; // Party rules.
        if ((mask & 0x01) != 0)
        {
            if (offset + 9 > body.Length)
            {
                return false;
            }

            offset += 9;
        }

        if (!Aion2IdentityParser.TryReadVarUInt(body, ref offset, out var memberCount) ||
            memberCount is < 1 or > 5)
        {
            return false;
        }

        byte packedBools = 0;
        var bitsRemaining = 0;
        int? ownItemLevel = null;

        for (var index = 0; index < memberCount; index++)
        {
            if (!TryReadPartyMember(
                    body,
                    ref offset,
                    ref packedBools,
                    ref bitsRemaining,
                    out var homeServerId,
                    out var memberName,
                    out var classCode,
                    out var level,
                    out var itemLevel))
            {
                return false;
            }

            // 1C 92 never carries the local player. The 00 92 roster does,
            // so match that row by home server, exact name and class.
            if (IsActiveCharacter(memberName, homeServerId, classCode, level) &&
                itemLevel is >= 1 and <= 50_000)
            {
                ownItemLevel = (int)itemLevel;
            }
        }

        if (offset >= body.Length)
        {
            return false;
        }

        offset++; // Party change reason.
        recordBytesConsumed = offset;
        update = new Aion2SessionDataUpdate(
            null,
            (int)memberCount,
            ownItemLevel,
            observedAtUtc,
            PartyCapacity: (int)capacity);
        return true;
    }

    private static bool TryReadPartyMember(
        ReadOnlySpan<byte> body,
        ref int offset,
        ref byte packedBools,
        ref int bitsRemaining,
        out ushort homeServerId,
        out string name,
        out uint classCode,
        out uint level,
        out uint itemLevel)
    {
        homeServerId = 0;
        name = string.Empty;
        classCode = 0;
        level = 0;
        itemLevel = 0;

        // Member: mask, slot, entity, home/current server, account, character,
        // name, class, HP pair, resources, map, subzone, position, booleans,
        // optional legion/emblem, levels, optional skills, combat power, latency.
        if (offset + 10 > body.Length)
        {
            return false;
        }

        var mask = body[offset++];
        var slot = body[offset++];
        if ((mask & ~0x07) != 0 || slot is < 1 or > 5 || offset + 8 > body.Length)
        {
            return false;
        }

        offset += 4; // Entity id.
        homeServerId = BinaryPrimitives.ReadUInt16LittleEndian(body[offset..]);
        offset += 2;
        offset += 2; // Current server (can be a temporary 4xxx instance server).

        if (homeServerId is < 1000 or > 9999 ||
            !TrySkipPartyString(body, ref offset, 64, allowEmpty: true) ||
            offset + 8 > body.Length)
        {
            return false;
        }

        offset += 8; // Character id.

        if (!TryReadPartyString(body, ref offset, 64, allowEmpty: false, out name) ||
            offset + 4 > body.Length)
        {
            return false;
        }

        classCode = BinaryPrimitives.ReadUInt32LittleEndian(body[offset..]);
        offset += 4;

        if (!Aion2IdentityParser.TryReadVarUInt(body, ref offset, out _) ||
            !Aion2IdentityParser.TryReadVarUInt(body, ref offset, out _) ||
            offset + 24 + 8 + 4 + 12 > body.Length)
        {
            return false;
        }

        offset += 24; // MP/MP max, AP/AP max, DP/DP max.
        offset += 8;  // Map id and instance.
        offset += 4;  // Subzone.
        offset += 12; // Position.

        if (!TryReadPartyBool(body, ref offset, ref packedBools, ref bitsRemaining))
        {
            return false;
        }

        if ((mask & 0x01) != 0 &&
            !TrySkipPartyString(body, ref offset, 256, allowEmpty: true))
        {
            return false;
        }

        if ((mask & 0x02) != 0)
        {
            if (offset + 4 > body.Length)
            {
                return false;
            }

            offset += 4; // Legion emblem.
        }

        if (offset + 12 > body.Length)
        {
            return false;
        }

        level = BinaryPrimitives.ReadUInt32LittleEndian(body[offset..]);
        offset += 4;
        offset += 4; // Conqueror level.
        itemLevel = BinaryPrimitives.ReadUInt32LittleEndian(body[offset..]);
        offset += 4;

        if (!TryReadPartyBool(body, ref offset, ref packedBools, ref bitsRemaining) ||
            !TryReadPartyBool(body, ref offset, ref packedBools, ref bitsRemaining))
        {
            return false;
        }

        if ((mask & 0x04) != 0)
        {
            if (!Aion2IdentityParser.TryReadVarUInt(body, ref offset, out var skillCount) ||
                skillCount > 64)
            {
                return false;
            }

            for (var index = 0; index < skillCount; index++)
            {
                if (offset + 6 > body.Length)
                {
                    return false;
                }

                var skillMask = body[offset++];
                offset += 4; // Skill id.
                offset++; // Skill level.
                if ((skillMask & 0x01) != 0)
                {
                    if (offset + 4 > body.Length)
                    {
                        return false;
                    }

                    offset += 4;
                }
            }
        }

        if (offset + 9 > body.Length)
        {
            return false;
        }

        offset += 9; // Combat power and latency.
        return true;
    }

    private bool IsActiveCharacter(string memberName, ushort homeServerId, uint classCode, uint level)
    {
        if (_currentIdentity is null ||
            !ushort.TryParse(_currentIdentity.ServerId, out var activeServerId))
        {
            return false;
        }

        return homeServerId == activeServerId &&
            string.Equals(memberName, _currentIdentity.CharacterName, StringComparison.Ordinal) &&
            Aion2IdentityParser.ClassFromWire(classCode) == _currentIdentity.Class &&
            level is >= 1 and <= 200;
    }

    private static bool TrySkipPartyString(
        ReadOnlySpan<byte> body,
        ref int offset,
        uint maximumLength,
        bool allowEmpty)
    {
        if (!Aion2IdentityParser.TryReadVarUInt(body, ref offset, out var byteLength) ||
            byteLength > maximumLength ||
            (!allowEmpty && byteLength == 0) ||
            byteLength > body.Length - offset)
        {
            return false;
        }

        offset += (int)byteLength;
        return true;
    }

    private static bool TryReadPartyString(
        ReadOnlySpan<byte> body,
        ref int offset,
        uint maximumLength,
        bool allowEmpty,
        out string value)
    {
        value = string.Empty;
        if (!Aion2IdentityParser.TryReadVarUInt(body, ref offset, out var byteLength) ||
            byteLength > maximumLength ||
            (!allowEmpty && byteLength == 0) ||
            byteLength > body.Length - offset)
        {
            return false;
        }

        try
        {
            value = StrictUtf8.GetString(body.Slice(offset, (int)byteLength)).Trim();
        }
        catch (DecoderFallbackException)
        {
            return false;
        }

        if (value.Length > 64 || value.Any(char.IsControl))
        {
            return false;
        }

        offset += (int)byteLength;
        return true;
    }

    private static bool TryReadPartyBool(
        ReadOnlySpan<byte> body,
        ref int offset,
        ref byte packedBools,
        ref int bitsRemaining)
    {
        if (bitsRemaining == 0)
        {
            if (offset >= body.Length)
            {
                return false;
            }

            packedBools = body[offset++];
            bitsRemaining = 8;
        }

        packedBools >>= 1;
        bitsRemaining--;
        return true;
    }

    private static bool TryParsePartyClear(ushort opcode, ReadOnlySpan<byte> body)
    {
        if (opcode == 0x1F92)
        {
            return body.Length >= 1;
        }

        // The player-left record carries the party id (i64) and reason.
        return opcode == 0x1F93 &&
            body.Length >= 9 &&
            body[8] is 3 or 10;
    }

    private int? TryReadOwnGearScore(
        ReadOnlySpan<byte> body,
        int firstMemberOffset,
        uint memberCount)
    {
        if (_currentIdentity is null ||
            !ushort.TryParse(_currentIdentity.ServerId, out var activeServerId))
        {
            return null;
        }

        var memberOffset = firstMemberOffset;
        byte expectedSlot = 0;

        for (var index = 0; index < memberCount; index++)
        {
            if (!TryReadMemberHeader(
                    body,
                    memberOffset,
                    expectedSlot,
                    out var mask,
                    out var memberServerId,
                    out var memberName,
                    out var dataOffset))
            {
                break;
            }

            if (dataOffset + 12 > body.Length)
            {
                break;
            }

            var classCode = BinaryPrimitives.ReadUInt32LittleEndian(body[dataOffset..]);
            var level = BinaryPrimitives.ReadUInt32LittleEndian(body[(dataOffset + 4)..]);
            var gearScore = BinaryPrimitives.ReadUInt32LittleEndian(body[(dataOffset + 8)..]);
            var afterGearScore = dataOffset + 12;

            if ((mask & 0x01) != 0 && gearScore < 100 && afterGearScore + 4 <= body.Length)
            {
                var alternateGearScore = BinaryPrimitives.ReadUInt32LittleEndian(body[afterGearScore..]);
                if (alternateGearScore is >= 100 and <= 50_000)
                {
                    gearScore = alternateGearScore;
                    afterGearScore += 4;
                }
            }

            var repeatedServerOffset = FindRepeatedServerMarker(
                body,
                afterGearScore,
                memberServerId);
            if (repeatedServerOffset < 0)
            {
                break;
            }

            var isActiveCharacter =
                memberServerId == activeServerId &&
                string.Equals(memberName, _currentIdentity.CharacterName, StringComparison.Ordinal) &&
                Aion2IdentityParser.ClassFromWire(classCode) == _currentIdentity.Class &&
                level is >= 1 and <= 200;

            if (isActiveCharacter && gearScore is >= 1 and <= 50_000)
            {
                return (int)gearScore;
            }

            if (index + 1 >= memberCount)
            {
                break;
            }

            memberOffset = FindNextMemberStart(
                body,
                repeatedServerOffset + 13,
                (byte)(expectedSlot + 1));
            if (memberOffset < 0)
            {
                break;
            }

            expectedSlot++;
        }

        return null;
    }

    private static bool TryReadMemberHeader(
        ReadOnlySpan<byte> body,
        int offset,
        byte expectedSlot,
        out byte mask,
        out ushort serverId,
        out string name,
        out int dataOffset)
    {
        mask = 0;
        serverId = 0;
        name = string.Empty;
        dataOffset = 0;

        if (offset < 0 || offset + 11 > body.Length || body[offset + 1] != expectedSlot)
        {
            return false;
        }

        mask = body[offset];
        serverId = BinaryPrimitives.ReadUInt16LittleEndian(body[(offset + 8)..]);
        var nameLength = body[offset + 10];
        if (serverId is < 1000 or > 9999 ||
            nameLength is < 1 or > 40 ||
            offset + 11 + nameLength + 12 > body.Length)
        {
            return false;
        }

        try
        {
            name = StrictUtf8.GetString(body.Slice(offset + 11, nameLength)).Trim();
        }
        catch (DecoderFallbackException)
        {
            return false;
        }

        if (name.Length is 0 or > 40 || name.Any(char.IsControl))
        {
            return false;
        }

        dataOffset = offset + 11 + nameLength;
        return true;
    }

    private static int FindRepeatedServerMarker(
        ReadOnlySpan<byte> body,
        int startOffset,
        ushort serverId)
    {
        var end = Math.Min(body.Length - 13, startOffset + 10);
        for (var offset = startOffset; offset <= end; offset++)
        {
            if (BinaryPrimitives.ReadUInt16LittleEndian(body[offset..]) != serverId)
            {
                continue;
            }

            var combatPower = BinaryPrimitives.ReadUInt64LittleEndian(body[(offset + 5)..]);
            if (combatPower <= 10_000_000)
            {
                return offset;
            }
        }

        return -1;
    }

    private static int FindNextMemberStart(
        ReadOnlySpan<byte> body,
        int startOffset,
        byte expectedSlot)
    {
        var end = Math.Min(body.Length - 23, startOffset + 32);
        for (var offset = startOffset; offset <= end; offset++)
        {
            if (TryReadMemberHeader(body, offset, expectedSlot, out _, out _, out _, out _))
            {
                return offset;
            }
        }

        return -1;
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
                PublishIdentity(identity);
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

            if (opcode == 0x5636 &&
                TryParseCombatPower(embeddedBody, out var combatPower))
            {
                PublishCombatPower(combatPower, receivedAtUtc);
                index += 17;
            }
            else if (opcode == 0x1D56 &&
                     TryParseItemLevel(embeddedBody, out var itemLevel))
            {
                PublishItemLevel(itemLevel, receivedAtUtc);
                index += 9;
            }
            else if (opcode == 0x2136 &&
                TryParseMapLoad(embeddedBody, out var mapId, out var contentCode))
            {
                SessionDataDetected?.Invoke(new Aion2SessionDataUpdate(
                    mapId, null, null, receivedAtUtc, MapContentCode: contentCode));
                index += 9;
            }
            else if (opcode == 0x0092 &&
                     TryParsePartyInfo(embeddedBody, receivedAtUtc, out var partyInfo, out var partyRecordLength))
            {
                SessionDataDetected?.Invoke(partyInfo);
                index += partyRecordLength - 1;
            }
            else if (TryParsePartyClear(opcode, embeddedBody))
            {
                SessionDataDetected?.Invoke(new Aion2SessionDataUpdate(
                    null, null, null, receivedAtUtc, ClearParty: true));
                index += opcode == 0x1F92 ? 2 : 10;
            }
            else if (opcode == 0x0297 &&
                     TryParseGroupFinderRoomUpdate(
                         embeddedBody,
                         receivedAtUtc,
                         out var groupFinderUpdate,
                         out var groupFinderRecordLength))
            {
                SessionDataDetected?.Invoke(groupFinderUpdate);
                index += groupFinderRecordLength - 1;
            }
            else if (Aion2ActivityParser.TryParse(opcode, embeddedBody, receivedAtUtc, out var activityUpdate, out var activityBytesConsumed))
            {
                SessionDataDetected?.Invoke(activityUpdate);
                index += activityBytesConsumed - 1;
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
