using System.Buffers.Binary;
using System.Text;
using Liserdi.Presence.Aion2.Models;
using Liserdi.Presence.Aion2.Protocol;
using Xunit;

namespace Liserdi.Presence.Aion2.Tests;

public sealed class Aion2IdentityParserTests
{
    [Theory]
    [InlineData(5u, Aion2Class.Gladiator)]
    [InlineData(9u, Aion2Class.Templar)]
    [InlineData(13u, Aion2Class.Ranger)]
    [InlineData(17u, Aion2Class.Assassin)]
    [InlineData(21u, Aion2Class.Elementalist)]
    [InlineData(25u, Aion2Class.Sorcerer)]
    [InlineData(29u, Aion2Class.Cleric)]
    [InlineData(33u, Aion2Class.Chanter)]
    [InlineData(45u, Aion2Class.Brawler)]
    public void ParsesVerifiedClassRanges(uint classCode, Aion2Class expectedClass)
    {
        var body = BuildSelfInfo("LISERDI", 1301, classCode);
        var parsed = Aion2IdentityParser.TryParseSelfInfo(
            body, DateTimeOffset.Parse("2026-12-11T18:00:00Z"), out var identity);

        Assert.True(parsed);
        Assert.NotNull(identity);
        Assert.Equal("LISERDI", identity.CharacterName);
        Assert.Equal("1301", identity.ServerId);
        Assert.Equal("eu", identity.Region);
        Assert.Equal(expectedClass, identity.Class);
    }

    [Fact]
    public void FrameDecoderExtractsMapAndPartySizeFromGameSession()
    {
        var updates = new List<Aion2SessionDataUpdate>();
        var decoder = new Aion2FrameDecoder();
        decoder.SessionDataDetected += updates.Add;

        var stream = new List<byte>();
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(MapLoadFrame(600123));
        stream.AddRange(PartyInfoFrame(4, 5));

        decoder.Feed(stream.ToArray(), DateTimeOffset.UtcNow);

        Assert.Contains(updates, update => update.MapId == 600123);
        Assert.Contains(updates, update => update.PartySize == 4 && update.PartyCapacity == 5);
    }

    [Fact]
    public void FrameDecoderFindsMapAndPartyUpdatesInsideAggregateMessages()
    {
        var updates = new List<Aion2SessionDataUpdate>();
        var decoder = new Aion2FrameDecoder();
        decoder.SessionDataDetected += updates.Add;

        var aggregateBody = new List<byte> { 0x7A, 0x21, 0x36 };
        aggregateBody.AddRange(MapLoadBody(600321));
        aggregateBody.AddRange([0x00, 0x92]);
        aggregateBody.AddRange(PartyInfoBody(3, 5, "LISERDI", 1301, 1675));
        var combatPowerRecord = CombatPowerFrame(78_310, 85_000);
        aggregateBody.AddRange(combatPowerRecord.AsSpan(1).ToArray());

        var stream = new List<byte>();
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(IdentityFrame(BuildSelfInfo("LISERDI", 1301, 5)));
        stream.AddRange(Frame(0x12, 0x34, aggregateBody.ToArray()));

        decoder.Feed(stream.ToArray(), DateTimeOffset.UtcNow);

        Assert.Contains(updates, update => update.MapId == 600321);
        Assert.Contains(updates, update => update.PartySize == 3 && update.PartyCapacity == 5);
        Assert.Contains(updates, update => update.ItemLevel == 1675);
        Assert.Contains(updates, update => update.CombatPower == 78_310);
    }

    [Fact]
    public void GroupFinderRoomReadsOwnGearScoreFromTheVerifiedSlotLayout()
    {
        var updates = DecodeWithIdentityAndGroupFinderRoom("LISERDI", 1301, "LISERDI", 1301, 1450);

        var update = Assert.Single(updates);
        Assert.Null(update.PartySize);
        Assert.Equal(1450, update.ItemLevel);
    }

