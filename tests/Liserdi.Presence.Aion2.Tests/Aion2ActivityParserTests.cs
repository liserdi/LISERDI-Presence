using System.Buffers.Binary;
using Liserdi.Presence.Aion2.Models;
using Liserdi.Presence.Aion2.Protocol;
using Xunit;

namespace Liserdi.Presence.Aion2.Tests;

public sealed class Aion2ActivityParserTests
{
    [Fact]
    public void MapLoadIncludesMapIdAndContentCode()
    {
        var observedAt = DateTimeOffset.Parse("2026-12-12T08:00:00Z");
        var body = new byte[44];
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(4, 4), 600002);
        body[43] = 79;

        var update = Assert.Single(Decode(Frame(0x21, 0x36, body), observedAt));

        Assert.Equal(600002, update.MapId);
        Assert.Equal((byte)79, update.MapContentCode);
    }

    [Fact]
    public void GatheringStartIsDetectedAsAnInProgressActivity()
    {
        var observedAt = DateTimeOffset.Parse("2026-12-12T08:00:00Z");
        var update = Assert.Single(Decode(Frame(0x31, 0x8D, GatheringStartBody()), observedAt));
        Assert.Equal(Aion2PlayerActivityKind.Gathering, update.PlayerActivity?.Kind);
        Assert.Equal(observedAt.AddMinutes(1), update.PlayerActivity?.ExpiresAtUtc);
        Assert.False(update.ClearPlayerActivity);
    }

    [Fact]
    public void GatheringResultKeepsActivityVisibleForFiveMinutes()
    {
        var observedAt = DateTimeOffset.Parse("2026-12-12T08:00:00Z");
        var update = Assert.Single(Decode(Frame(0x33, 0x8D, GatheringEndBody()), observedAt));
        Assert.Equal(Aion2PlayerActivityKind.Gathering, update.PlayerActivity?.Kind);
        Assert.Equal(observedAt.AddMinutes(5), update.PlayerActivity?.ExpiresAtUtc);
    }

    [Fact]
    public void CraftingStartIsDetectedAndExpiresWhenNoEndRecordArrives()
    {
        var observedAt = DateTimeOffset.Parse("2026-12-12T08:00:00Z");
        var update = Assert.Single(Decode(Frame(0x6F, 0x8D, CraftingStartBody()), observedAt));
        Assert.Equal(Aion2PlayerActivityKind.Crafting, update.PlayerActivity?.Kind);
        Assert.Equal(observedAt.AddMinutes(1), update.PlayerActivity?.ExpiresAtUtc);
    }

    [Fact]
    public void CraftingEndClearsTheCurrentActivity()
    {
        var observedAt = DateTimeOffset.Parse("2026-12-12T08:00:00Z");
        var update = Assert.Single(Decode(Frame(0x71, 0x8D, CraftingEndBody()), observedAt));
        Assert.True(update.ClearPlayerActivity);
        Assert.Null(update.PlayerActivity);
    }

    [Fact]
    public void EmbeddedGatheringAndCraftingRecordsAreDetected()
    {
        var observedAt = DateTimeOffset.Parse("2026-12-12T08:00:00Z");
        var aggregateBody = new List<byte> { 0xAA, 0xBB, 0xCC };
        aggregateBody.AddRange([0x31, 0x8D]);
        aggregateBody.AddRange(GatheringStartBody());
        aggregateBody.AddRange([0x6F, 0x8D]);
        aggregateBody.AddRange(CraftingStartBody());
        var updates = Decode(Frame(0x12, 0x34, aggregateBody.ToArray()), observedAt);
        Assert.Equal(2, updates.Count);
        Assert.Equal(Aion2PlayerActivityKind.Gathering, updates[0].PlayerActivity?.Kind);
        Assert.Equal(Aion2PlayerActivityKind.Crafting, updates[1].PlayerActivity?.Kind);
    }

    [Fact]
    public void RefusedGatheringAndMalformedCraftingRecordsAreIgnored()
    {
        var observedAt = DateTimeOffset.Parse("2026-12-12T08:00:00Z");
        var refusedGathering = GatheringStartBody();
        refusedGathering[0] = 0x1C;
        var malformedCrafting = CraftingStartBody();
        malformedCrafting[^1] = 0x01;
        var updates = Decode(Frame(0x31, 0x8D, refusedGathering), observedAt);
        updates.AddRange(Decode(Frame(0x6F, 0x8D, malformedCrafting), observedAt));
        Assert.Empty(updates);
    }

    private static List<Aion2SessionDataUpdate> Decode(byte[] frame, DateTimeOffset observedAt)
    {
        var decoder = new Aion2FrameDecoder();
        var updates = new List<Aion2SessionDataUpdate>();
        decoder.SessionDataDetected += updates.Add;
        var stream = new List<byte>();
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(frame);
        decoder.Feed(stream.ToArray(), observedAt);
        return updates;
    }

    private static byte[] GatheringStartBody()
    {
        var body = new List<byte> { 0, 0 };
        WriteVarUInt(body, 12345);
        WriteUInt32(body, 1);
        body.Add(1);
        body.AddRange([0, 0, 1, 0, 0, 0, 1]);
        body.Add(0);
        body.Add(1);
        body.AddRange(new byte[25]);
        return body.ToArray();
    }

    private static byte[] GatheringEndBody()
    {
        var body = new List<byte> { 0, 0 };
        WriteVarUInt(body, 12345);
        WriteUInt32(body, 630123456);
        WriteUInt32(body, 1);
        return body.ToArray();
    }

    private static byte[] CraftingStartBody()
    {
        var body = new List<byte> { 0, 0 };
        WriteVarUInt(body, 54321);
        WriteUInt32(body, 630123456);
        body.Add(1);
        body.Add(0);
        body.Add(1);
        body.Add(0);
        body.Add(0);
        WriteUInt32(body, 100);
        WriteUInt32(body, 100);
        body.Add(0);
        return body.ToArray();
    }

    private static byte[] CraftingEndBody()
    {
        var body = new List<byte> { 0, 0 };
        WriteVarUInt(body, 54321);
        body.Add(3);
        return body.ToArray();
    }

    private static byte[] HeartbeatFrame() =>
        [0x0E, 0x00, 0x36, 0, 0, 0, 0, 0, 0, 0, 0];

    private static byte[] Frame(byte firstOpcode, byte secondOpcode, byte[] body)
    {
        var frame = new byte[body.Length + 3];
        frame[0] = checked((byte)(body.Length + 6));
        frame[1] = firstOpcode;
        frame[2] = secondOpcode;
        body.CopyTo(frame, 3);
        return frame;
    }

    private static void WriteUInt32(List<byte> bytes, uint value)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, value);
        bytes.AddRange(buffer.ToArray());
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
