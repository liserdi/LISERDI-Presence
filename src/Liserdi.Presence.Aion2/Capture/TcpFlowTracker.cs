using Liserdi.Presence.Aion2.Models;
using Liserdi.Presence.Aion2.Protocol;

namespace Liserdi.Presence.Aion2.Capture;

/// <summary>
/// Finds the AION 2 server stream from TCP payloads without persisting packet captures.
/// Candidate flows are kept only in bounded memory until repeated game heartbeat frames
/// identify the stream. After that, payloads are fed directly to the frame decoder.
/// </summary>
public sealed class TcpFlowTracker
{
    private const int MaximumFlows = 128;
    private const int MaximumPendingSegments = 32;
    private const int MaximumOutOfOrderDistance = 64 * 1024;
    private const int MaximumCandidateBytes = 256 * 1024;
    private static readonly TimeSpan FlowLifetime = TimeSpan.FromMinutes(2);

    private readonly Dictionary<Aion2FlowKey, FlowState> _flows = new();
    private readonly object _gate = new();

    public event Action<Aion2FlowKey>? GameFlowDetected;
    public event Action<Aion2CharacterIdentity>? IdentityDetected;

    public Aion2FlowKey? ActiveFlow { get; private set; }
    public DateTimeOffset? LastGameDataAtUtc { get; private set; }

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

                flow = new FlowState(key, OnIdentityDetected);
                _flows.Add(key, flow);
            }

            flow.LastSeenAtUtc = receivedAtUtc;
            if (isFinOrReset)
            {
                flow.CloseRequested = true;
            }

            var newlyOrdered = flow.Reassemble(sequenceNumber, isSyn, payload);
            if (newlyOrdered.Count > 0)
            {
                foreach (var segment in newlyOrdered)
                {
                    if (flow.IsGameFlow)
                    {
                        LastGameDataAtUtc = receivedAtUtc;
                        flow.Decoder.Feed(segment, receivedAtUtc);
                        continue;
                    }

                    if (flow.AppendCandidate(segment, receivedAtUtc))
                    {
                        ActiveFlow = key;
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
        IdentityDetected?.Invoke(identity);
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
        if (oldest.Equals(default(KeyValuePair<Aion2FlowKey, FlowState>)))
        {
            return;
        }

        _flows.Remove(oldest.Key);
    }

    private sealed class FlowState
    {
        private const int HeartbeatThreshold = 3;

        private readonly Action<Aion2CharacterIdentity> _identitySink;
        private readonly List<byte> _candidateBuffer = [];
        private readonly Dictionary<uint, byte[]> _outOfOrder = [];
        private int _scannedLength;
        private int _heartbeatCount;
        private byte _tail1;
        private byte _tail2;
        private bool _hasTail1;
        private bool _hasTail2;
        private uint? _nextSequence;

        public FlowState(Aion2FlowKey key, Action<Aion2CharacterIdentity> identitySink)
        {
            Key = key;
            _identitySink = identitySink;
            Decoder.IdentityDetected += _identitySink;
        }

        public Aion2FlowKey Key { get; }
        public Aion2FrameDecoder Decoder { get; } = new();
        public DateTimeOffset LastSeenAtUtc { get; set; }
        public bool IsGameFlow { get; private set; }
        public bool CloseRequested { get; set; }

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
            var copy = payload.ToArray();
            ready.Add(copy);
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
                _hasTail1 = false;
                _hasTail2 = false;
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