    [Theory]
    [InlineData("ALTNAME", 1301)]
    [InlineData("LISERDI", 1302)]
    public void GroupFinderRoomDoesNotPublishAnotherMembersGearScore(string rosterName, ushort rosterServerId)
    {
        var updates = DecodeWithIdentityAndGroupFinderRoom("LISERDI", 1301, rosterName, rosterServerId, 4321);

        var update = Assert.Single(updates);
        Assert.Null(update.PartySize);
        Assert.Null(update.ItemLevel);
    }

    private static List<Aion2SessionDataUpdate> DecodeWithIdentityAndGroupFinderRoom(
        string activeName,
        ushort activeServerId,
        string rosterName,
        ushort rosterServerId,
        uint gearScore)
    {
        var updates = new List<Aion2SessionDataUpdate>();
        var decoder = new Aion2FrameDecoder();
        decoder.SessionDataDetected += updates.Add;

        var stream = new List<byte>();
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(IdentityFrame(BuildSelfInfo(activeName, activeServerId, 5)));
        stream.AddRange(Frame(0x02, 0x97, BuildGroupFinderRoomWithMember(rosterName, rosterServerId, gearScore)));

        decoder.Feed(stream.ToArray(), DateTimeOffset.UtcNow);
        return updates;
    }

    [Fact]
    public void FrameDecoderFindsGearScoreInEmbeddedGroupFinderRoomAndContinuesToNextRecord()
    {
        var updates = new List<Aion2SessionDataUpdate>();
        var decoder = new Aion2FrameDecoder();
        decoder.SessionDataDetected += updates.Add;

        var aggregateBody = new List<byte> { 0xAA, 0xBB };
        aggregateBody.AddRange([0x02, 0x97]);
        aggregateBody.AddRange(BuildGroupFinderRoomWithMember("LISERDI", 1301, 1725));
        aggregateBody.AddRange([0x21, 0x36]);
        aggregateBody.AddRange(MapLoadBody(600777));

        var stream = new List<byte>();
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(IdentityFrame(BuildSelfInfo("LISERDI", 1301, 5)));
        stream.AddRange(Frame(0x12, 0x34, aggregateBody.ToArray()));

        decoder.Feed(stream.ToArray(), DateTimeOffset.UtcNow);

        Assert.Contains(updates, update => update.ItemLevel == 1725);
        Assert.Contains(updates, update => update.MapId == 600777);
    }

    [Fact]
    public void GroupFinderRoomCapacityIsNotReportedAsLivePartySize()
    {
        var updates = DecodeWithIdentityAndGroupFinderRoom("LISERDI", 1301, "LISERDI", 1301, 1450);

        var update = Assert.Single(updates);
        Assert.Null(update.PartySize);
        Assert.Equal(1450, update.ItemLevel);
    }


    [Fact]
    public void LivePartyInfoReadsTheOwnItemLevelFromTheLocalMemberRow()
    {
        var updates = DecodeWithIdentityAndPartyInfo("LISERDI", 1301, "LISERDI", 1301, 1675);

        var update = Assert.Single(updates);
        Assert.Equal(2, update.PartySize);
        Assert.Equal(5, update.PartyCapacity);
        Assert.Equal(1675, update.ItemLevel);
    }

    [Theory]
    [InlineData("ALTNAME", 1301)]
    [InlineData("LISERDI", 1302)]
    public void LivePartyInfoDoesNotUseAnotherMembersItemLevel(string rosterName, ushort homeServerId)
    {
        var updates = DecodeWithIdentityAndPartyInfo("LISERDI", 1301, rosterName, homeServerId, 4321);

        var update = Assert.Single(updates);
        Assert.Null(update.ItemLevel);
    }

    private static List<Aion2SessionDataUpdate> DecodeWithIdentityAndPartyInfo(
        string activeName,
        ushort activeServerId,
        string rosterName,
        ushort homeServerId,
        uint itemLevel)
    {
        var updates = new List<Aion2SessionDataUpdate>();
        var decoder = new Aion2FrameDecoder();
        decoder.SessionDataDetected += updates.Add;

        var stream = new List<byte>();
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(IdentityFrame(BuildSelfInfo(activeName, activeServerId, 5)));
        stream.AddRange(PartyInfoFrame(2, 5, rosterName, homeServerId, itemLevel));

        decoder.Feed(stream.ToArray(), DateTimeOffset.UtcNow);
        return updates;
    }

