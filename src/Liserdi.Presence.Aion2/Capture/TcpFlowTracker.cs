using Liserdi.Presence.Aion2.Models;
using Liserdi.Presence.Aion2.Protocol;

namespace Liserdi.Presence.Aion2.Capture;

public sealed class TcpFlowTracker
{
    private const int MaximumFlows = 128;
    private const int MaximumPendingSegments = 32;
    private const int MaximumOutOfOrderDistance = 64 * 1024;
    private const int MaximumCandidateBytes = 256 * 1024;
    private static readonly TimeSpan FlowLifetime = TimeSpan.FromMinutes(2);

    private readonly Dictionary<Aion2FlowKey, FlowState> _flows = new();
    private readonly object _gate = new();
    private long _heartbeatMatches;
    private long _gameFlowsDetected;
    private long _framesDecoded;
    private long _invalidFrames;
    private long _invalidBundles;
    private long _identitiesDetected;

    public event Action<Aion2FlowKey>? GameFlowDetected;
    public event Action<Aion2CharacterIdentity>? IdentityDetected;
    public event Action<Aion2SessionDataUpdate>? SessionDataDetected;

    public Aion2FlowKey? ActiveFlow { get; private set; }
    public DateTimeOffset? LastGameDataAtUtc { get; private set; }

    public Aion2CaptureDiagnostics GetDiagnostics() => new(
        Interlocked.Read(ref _heartbeatMatches),
        Interlocked.Read(ref _gameFlowsDetected),
        Interlocked.Read(ref _framesDecoded),
        Interlocked.Read(ref _invalidFrames),
        Interlocked.Read(ref _invalidBundles),
        Interlocked.Read(ref _identitiesDetected));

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

            if (!_flows.TryGetValue(key, out var flow))
            {
                if (_flows.Count >= MaximumFlows)
                {
                    RemoveOldestFlow();
                }

                flow = new FlowState(OnIdentityDetected, OnSessionDataDetected);
                _flows.Add(key, flow);
            }

            flow.LastSeenAtUtc = receivedAtUtc;
            if (isFinOrReset)
            {
                flow.CloseRequested = true;
            }

            var newlyOrdered = flow.Reassemble(sequenceNumber, isSyn, payload);
            foreach (var segment in newlyOrdered)
            {
                if (flow.IsGameFlow)
                {
                    if (ActiveFlow is null || ActiveFlow.Value != key)
                    {
                        ActiveFlow = key;
                        Interlocked.Increment(ref _gameFlowsDetected);
                        GameFlowDetected?.Invoke(key);
                    }

                    LastGameDataAtUtc = receivedAtUtc;
                    var framesBefore = flow.Decoder.FramesDecoded;
                    var invalidFramesBefore = flow.Decoder.InvalidFrames;
                    var invalidBundlesBefore = flow.Decoder.InvalidBundles;
                    flow.Decoder.Feed(segment, receivedAtUtc);
                    Interlocked.Add(ref _framesDecoded, flow.Decoder.FramesDecoded - framesBefore);
                    Interlocked.Add(ref _invalidFrames, flow.Decoder.InvalidFrames - invalidFramesBefore);
                    Interlocked.Add(ref _invalidBundles, flow.Decoder.InvalidBundles - invalidBundlesBefore);
                }
                else
                {
                    var heartbeatsBefore = flow.HeartbeatMatches;
                    var framesBefore = flow.Decoder.FramesDecoded;
                    var invalidFramesBefore = flow.Decoder.InvalidFrames;
                    var invalidBundlesBefore = flow.Decoder.InvalidBundles;
                    var detected = flow.AppendCandidate(segment, receivedAtUtc);
                    Interlocked.Add(ref _heartbeatMatches, flow.HeartbeatMatches - heartbeatsBefore);
                    Interlocked.Add(ref _framesDecoded, flow.Decoder.FramesDecoded - framesBefore);
                    Interlocked.Add(ref _invalidFrames, flow.Decoder.InvalidFrames - invalidFramesBefore);
                    Interlocked.Add(ref _invalidBundles, flow.Decoder.InvalidBundles - invalidBundlesBefore);

                    if (detected)
                    {
                        ActiveFlow = key;
                        Interlocked.Increment(ref _gameFlowsDetected);
                        LastGameDataAtUtc = receivedAtUtc;
                        GameFlowDetected?.Invoke(key);
                    }
                }
            }

            if (flow.CloseRequested && !flow.IsGameFlow)
            {
                _flows.Remove(key);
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

    private void OnIdentityDetected(Aion2CharacterIdentity identity)
    {
        Interlocked.Increment(ref _identitiesDetected);
        IdentityDetected?.Invoke(identity);
    }

    private void OnSessionDataDetected(Aion2SessionDataUpdate update)
    {
        SessionDataDetected?.Invoke(update);
    }

    private void Prune(DateTimeOffset now)
    {
        var expired = _flows
            .Where(pair => now - pair.Value.LastSeenAtUtc > FlowLifetime)
            .Select(pair => pair.Key)
            .ToArray();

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
        private long _heartbeatMatches;
        private uint? _nextSequence;

        public FlowState(
            Action<Aion2CharacterIdentity> identitySink,
            Action<Aion2SessionDataUpdate> sessionDataSink)
        {
            Decoder.IdentityDetected += identitySink;
            Decoder.SessionDataDetected += sessionDataSink;
        }

        public Aion2FrameDecoder Decoder { get; } = new();
        public DateTimeOffset LastSeenAtUtc { get; set; }
        public bool IsGameFlow { get; private set; }
        public bool CloseRequested { get; set; }
        public long HeartbeatMatches => _heartbeatMatches;

        public List<byte[]> Reassemble(uint sequenceNumber, bool isSyn, ReadOnlySpan<byte> payload)
        {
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
            var expected = _nextSequence.Value;
            var delta = unchecked((int)(dataSequence - expected));

            if (delta < 0)
            {
                var overlap = -(long)delta;
                if (overlap >= payload.Length)
                {
                    return ready;
                }

                payload = payload[(int)overlap..];
                dataSequence = expected;
                delta = 0;
            }

            if (delta > 0)
            {
                if (delta <= MaximumOutOfOrderDistance &&
                    _outOfOrder.Count < MaximumPendingSegments &&
                    !_outOfOrder.ContainsKey(dataSequence))
                {
                    _outOfOrder[dataSequence] = payload.ToArray();
                }

                return ready;
            }

            AppendContiguous(dataSequence, payload, ready);
            while (_outOfOrder.Remove(_nextSequence!.Value, out var pending))
            {
                AppendContiguous(_nextSequence.Value, pending, ready);
            }

            return ready;
        }

        private void AppendContiguous(uint sequenceNumber, ReadOnlySpan<byte> payload, List<byte[]> ready)
        {
            _nextSequence = sequenceNumber + (uint)payload.Length;
            ready.Add(payload.ToArray());
        }

        public bool AppendCandidate(ReadOnlySpan<byte> data, DateTimeOffset receivedAtUtc)
        {
            _candidateBuffer.AddRange(data.ToArray());

            for (var index = Math.Max(0, _scannedLength - 2);
                 index + 2 < _candidateBuffer.Count;
                 index++)
            {
                if (IsHeartbeatAt(index))
                {
                    _heartbeatCount++;
                    _heartbeatMatches++;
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


public sealed record Aion2CaptureDiagnostics(
    long HeartbeatMatches,
    long GameFlowsDetected,
    long FramesDecoded,
    long InvalidFrames,
    long InvalidBundles,
    long IdentitiesDetected);
