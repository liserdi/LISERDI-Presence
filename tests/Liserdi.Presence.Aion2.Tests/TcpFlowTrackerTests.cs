using System.Buffers.Binary;
using System.Net;
using System.Text;
using Liserdi.Presence.Aion2.Capture;
using Liserdi.Presence.Aion2.Models;
using Xunit;

namespace Liserdi.Presence.Aion2.Tests;

public sealed class TcpFlowTrackerTests
{
    private static readonly Aion2FlowKey Flow = new(
        IPAddress.Parse("203.0.113.10"), 443, IPAddress.Parse("192.0.2.25"), 51515);

    private static readonly Aion2FlowKey NextServerFlow = new(
        IPAddress.Parse("203.0.113.11"), 443, IPAddress.Parse("192.0.2.25"), 51515);

    private static readonly DateTimeOffset Start = DateTimeOffset.Parse("2026-12-12T06:00:00Z");

    [Fact]
    public void ReassemblesOutOfOrderSegments()
    {
        var tracker = new TcpFlowTracker();
        var identities = new List<Aion2CharacterIdentity>();
        tracker.IdentityDetected += identities.Add;
        byte[] stream = [.. Heartbeat(), .. Heartbeat(), .. Heartbeat(), .. Identity()];
        var split = stream.Length / 2;

        tracker.AcceptSegment(Flow, 1000, true, false, [], Start);
        tracker.AcceptSegment(Flow, 1001u + (uint)split, false, false, stream.AsSpan(split), Start);
        tracker.AcceptSegment(Flow, 1001, false, false, stream.AsSpan(0, split), Start);

        Assert.Equal("LISERDI", Assert.Single(identities).CharacterName);
    }

    [Fact]
    public void RecoversWhenASegmentIsLostForever()
    {
        var tracker = new TcpFlowTracker();
        var identities = new List<Aion2CharacterIdentity>();
        tracker.IdentityDetected += identities.Add;
        byte[] head = [.. Heartbeat(), .. Heartbeat(), .. Heartbeat()];
        byte[] afterGap = [.. Heartbeat(), .. Identity()];
        var gapStart = 1001u + (uint)head.Length;

        tracker.AcceptSegment(Flow, 1000, true, false, [], Start);
        tracker.AcceptSegment(Flow, 1001, false, false, head, Start);
        tracker.AcceptSegment(Flow, gapStart + 50, false, false, afterGap, Start);
        Assert.Empty(identities);

        tracker.AcceptSegment(
            Flow, gapStart + 50 + (uint)afterGap.Length, false, false, Heartbeat(), Start.AddSeconds(3));

        Assert.Single(identities);
    }

    [Fact]
    public void FollowsTheNewServerConnectionAfterRedirect()
    {
        var tracker = new TcpFlowTracker();
        var redirectedFlows = new List<Aion2FlowKey>();
        tracker.GameFlowRedirectDetected += redirectedFlows.Add;

        byte[] firstServerStream = [.. Heartbeat(), .. Heartbeat(), .. Heartbeat()];
        tracker.AcceptSegment(Flow, 1000, true, false, [], Start);
        tracker.AcceptSegment(Flow, 1001, false, false, firstServerStream, Start);
        Assert.Equal(Flow, tracker.ActiveFlow);

        var redirect = ServerRedirect();
        var redirectSequence = 1001u + (uint)firstServerStream.Length;
        tracker.AcceptSegment(Flow, redirectSequence, false, false, redirect, Start.AddMilliseconds(100));

        Assert.Null(tracker.ActiveFlow);
        Assert.Equal(Flow, Assert.Single(redirectedFlows));

        byte[] nextServerStream =
        [
            .. Heartbeat(),
            .. Heartbeat(),
            .. Heartbeat(),
            .. MapLoad(600021)
        ];
        tracker.AcceptSegment(NextServerFlow, 2000, true, false, [], Start.AddMilliseconds(200));
        tracker.AcceptSegment(NextServerFlow, 2001, false, false, nextServerStream, Start.AddMilliseconds(200));

        Assert.Equal(NextServerFlow, tracker.ActiveFlow);
        Assert.Equal(600021, tracker.GetDiagnostics().LastMapId);

        // Late packets from the retiring server must not reclaim the active-flow slot.
        tracker.AcceptSegment(
            Flow,
            redirectSequence + (uint)redirect.Length,
            false,
            false,
            Heartbeat(),
            Start.AddMilliseconds(300));

        Assert.Equal(NextServerFlow, tracker.ActiveFlow);
    }