    [Fact]
    public void PartyDisbandClearsTheLiveParty()
    {
        var updates = new List<Aion2SessionDataUpdate>();
        var decoder = new Aion2FrameDecoder();
        decoder.SessionDataDetected += updates.Add;

        var stream = new List<byte>();
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(PartyInfoFrame(3, 5));
        stream.AddRange(Frame(0x1F, 0x92, [8]));

        decoder.Feed(stream.ToArray(), DateTimeOffset.UtcNow);

        Assert.Contains(updates, update => update.PartySize == 3);
        Assert.Contains(updates, update => update.ClearParty);
    }

    private static byte[] PartyInfoFrame(
        byte memberCount,
        byte capacity,
        string firstMemberName = "Member1",
        ushort firstHomeServerId = 1301,
        uint firstItemLevel = 1000) =>
        Frame(
            0x00,
            0x92,
            PartyInfoBody(memberCount, capacity, firstMemberName, firstHomeServerId, firstItemLevel));

    private static byte[] PartyInfoBody(
        byte memberCount,
        byte capacity,
        string firstMemberName = "Member1",
        ushort firstHomeServerId = 1301,
        uint firstItemLevel = 1000)
    {
        var body = new List<byte> { 0 }; // No optional nine-byte block.
        WriteUInt64(body, 12345); // Party id.
        WriteUInt64(body, 67890); // Leader character id.
        WriteUInt32(body, capacity);
        body.AddRange([0x02, 0x01, 0x00, 0x02]);
        WriteVarUInt(body, memberCount);
        var boolByteIndex = -1;
        var bitIndex = 0;
        for (var index = 0; index < memberCount; index++)
        {
            var isFirst = index == 0;
            AddPartyMember(
                body,
                (byte)(index + 1),
                isFirst ? firstMemberName : $"Member{index + 1}",
                isFirst ? firstHomeServerId : (ushort)1301,
                isFirst ? firstItemLevel : 1000,
                ref boolByteIndex,
                ref bitIndex);
        }
        body.Add(0); // Party change reason.
        return body.ToArray();
    }

    private static void AddPartyMember(
        List<byte> body,
        byte slot,
        string name,
        ushort homeServerId,
        uint itemLevel,
        ref int boolByteIndex,
        ref int bitIndex)
    {
        body.Add(0); // No optional member fields.
        body.Add(slot);
        WriteUInt32(body, 0); // Entity id.
        WriteUInt16(body, homeServerId);
        WriteUInt16(body, homeServerId); // Current server.
        WritePartyString(body, new string('A', 36)); // Account id.
        WriteUInt64(body, (ulong)(12345 + slot)); // Character id.
        WritePartyString(body, name);
        WriteUInt32(body, 5); // Gladiator class code.
        WriteVarUInt(body, 1); // HP.
        WriteVarUInt(body, 1); // HP max.
        for (var value = 0; value < 6; value++)
        {
            WriteUInt32(body, 0);
        }
        WriteUInt64(body, 0); // Map and instance.
        WriteUInt32(body, 0); // Subzone.
        body.AddRange(new byte[12]); // Position.
        WritePartyBool(body, ref boolByteIndex, ref bitIndex, true); // Alive.
        WriteUInt32(body, 55); // Level.
        WriteUInt32(body, 0); // Conqueror level.
        WriteUInt32(body, itemLevel);
        WritePartyBool(body, ref boolByteIndex, ref bitIndex, true); // Can loot.
        WritePartyBool(body, ref boolByteIndex, ref bitIndex, true); // Logged in.
        WriteUInt64(body, 78000); // Combat power.
        body.Add(1); // Latency.
    }

    private static void WritePartyString(List<byte> body, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        WriteVarUInt(body, checked((uint)bytes.Length));
        body.AddRange(bytes);
    }

    private static void WritePartyBool(
        List<byte> body,
        ref int boolByteIndex,
        ref int bitIndex,
        bool value)
    {
        if (boolByteIndex < 0 || bitIndex == 8)
        {
            boolByteIndex = body.Count;
            body.Add(0);
            bitIndex = 0;
        }

        if (value)
        {
            body[boolByteIndex] |= (byte)(1 << bitIndex);
        }

        bitIndex++;
    }

