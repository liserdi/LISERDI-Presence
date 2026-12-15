using Liserdi.Presence.Aion2.Models;
using Liserdi.Presence.Aion2.Protocol;

namespace Liserdi.Presence.Aion2.Capture;

/// <summary>Counters for each capture stage. No packet data is retained.</summary>
public sealed record Aion2CaptureDiagnostics(
    long HeartbeatMatches,
    long GameFlowsDetected,
    long FramesDecoded,
    long InvalidFrames,
    long InvalidBundles,
    long IdentitiesDetected,
    long MapUpdatesDetected,
    long ActivityUpdatesDetected,
    long PartyUpdatesDetected,
    int? LastMapId,
    byte? LastMapContentCode,
    long CombatPowerUpdatesDetected,
    long ItemLevelUpdatesDetected,
    long? LastCombatPower,
    int? LastItemLevel);

public sealed class TcpFlowTracker
{
    private const int MaximumFlows = 128;
    private const int MaximumPendingSegments = 32;
    private const int MaximumOutOfOrderDistance = 64 * 1024;
    private const int MaximumCandidateBytes = 256 * 1024;
    private static readonly TimeSpan FlowLifetime = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan GapTimeout = TimeSpan.FromSeconds(2);

    private readonly Dictionary<Aion2FlowKey, FlowState> _flows = new();
    private readonly object _gate = new();
    private long _heartbeatMatches;
    private long _gameFlowsDetected;
    private long _framesDecoded;
    private long _invalidFrames;
    private long _invalidBundles;
    private long _identitiesDetected;
    private long _mapUpdatesDetected;
    private long _activityUpdatesDetected;
    private long _partyUpdatesDetected;
    private long _combatPowerUpdatesDetected;
    private long _itemLevelUpdatesDetected;
    private int _lastMapId;
    private int _lastMapContentCode = -1;
    private long _lastCombatPower;
    private int _lastItemLevel;

    public event Action<Aion2FlowKey>? GameFlowDetected;
    public event Action<Aion2CharacterIdentity>? IdentityDetected;
    public event Action<Aion2SessionDataUpdate>? SessionDataDetected;
    public event Action<ushort, int, DateTimeOffset>? ProtocolRecordObserved;
    public event Action<Aion2FlowKey>? GameFlowRedirectDetected;
    public event Action<Aion2FlowKey>? GameFlowEnded;

    public Aion2FlowKey? ActiveFlow { get; private set; }
    public DateTimeOffset? LastGameDataAtUtc { get; private set; }

    public Aion2CaptureDiagnostics GetDiagnostics()
    {
        var lastMapId = Volatile.Read(ref _lastMapId);
        var lastMapContentCode = Volatile.Read(ref _lastMapContentCode);
        var lastCombatPower = Volatile.Read(ref _lastCombatPower);
        var lastItemLevel = Volatile.Read(ref _lastItemLevel);
        return new Aion2CaptureDiagnostics(
            Interlocked.Read(ref _heartbeatMatches),
            Interlocked.Read(ref _gameFlowsDetected),
            Interlocked.Read(ref _framesDecoded),
            Interlocked.Read(ref _invalidFrames),
            Interlocked.Read(ref _invalidBundles),
            Interlocked.Read(ref _identitiesDetected),
            Interlocked.Read(ref _mapUpdatesDetected),
            Interlocked.Read(ref _activityUpdatesDetected),
            Interlocked.Read(ref _partyUpdatesDetected),
            lastMapId > 0 ? lastMapId : null,
            lastMapContentCode >= 0 ? (byte)lastMapContentCode : null,
            Interlocked.Read(ref _combatPowerUpdatesDetected),
            Interlocked.Read(ref _itemLevelUpdatesDetected),
            lastCombatPower > 0 ? lastCombatPower : null,
            lastItemLevel > 0 ? lastItemLevel : null);
    }

