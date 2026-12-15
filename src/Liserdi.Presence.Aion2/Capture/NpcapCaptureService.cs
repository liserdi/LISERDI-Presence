using System.IO;
using PacketDotNet;
using SharpPcap;
using SharpPcap.LibPcap;

namespace Liserdi.Presence.Aion2.Capture;

public enum NpcapCaptureState
{
    Stopped,
    Starting,
    Listening,
    Capturing,
    Error
}

public sealed record NpcapCaptureStatus(
    NpcapCaptureState State,
    string Message,
    int OpenInterfaces,
    Aion2FlowKey? ActiveFlow = null);

/// <summary>
/// Passive Npcap reader. It never sends or injects packets and never writes raw
/// captures to disk. Before a game flow is identified it examines TCP payloads
/// transiently in bounded memory; once identified it narrows the BPF filter to
/// the endpoint carrying the AION 2 stream.
/// </summary>
public sealed class NpcapCaptureService : IDisposable
{
    private const int KernelBufferBytes = 4 * 1024 * 1024;
    private static readonly TimeSpan FlowQuietPeriod = TimeSpan.FromSeconds(5);

    private readonly object _gate = new();
    private readonly List<LibPcapLiveDevice> _devices = [];
    private readonly TcpFlowTracker _tracker = new();
    private Timer? _healthTimer;
    private bool _started;
    private bool _disposed;
    private long _packetsSeen;
    private long _tcpPacketsSeen;
    private long _tcpPayloadBytes;
    private long _packetParseErrors;

    public NpcapCaptureService()
    {
        _tracker.GameFlowDetected += OnGameFlowDetected;
        _tracker.GameFlowRedirectDetected += OnGameFlowRedirectDetected;
        _tracker.GameFlowEnded += OnGameFlowEnded;
        _tracker.IdentityDetected += identity => IdentityDetected?.Invoke(identity);
        _tracker.SessionDataDetected += update => SessionDataDetected?.Invoke(update);
        _tracker.ProtocolRecordObserved += (opcode, length, observedAtUtc) =>
            ProtocolRecordObserved?.Invoke(opcode, length, observedAtUtc);
    }

    public event Action<NpcapCaptureStatus>? StatusChanged;
    public event Action<Models.Aion2CharacterIdentity>? IdentityDetected;
    public event Action<Models.Aion2SessionDataUpdate>? SessionDataDetected;
    public event Action<ushort, int, DateTimeOffset>? ProtocolRecordObserved;

    public NpcapCaptureStatus Status { get; private set; } =
        new(NpcapCaptureState.Stopped, "Захоплення не запущено.", 0);

    public static bool IsNpcapInstalled()
    {
        var systemDirectory = Environment.SystemDirectory;
        // The Npcap-specific directory distinguishes Npcap from a legacy WinPcap-only install.
        return File.Exists(Path.Combine(systemDirectory, "Npcap", "wpcap.dll"));
    }

    public void Restart()
    {
        Stop();
        Start();
    }