    private static byte[] BuildGroupFinderRoomWithMember(string name, ushort serverId, uint gearScore)
    {
        var body = new List<byte>();
        WriteUInt32(body, 1234); // Room id.
        WritePartyString(body, "Looking for group");
        body.Add(5); // Room size.
        WriteUInt32(body, 600002); // Dungeon id.
        body.Add(0); // Stage.
        body.Add(0); // Faction.
        WriteUInt64(body, 12345); // Leader character id.

        var boolByteIndex = -1;
        var bitIndex = 0;
        WritePartyBool(body, ref boolByteIndex, ref bitIndex, false); // Public room.
        body.Add(0); // Join type.
        body.Add(0); // Recruiting state.
        WriteVarUInt(body, 1); // One slot record.

        body.Add(0x0C); // Home and current server ids are present.
        body.Add(1); // Slot number.
        WriteUInt64(body, 23456); // Character id.
        WritePartyString(body, name);
        WriteUInt32(body, 5); // Gladiator roster class.
        WriteUInt32(body, 55); // Level.
        WriteUInt32(body, gearScore); // Item level.
        WritePartyBool(body, ref boolByteIndex, ref bitIndex, true); // Online.
        WriteUInt16(body, serverId); // Home server.
        WriteUInt16(body, serverId); // Current server.
        body.Add(2); // Requested role: damage.
        WriteUInt64(body, 78000); // Combat power.
        body.Add(0); // Tickets.
        body.Add(0); // Mentoring.
        body.Add(1); // Latency.

        WriteVarUInt(body, 0); // No affixes.
        body.Add(1); // Room change reason.
        return body.ToArray();
    }

    private static void WriteUInt16(List<byte> bytes, ushort value)
    {
        Span<byte> buffer = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(buffer, value);
        bytes.AddRange(buffer.ToArray());
    }