    public void AcceptSegment(
        Aion2FlowKey key,
        uint sequenceNumber,
        bool isSyn,
        bool isFinOrReset,
        ReadOnlySpan<byte> payload,
        DateTimeOffset receivedAtUtc)
    {
        if (payload.IsEmpty && !isSyn && !isFinOrReset)
        {
            return;
        }

        lock (_gate)
        {
            Prune(receivedAtUtc);

            // A SYN starts a new connection, even when Windows reuses the same ports.
            if (isSyn)
            {
                _flows.Remove(key);
            }

            if (!_flows.TryGetValue(key, out var flow))
            {
                if (_flows.Count >= MaximumFlows)
                {
                    RemoveOldestFlow();
                }

                flow = new FlowState(key, OnIdentityDetected, OnSessionDataDetected, OnServerRedirectDetected, OnProtocolRecordObserved);
                _flows.Add(key, flow);
            }

            flow.LastSeenAtUtc = receivedAtUtc;

            var newlyOrdered = flow.Reassemble(sequenceNumber, isSyn, payload, receivedAtUtc, out var skippedGap);
            if (skippedGap)
            {
                // Bytes were lost by the capture driver: the decoder must find a new frame boundary.
                flow.Decoder.Reset();
            }

            var heartbeatsBefore = flow.HeartbeatMatches;
            var framesBefore = flow.Decoder.FramesDecoded;
            var invalidFramesBefore = flow.Decoder.InvalidFrames;
            var invalidBundlesBefore = flow.Decoder.InvalidBundles;

            foreach (var segment in newlyOrdered)
            {
                if (flow.IsGameFlow)
                {
                    // A flow that announced a server handoff is retired. It must not
                    // become active again while the replacement server is being detected.
                    if (!flow.IsRedirecting)
                    {
                        if (ActiveFlow is null || ActiveFlow.Value != key)
                        {
                            ActiveFlow = key;
                            GameFlowDetected?.Invoke(key);
                        }

                        LastGameDataAtUtc = receivedAtUtc;
                        flow.Decoder.Feed(segment, receivedAtUtc);
                    }
                }
                else if (flow.AppendCandidate(segment, receivedAtUtc) && !flow.IsRedirecting)
                {
                    ActiveFlow = key;
                    LastGameDataAtUtc = receivedAtUtc;
                    Interlocked.Increment(ref _gameFlowsDetected);
                    GameFlowDetected?.Invoke(key);
                }
            }

            Interlocked.Add(ref _heartbeatMatches, flow.HeartbeatMatches - heartbeatsBefore);
            Interlocked.Add(ref _framesDecoded, flow.Decoder.FramesDecoded - framesBefore);
            Interlocked.Add(ref _invalidFrames, flow.Decoder.InvalidFrames - invalidFramesBefore);
            Interlocked.Add(ref _invalidBundles, flow.Decoder.InvalidBundles - invalidBundlesBefore);

            if (isFinOrReset)
            {
                _flows.Remove(key);
                if (ActiveFlow is { } active && active == key)
                {
                    ActiveFlow = null;
                    LastGameDataAtUtc = null;
                    GameFlowEnded?.Invoke(key);
                }
            }
        }
    }

    public void ResetActiveFlow()
    {
        lock (_gate)
        {
            ActiveFlow = null;
            LastGameDataAtUtc = null;
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _flows.Clear();
            ActiveFlow = null;
            LastGameDataAtUtc = null;

            Interlocked.Exchange(ref _heartbeatMatches, 0);
            Interlocked.Exchange(ref _gameFlowsDetected, 0);
            Interlocked.Exchange(ref _framesDecoded, 0);
            Interlocked.Exchange(ref _invalidFrames, 0);
            Interlocked.Exchange(ref _invalidBundles, 0);
            Interlocked.Exchange(ref _identitiesDetected, 0);
            Interlocked.Exchange(ref _mapUpdatesDetected, 0);
            Interlocked.Exchange(ref _activityUpdatesDetected, 0);
            Interlocked.Exchange(ref _partyUpdatesDetected, 0);
            Interlocked.Exchange(ref _combatPowerUpdatesDetected, 0);
            Interlocked.Exchange(ref _itemLevelUpdatesDetected, 0);

            Volatile.Write(ref _lastMapId, 0);
            Volatile.Write(ref _lastMapContentCode, -1);
            Volatile.Write(ref _lastCombatPower, 0);
            Volatile.Write(ref _lastItemLevel, 0);
        }
    }