    public void Start()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_started)
            {
                return;
            }

            _started = true;
            SetStatus(new NpcapCaptureStatus(
                NpcapCaptureState.Starting,
                "Перевіряю Npcap та мережеві інтерфейси…",
                0));
        }

        if (!IsNpcapInstalled())
        {
            SetStatus(new NpcapCaptureStatus(
                NpcapCaptureState.Error,
                "Npcap не знайдено. Встанови Npcap окремо та перезапусти програму.",
                0));
            return;
        }

        List<LibPcapLiveDevice> available;
        try
        {
            available = CaptureDeviceList.Instance
                .OfType<LibPcapLiveDevice>()
                .ToList();
        }
        catch (Exception exception) when (
            exception is DllNotFoundException or TypeInitializationException or PcapException)
        {
            SetStatus(new NpcapCaptureStatus(
                NpcapCaptureState.Error,
                $"Не вдалося завантажити бібліотеки Npcap. Перевір WinPcap API-compatible Mode в інсталяторі Npcap: {exception.Message}",
                0));
            return;
        }

        if (available.Count == 0)
        {
            SetStatus(new NpcapCaptureStatus(
                NpcapCaptureState.Error,
                "Npcap встановлено, але мережеві інтерфейси для захоплення не знайдено.",
                0));
            return;
        }

        var errors = new List<string>();
        foreach (var device in available)
        {
            try
            {
                device.OnPacketArrival += OnPacketArrival;
                device.Open(new DeviceConfiguration
                {
                    Mode = DeviceModes.None,
                    ReadTimeout = 100,
                    BufferSize = KernelBufferBytes
                });
                device.Filter = "tcp";
                device.StartCapture();

                lock (_gate)
                {
                    _devices.Add(device);
                }
            }
            catch (Exception exception) when (
                exception is PcapException or InvalidOperationException or UnauthorizedAccessException)
            {
                errors.Add($"{device.Description ?? device.Name}: {exception.Message}");
                device.OnPacketArrival -= OnPacketArrival;
                try
                {
                    device.Close();
                }
                catch (PcapException)
                {
                    // The interface may never have opened.
                }
            }
        }

        int opened;
        lock (_gate)
        {
            opened = _devices.Count;
            if (opened > 0)
            {
                _healthTimer = new Timer(
                    _ => CheckFlowHealth(),
                    null,
                    TimeSpan.FromSeconds(2),
                    TimeSpan.FromSeconds(2));
            }
        }

        if (opened == 0)
        {
            var detail = errors.Count == 0
                ? "Перевір, чи працює служба Npcap."
                : string.Join(" | ", errors.Take(2));
            const string guidance =
                "Перевір, чи ввімкнений Install Npcap in WinPcap API-compatible Mode. " +
                "Якщо доступ до Npcap обмежено адміністраторами, підтвердь запит UAC. ";
            SetStatus(new NpcapCaptureStatus(
                NpcapCaptureState.Error,
                $"Не вдалося відкрити жоден інтерфейс Npcap. {guidance}{detail}",
                0));
            return;
        }

        SetStatus(new NpcapCaptureStatus(
            NpcapCaptureState.Listening,
            "Npcap активний. Очікую мережевий потік AION 2…",
            opened));
    }

    private void OnPacketArrival(object sender, PacketCapture capture)
    {
        try
        {
            Interlocked.Increment(ref _packetsSeen);
            var raw = capture.GetPacket();
            var packet = Packet.ParsePacket(raw.LinkLayerType, raw.Data);
            var ip = packet.Extract<IPPacket>();
            var tcp = packet.Extract<TcpPacket>();
            if (ip is null || tcp is null)
            {
                return;
            }

            Interlocked.Increment(ref _tcpPacketsSeen);
            var payload = tcp.PayloadData ?? [];
            Interlocked.Add(ref _tcpPayloadBytes, payload.Length);

            var key = new Aion2FlowKey(
                ip.SourceAddress,
                tcp.SourcePort,
                ip.DestinationAddress,
                tcp.DestinationPort);

            _tracker.AcceptSegment(
                key,
                tcp.SequenceNumber,
                tcp.Synchronize,
                tcp.Finished || tcp.Reset,
                payload,
                DateTimeOffset.UtcNow);
        }
        catch (Exception)
        {
            // Keep capture callbacks alive and expose the count in diagnostics.
            Interlocked.Increment(ref _packetParseErrors);
        }
    }

    private void OnGameFlowDetected(Aion2FlowKey flow)
    {
        var filter = $"tcp and host {flow.SourceAddress} and port {flow.SourcePort}";
        var filtered = 0;

        lock (_gate)
        {
            foreach (var device in _devices)
            {
                try
                {
                    device.Filter = filter;
                    filtered++;
                }
                catch (PcapException)
                {
                    // If one interface rejects the filter, keep its existing filter and continue.
                }
            }
        }

        SetStatus(new NpcapCaptureStatus(
            NpcapCaptureState.Capturing,
            filtered > 0
                ? "Знайдено потік AION 2. Аналізую дані персонажа…"
                : "Потік AION 2 знайдено, але не вдалося звузити фільтр інтерфейсів.",
            _devices.Count,
            flow));
    }

    private void OnGameFlowRedirectDetected(Aion2FlowKey flow)
    {
        RestoreBroadCaptureFilter("AION 2 переходить на інший сервер. Шукаю новий потік…");
    }

    private void OnGameFlowEnded(Aion2FlowKey flow)
    {
        // Fallback for a closed/reset connection when the redirect record was not captured.
        RestoreBroadCaptureFilter("З’єднання AION 2 закрито. Шукаю наступний потік…");
    }

    private void RestoreBroadCaptureFilter(string message)
    {
        int opened;
        lock (_gate)
        {
            foreach (var device in _devices)
            {
                try
                {
                    device.Filter = "tcp";
                }
                catch (PcapException)
                {
                    // Keep the current filter and retry on the next capture-state change.
                }
            }

            opened = _devices.Count;
        }

        SetStatus(new NpcapCaptureStatus(
            NpcapCaptureState.Listening,
            message,
            opened));
    }

    private void CheckFlowHealth()
    {
        var lastData = _tracker.LastGameDataAtUtc;
        var activeFlow = _tracker.ActiveFlow;
        if (activeFlow is not null && lastData is not null &&
            DateTimeOffset.UtcNow - lastData.Value > FlowQuietPeriod)
        {
            lock (_gate)
            {
                foreach (var device in _devices)
                {
                    try
                    {
                        device.Filter = "tcp";
                    }
                    catch (PcapException)
                    {
                        // Keep the prior filter and retry the next time the interface changes.
                    }
                }
            }

            _tracker.ResetActiveFlow();
            activeFlow = null;
        }

        PublishDiagnostics(activeFlow);
    }

    private void PublishDiagnostics(Aion2FlowKey? activeFlow)
    {
        int opened;
        lock (_gate)
        {
            opened = _devices.Count;
        }

        var packets = Interlocked.Read(ref _packetsSeen);
        var tcpPackets = Interlocked.Read(ref _tcpPacketsSeen);
        var payloadBytes = Interlocked.Read(ref _tcpPayloadBytes);
        var parseErrors = Interlocked.Read(ref _packetParseErrors);
        var diagnostics = _tracker.GetDiagnostics();
        var lastMap = diagnostics.LastMapId is int mapId
            ? $"остання карта ID: {mapId}" +
              (diagnostics.LastMapContentCode is byte contentCode ? $"/{contentCode}" : string.Empty)
            : "остання карта: немає";
        var stages =
            $"heartbeat: {diagnostics.HeartbeatMatches}; потоків гри: {diagnostics.GameFlowsDetected}; " +
            $"кадрів: {diagnostics.FramesDecoded}; помилкових кадрів: {diagnostics.InvalidFrames}; " +
            $"помилкових bundle: {diagnostics.InvalidBundles}; героїв: {diagnostics.IdentitiesDetected}; " +
            $"карт: {diagnostics.MapUpdatesDetected} ({lastMap}); дій: {diagnostics.ActivityUpdatesDetected}; " +
            $"оновлень групи: {diagnostics.PartyUpdatesDetected}; " +
            $"CP: {diagnostics.CombatPowerUpdatesDetected}" +
            (diagnostics.LastCombatPower is long lastCp ? $" (останнє {lastCp:N0})" : string.Empty) +
            $"; GS: {diagnostics.ItemLevelUpdatesDetected}" +
            (diagnostics.LastItemLevel is int lastGs ? $" (останнє {lastGs:N0})" : string.Empty);
        var waiting = diagnostics.IdentitiesDetected == 0 ? " Очікую дані сесії…" : string.Empty;
        var state = activeFlow is null ? NpcapCaptureState.Listening : NpcapCaptureState.Capturing;
        var message = activeFlow is null
            ? $"Npcap слухає мережу. Інтерфейсів: {opened}; пакетів callback: {packets}; TCP: {tcpPackets}; даних TCP: {payloadBytes:N0} байт; {stages}; помилок розбору: {parseErrors}."
            : $"Знайдено TCP-потік AION 2. Інтерфейсів: {opened}; пакетів callback: {packets}; TCP: {tcpPackets}; даних TCP: {payloadBytes:N0} байт; {stages}; помилок розбору: {parseErrors}.{waiting}";

        SetStatus(new NpcapCaptureStatus(state, message, opened, activeFlow));
    }


    private void SetStatus(NpcapCaptureStatus status)
    {
        Status = status;
        StatusChanged?.Invoke(status);
    }

    public void Stop()
    {
        List<LibPcapLiveDevice> devices;
        lock (_gate)
        {
            _healthTimer?.Dispose();
            _healthTimer = null;
            devices = _devices.ToList();
            _devices.Clear();
            _started = false;
        }

        foreach (var device in devices)
        {
            try
            {
                device.StopCapture();
            }
            catch (PcapException)
            {
                // Capture may already have stopped.
            }

            device.OnPacketArrival -= OnPacketArrival;
            try
            {
                device.Close();
            }
            catch (PcapException)
            {
                // Dispose continues even if a device has already closed.
            }
        }

        _tracker.Reset();
        SetStatus(new NpcapCaptureStatus(
            NpcapCaptureState.Stopped,
            "Захоплення Npcap зупинено.",
            0));
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        Stop();
    }
}