    private static void WriteUInt32(List<byte> bytes, uint value)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, value);
        bytes.AddRange(buffer.ToArray());
    }

    private static void WriteUInt64(List<byte> bytes, ulong value)
    {
        Span<byte> buffer = stackalloc byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(buffer, value);
        bytes.AddRange(buffer.ToArray());
    }

    [Fact]
    public void RejectsUnknownServerIdsAndClasses()
    {
        Assert.False(Aion2IdentityParser.TryParseSelfInfo(
            BuildSelfInfo("LISERDI", 999, 5), DateTimeOffset.UtcNow, out _));
        Assert.False(Aion2IdentityParser.TryParseSelfInfo(
            BuildSelfInfo("LISERDI", 1301, 99), DateTimeOffset.UtcNow, out _));
    }

    [Fact]
    public void FrameDecoderExtractsOwnCombatPowerAndItemLevel()
    {
        var updates = new List<Aion2SessionDataUpdate>();
        var decoder = new Aion2FrameDecoder();
        decoder.SessionDataDetected += updates.Add;

        var stream = new List<byte>();
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(CombatPowerFrame(78_310, 85_000));
        stream.AddRange(ItemLevelFrame(1_597, 1_597));

        decoder.Feed(stream.ToArray(), DateTimeOffset.UtcNow);

        Assert.Contains(updates, update => update.CombatPower == 78_310);
        Assert.Contains(updates, update => update.ItemLevel == 1_597);
    }

    [Fact]
    public void StatsReceivedJustBeforeClericIdentityAreReplayedForTheNewCharacter()
    {
        var updates = new List<Aion2SessionDataUpdate>();
        var identities = new List<Aion2CharacterIdentity>();
        var decoder = new Aion2FrameDecoder();
        decoder.SessionDataDetected += updates.Add;
        decoder.IdentityDetected += identities.Add;

        var now = DateTimeOffset.UtcNow;
        var stream = new List<byte>();
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(CombatPowerFrame(78_310, 85_000));
        stream.AddRange(ItemLevelFrame(1_597, 1_597));
        stream.AddRange(IdentityFrame(BuildSelfInfo("Cleric", 1301, 29)));

        decoder.Feed(stream.ToArray(), now);

        Assert.Equal(Aion2Class.Cleric, Assert.Single(identities).Class);
        Assert.Contains(updates, update => update.CombatPower == 78_310 && update.ItemLevel == 1_597);
    }

    [Fact]
    public void FrameDecoderFindsIdentityAfterHeartbeatSynchronization()
    {
        var detected = new List<Aion2CharacterIdentity>();
        var decoder = new Aion2FrameDecoder();
        decoder.IdentityDetected += detected.Add;

        var stream = new List<byte>();
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(IdentityFrame(BuildSelfInfo("LISERDI", 1301, 5)));

        decoder.Feed(stream.Take(7).ToArray(), DateTimeOffset.UtcNow);
        decoder.Feed(stream.Skip(7).Take(13).ToArray(), DateTimeOffset.UtcNow);
        decoder.Feed(stream.Skip(20).ToArray(), DateTimeOffset.UtcNow);

        var identity = Assert.Single(detected);
        Assert.Equal("LISERDI", identity.CharacterName);
        Assert.Equal(Aion2Class.Gladiator, identity.Class);
    }

    private static byte[] BuildSelfInfo(string name, ushort serverId, uint classCode)
    {
        var bytes = new List<byte>();
        WriteVarUInt(bytes, 123456);
        bytes.AddRange(new byte[4]);
        bytes.Add(0x01);
        var encodedName = Encoding.UTF8.GetBytes(name);
        bytes.Add((byte)encodedName.Length);
        bytes.AddRange(encodedName);

        Span<byte> server = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(server, serverId);
        bytes.AddRange(server.ToArray());

        Span<byte> classBuffer = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(classBuffer, classCode);
        bytes.AddRange(classBuffer.ToArray());
        return bytes.ToArray();
    }

    private static byte[] HeartbeatFrame() =>
        [0x0E, 0x00, 0x36, 0, 0, 0, 0, 0, 0, 0, 0];

    private static byte[] CombatPowerFrame(ulong current, ulong best)
    {
        var body = new byte[16];
        BinaryPrimitives.WriteUInt64LittleEndian(body.AsSpan(0, 8), current);
        BinaryPrimitives.WriteUInt64LittleEndian(body.AsSpan(8, 8), best);
        return Frame(0x56, 0x36, body);
    }

    private static byte[] ItemLevelFrame(uint current, uint best)
    {
        var body = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(0, 4), current);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(4, 4), best);
        return Frame(0x1D, 0x56, body);
    }

    private static byte[] MapLoadFrame(uint mapId) =>
        Frame(0x21, 0x36, MapLoadBody(mapId));

    private static byte[] MapLoadBody(uint mapId)
    {
        var body = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(0, 4), 12);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(4, 4), mapId);
        return body;
    }

    private static byte[] PartyRosterFrame(byte partySize) =>
        Frame(0x02, 0x97, PartyRosterBody(partySize));

    private static byte[] PartyRosterBody(byte partySize)
    {
        var body = new byte[25];
        body[4] = 0;
        body[5] = partySize;
        body[23] = partySize;
        return body;
    }

    private static byte[] Frame(byte firstOpcode, byte secondOpcode, byte[] body)
    {
        // Frame lengths use a variable-length unsigned integer. Party fixtures
        // can exceed 127 bytes, so a single-byte prefix would corrupt the frame.
        var frame = new List<byte>();
        WriteVarUInt(frame, checked((uint)(body.Length + 6)));
        frame.Add(firstOpcode);
        frame.Add(secondOpcode);
        frame.AddRange(body);
        return frame.ToArray();
    }

    private static byte[] IdentityFrame(byte[] body)
    {
        var frame = new byte[body.Length + 3];
        frame[0] = checked((byte)(body.Length + 6));
        frame[1] = 0x33;
        frame[2] = 0x36;
        body.CopyTo(frame, 3);
        return frame;
    }

    private static void WriteVarUInt(List<byte> bytes, uint value)
    {
        while (value >= 0x80)
        {
            bytes.Add((byte)((value & 0x7F) | 0x80));
            value >>= 7;
        }

        bytes.Add((byte)value);
    }
}
