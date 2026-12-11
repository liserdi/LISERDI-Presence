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
        stream.AddRange(PartyRosterFrame(4));

        decoder.Feed(stream.ToArray(), DateTimeOffset.UtcNow);

        Assert.Contains(updates, update => update.MapId == 600123);
        Assert.Contains(updates, update => update.PartySize == 4);
    }

    [Fact]
    public void FrameDecoderFindsMapAndPartyUpdatesInsideAggregateMessages()
    {
        var updates = new List<Aion2SessionDataUpdate>();
        var decoder = new Aion2FrameDecoder();
        decoder.SessionDataDetected += updates.Add;

        var aggregateBody = new List<byte> { 0x7A, 0x21, 0x36 };
        aggregateBody.AddRange(MapLoadBody(600321));
        aggregateBody.AddRange([0x02, 0x97]);
        aggregateBody.AddRange(PartyRosterBody(3));

        var stream = new List<byte>();
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(Frame(0x12, 0x34, aggregateBody.ToArray()));

        decoder.Feed(stream.ToArray(), DateTimeOffset.UtcNow);

        Assert.Contains(updates, update => update.MapId == 600321);
        Assert.Contains(updates, update => update.PartySize == 3);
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
        var frame = new byte[body.Length + 3];
        frame[0] = checked((byte)(body.Length + 6));
        frame[1] = firstOpcode;
        frame[2] = secondOpcode;
        body.CopyTo(frame, 3);
        return frame;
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