    [Fact]
    public void ActiveFlowCloseRequestsARescanEvenWithoutRedirectRecord()
    {
        var tracker = new TcpFlowTracker();
        var endedFlows = new List<Aion2FlowKey>();
        tracker.GameFlowEnded += endedFlows.Add;

        byte[] stream = [.. Heartbeat(), .. Heartbeat(), .. Heartbeat()];
        tracker.AcceptSegment(Flow, 1000, true, false, [], Start);
        tracker.AcceptSegment(Flow, 1001, false, false, stream, Start);
        Assert.Equal(Flow, tracker.ActiveFlow);

        tracker.AcceptSegment(Flow, 1001u + (uint)stream.Length, false, true, [], Start.AddSeconds(1));

        Assert.Null(tracker.ActiveFlow);
        Assert.Equal(Flow, Assert.Single(endedFlows));
        Assert.Null(tracker.LastGameDataAtUtc);
    }

    [Fact]
    public void ReportsOwnCombatPowerAndItemLevelUpdatesInCaptureDiagnostics()
    {
        var tracker = new TcpFlowTracker();
        byte[] stream =
        [
            .. Heartbeat(), .. Heartbeat(), .. Heartbeat(),
            .. CombatPowerFrame(78_310, 85_000),
            .. ItemLevelFrame(1_597, 1_597)
        ];

        tracker.AcceptSegment(Flow, 1000, true, false, [], Start);
        tracker.AcceptSegment(Flow, 1001, false, false, stream, Start);

        var diagnostics = tracker.GetDiagnostics();
        Assert.Equal(1, diagnostics.CombatPowerUpdatesDetected);
        Assert.Equal(1, diagnostics.ItemLevelUpdatesDetected);
        Assert.Equal(78_310, diagnostics.LastCombatPower);
        Assert.Equal(1_597, diagnostics.LastItemLevel);
    }


    [Fact]
    public void ResetClearsTrackedFlowsAndCaptureDiagnostics()
    {
        var tracker = new TcpFlowTracker();
        byte[] stream = [.. Heartbeat(), .. Heartbeat(), .. Heartbeat(), .. MapLoad()];

        tracker.AcceptSegment(Flow, 1000, true, false, [], Start);
        tracker.AcceptSegment(Flow, 1001, false, false, stream, Start);
        Assert.Equal(Flow, tracker.ActiveFlow);
        Assert.Equal(1, tracker.GetDiagnostics().MapUpdatesDetected);

        tracker.Reset();

        var diagnostics = tracker.GetDiagnostics();
        Assert.Null(tracker.ActiveFlow);
        Assert.Null(tracker.LastGameDataAtUtc);
        Assert.Equal(0, diagnostics.HeartbeatMatches);
        Assert.Equal(0, diagnostics.FramesDecoded);
        Assert.Equal(0, diagnostics.MapUpdatesDetected);
        Assert.Null(diagnostics.LastMapId);
    }

    [Fact]
    public void ReportsDecodedMapUpdatesInCaptureDiagnostics()
    {
        var tracker = new TcpFlowTracker();
        byte[] stream = [.. Heartbeat(), .. Heartbeat(), .. Heartbeat(), .. MapLoad()];

        tracker.AcceptSegment(Flow, 1000, true, false, [], Start);
        tracker.AcceptSegment(Flow, 1001, false, false, stream, Start);

        var diagnostics = tracker.GetDiagnostics();
        Assert.Equal(1, diagnostics.MapUpdatesDetected);
        Assert.Equal(600002, diagnostics.LastMapId);
        Assert.Equal((byte)79, diagnostics.LastMapContentCode);
    }

    private static byte[] MapLoad(int mapId = 600002)
    {
        var body = new byte[44];
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(4, 4), (uint)mapId);
        body[43] = 79;
        return [(byte)(body.Length + 6), 0x21, 0x36, .. body];
    }

    private static byte[] ServerRedirect() => [0x06, 0x16, 0x36];

    private static byte[] CombatPowerFrame(ulong current, ulong best)
    {
        var body = new byte[16];
        BinaryPrimitives.WriteUInt64LittleEndian(body.AsSpan(0, 8), current);
        BinaryPrimitives.WriteUInt64LittleEndian(body.AsSpan(8, 8), best);
        return [(byte)(body.Length + 6), 0x56, 0x36, .. body];
    }

    private static byte[] ItemLevelFrame(uint current, uint best)
    {
        var body = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(0, 4), current);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(4, 4), best);
        return [(byte)(body.Length + 6), 0x1D, 0x56, .. body];
    }

    private static byte[] Heartbeat() => [0x0E, 0x00, 0x36, 0, 0, 0, 0, 0, 0, 0, 0];

    private static byte[] Identity()
    {
        var name = Encoding.UTF8.GetBytes("LISERDI");
        var server = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(server, 1301);
        byte[] body = [0x40, 0, 0, 0, 0, 0x01, (byte)name.Length, .. name, .. server, 5, 0, 0, 0];
        return [(byte)(body.Length + 6), 0x33, 0x36, .. body];
    }
}
