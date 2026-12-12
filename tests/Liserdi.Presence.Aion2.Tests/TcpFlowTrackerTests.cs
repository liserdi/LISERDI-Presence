using System.Buffers.Binary;
using System.Net;
using System.Text;
using Liserdi.Presence.Aion2.Capture;
using Liserdi.Presence.Aion2.Models;
using Xunit;

namespace Liserdi.Presence.Aion2.Tests;

public sealed class TcpFlowTrackerTests
{
    [Fact]
    public void DetectsCharacterAfterReassemblingOutOfOrderTcpSegments()
    {
        var tracker = new TcpFlowTracker();
        var identities = new List<Aion2CharacterIdentity>();
        var detectedFlows = new List<Aion2FlowKey>();
        tracker.IdentityDetected += identities.Add;
        tracker.GameFlowDetected += detectedFlows.Add;

        var flow = new Aion2FlowKey(
            IPAddress.Parse("203.0.113.10"),
            443,
            IPAddress.Parse("192.0.2.25"),
            51515);
        var now = DateTimeOffset.Parse("2026-12-12T06:00:00Z");
        var stream = BuildGameStream("LISERDI", 1301, 5);
        var split = stream.Length / 2;

        tracker.AcceptSegment(flow, 1000, isSyn: true, isFinOrReset: false, [], now);

        // Deliver the second half first; TCP reassembly must hold it until the missing first half arrives.
        tracker.AcceptSegment(
            flow,
            1001u + (uint)split,
            isSyn: false,
            isFinOrReset: false,
            stream.AsSpan(split),
            now.AddMilliseconds(5));

        tracker.AcceptSegment(
            flow,
            1001,
            isSyn: false,
            isFinOrReset: false,
            stream.AsSpan(0, split),
            now.AddMilliseconds(10));

        var identity = Assert.Single(identities);
        Assert.Equal("LISERDI", identity.CharacterName);
        Assert.Equal("1301", identity.ServerId);
        Assert.Equal(Aion2Class.Gladiator, identity.Class);
        Assert.Single(detectedFlows);

        var diagnostics = tracker.GetDiagnostics();
        Assert.True(diagnostics.HeartbeatMatches >= 3);
        Assert.Equal(1, diagnostics.GameFlowsDetected);
        Assert.True(diagnostics.FramesDecoded >= 4);
        Assert.Equal(1, diagnostics.IdentitiesDetected);
    }

    private static byte[] BuildGameStream(string characterName, ushort serverId, uint classCode)
    {
        var stream = new List<byte>();
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(HeartbeatFrame());
        stream.AddRange(IdentityFrame(BuildSelfInfo(characterName, serverId, classCode)));
        return stream.ToArray();
    }

    private static byte[] HeartbeatFrame() =>
        [0x0E, 0x00, 0x36, 0, 0, 0, 0, 0, 0, 0, 0];

    private static byte[] IdentityFrame(byte[] body)
    {
        var frame = new byte[body.Length + 3];
        frame[0] = checked((byte)(body.Length + 6));
        frame[1] = 0x33;
        frame[2] = 0x36;
        body.CopyTo(frame, 3);
        return frame;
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