    private void OnIdentityDetected(Aion2CharacterIdentity identity)
    {
        Interlocked.Increment(ref _identitiesDetected);
        IdentityDetected?.Invoke(identity);
    }

    private void OnSessionDataDetected(Aion2SessionDataUpdate update)
    {
        if (update.MapId is int mapId)
        {
            Interlocked.Increment(ref _mapUpdatesDetected);
            Volatile.Write(ref _lastMapId, mapId);
            Volatile.Write(ref _lastMapContentCode, update.MapContentCode ?? -1);
        }

        if (update.PlayerActivity is not null || update.ClearPlayerActivity)
        {
            Interlocked.Increment(ref _activityUpdatesDetected);
        }

        if (update.PartySize is not null)
        {
            Interlocked.Increment(ref _partyUpdatesDetected);
        }

        if (update.CombatPower is long combatPower)
        {
            Interlocked.Increment(ref _combatPowerUpdatesDetected);
            Volatile.Write(ref _lastCombatPower, combatPower);
        }

        if (update.ItemLevel is int itemLevel)
        {
            Interlocked.Increment(ref _itemLevelUpdatesDetected);
            Volatile.Write(ref _lastItemLevel, itemLevel);
        }

        SessionDataDetected?.Invoke(update);
    }

    private void OnProtocolRecordObserved(ushort opcode, int frameLength, DateTimeOffset observedAtUtc)
    {
        ProtocolRecordObserved?.Invoke(opcode, frameLength, observedAtUtc);
    }

    private void OnServerRedirectDetected(Aion2FlowKey key)
    {
        if (ActiveFlow is not { } active || active != key)
        {
            return;
        }

        ActiveFlow = null;
        LastGameDataAtUtc = null;
        GameFlowRedirectDetected?.Invoke(key);
    }

    private void Prune(DateTimeOffset now)
    {
        List<Aion2FlowKey>? expired = null;
        foreach (var pair in _flows)
        {
            if (now - pair.Value.LastSeenAtUtc > FlowLifetime)
            {
                (expired ??= []).Add(pair.Key);
            }
        }

        if (expired is null)
        {
            return;
        }

        foreach (var key in expired)
        {
            _flows.Remove(key);
            if (ActiveFlow == key)
            {
                ActiveFlow = null;
                LastGameDataAtUtc = null;
            }
        }
    }

    private void RemoveOldestFlow()
    {
        var oldest = _flows.MinBy(pair => pair.Value.LastSeenAtUtc);
        if (!oldest.Equals(default(KeyValuePair<Aion2FlowKey, FlowState>)))
        {
            _flows.Remove(oldest.Key);
        }
    }

    private sealed class FlowState
    {
        private const int HeartbeatThreshold = 3;

        private readonly List<byte> _candidateBuffer = [];
        private readonly Dictionary<uint, byte[]> _outOfOrder = [];
        private int _scannedLength;
        private int _heartbeatCount;
        private uint? _nextSequence;
        private DateTimeOffset? _gapSinceUtc;

        public FlowState(
            Aion2FlowKey key,
            Action<Aion2CharacterIdentity> identitySink,
            Action<Aion2SessionDataUpdate> sessionDataSink,
            Action<Aion2FlowKey> redirectSink,
            Action<ushort, int, DateTimeOffset> recordSink)
        {
            Decoder.IdentityDetected += identitySink;
            Decoder.SessionDataDetected += sessionDataSink;
            Decoder.ProtocolRecordObserved += recordSink;
            Decoder.ServerRedirectDetected += () =>
            {
                IsRedirecting = true;
                redirectSink(key);
            };
        }

        public Aion2FrameDecoder Decoder { get; } = new();
        public DateTimeOffset LastSeenAtUtc { get; set; }
        public bool IsGameFlow { get; private set; }
        public bool IsRedirecting { get; private set; }
        public long HeartbeatMatches { get; private set; }

        public List<byte[]> Reassemble(
            uint sequenceNumber,
            bool isSyn,
            ReadOnlySpan<byte> payload,
            DateTimeOffset receivedAtUtc,
            out bool skippedGap)
        {
            skippedGap = false;
            var ready = new List<byte[]>(2);
            if (isSyn)
            {
                _nextSequence = sequenceNumber + 1;
            }

            if (payload.IsEmpty)
            {
                return ready;
            }

            var dataSequence = sequenceNumber + (isSyn ? 1u : 0u);
            _nextSequence ??= dataSequence;
            var delta = unchecked((int)(dataSequence - _nextSequence.Value));

            if (delta <= 0)
            {
                var overlap = -(long)delta;
                if (overlap >= payload.Length)
                {
                    return ready;
                }

                AppendContiguous(payload[(int)overlap..], ready);
                DrainPending(ready);
                _gapSinceUtc = _outOfOrder.Count == 0 ? null : receivedAtUtc;
                return ready;
            }

            var tooFar = delta > MaximumOutOfOrderDistance;
            if (!tooFar)
            {
                if (!_outOfOrder.TryGetValue(dataSequence, out var existing) || existing.Length < payload.Length)
                {
                    _outOfOrder[dataSequence] = payload.ToArray();
                }

                _gapSinceUtc ??= receivedAtUtc;
                if (_outOfOrder.Count < MaximumPendingSegments &&
                    receivedAtUtc - _gapSinceUtc.Value < GapTimeout)
                {
                    return ready;
                }
            }

            // The missing segment will not arrive. Continue after the gap instead of stalling forever.
            skippedGap = true;
            if (tooFar)
            {
                _outOfOrder.Clear();
                _nextSequence = dataSequence;
                AppendContiguous(payload, ready);
            }
            else
            {
                var expected = _nextSequence.Value;
                _nextSequence = _outOfOrder.Keys.MinBy(sequence => unchecked((int)(sequence - expected)));
                DrainPending(ready);
            }

            _gapSinceUtc = _outOfOrder.Count == 0 ? null : receivedAtUtc;
            return ready;
        }

        private void DrainPending(List<byte[]> ready)
        {
            while (_outOfOrder.Count > 0)
            {
                uint? match = null;
                foreach (var sequence in _outOfOrder.Keys)
                {
                    if (unchecked((int)(sequence - _nextSequence!.Value)) <= 0)
                    {
                        match = sequence;
                        break;
                    }
                }

                if (match is not uint found || !_outOfOrder.Remove(found, out var pending))
                {
                    return;
                }

                var overlap = unchecked((int)(_nextSequence!.Value - found));
                if (overlap < pending.Length)
                {
                    AppendContiguous(pending.AsSpan(overlap), ready);
                }
            }
        }

        private void AppendContiguous(ReadOnlySpan<byte> payload, List<byte[]> ready)
        {
            _nextSequence = _nextSequence!.Value + (uint)payload.Length;
            ready.Add(payload.ToArray());
        }

        public bool AppendCandidate(ReadOnlySpan<byte> data, DateTimeOffset receivedAtUtc)
        {
            _candidateBuffer.AddRange(data);

            for (var index = Math.Max(0, _scannedLength - 2);
                 index + 2 < _candidateBuffer.Count;
                 index++)
            {
                if (IsHeartbeatAt(index))
                {
                    _heartbeatCount++;
                    HeartbeatMatches++;
                }
            }

            _scannedLength = _candidateBuffer.Count;
            if (_heartbeatCount >= HeartbeatThreshold)
            {
                IsGameFlow = true;
                var initialStream = _candidateBuffer.ToArray();
                _candidateBuffer.Clear();
                Decoder.Feed(initialStream, receivedAtUtc);
                return true;
            }

            if (_candidateBuffer.Count > MaximumCandidateBytes)
            {
                var keep = _candidateBuffer.TakeLast(2).ToArray();
                _candidateBuffer.Clear();
                _candidateBuffer.AddRange(keep);
                _scannedLength = 0;
                _heartbeatCount = 0;
            }

            return false;
        }

        private bool IsHeartbeatAt(int index)
        {
            var current = _candidateBuffer;
            return (current[index] == 0x0E || current[index] == 0x06) &&
                   current[index + 1] == 0x00 &&
                   current[index + 2] == 0x36;
        }
    }
}
