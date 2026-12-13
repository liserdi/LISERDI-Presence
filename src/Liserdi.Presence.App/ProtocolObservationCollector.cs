using System.Globalization;
using System.IO;
using System.Text;

namespace Liserdi.Presence.App;

internal sealed record ProtocolObservationExportResult(
    string FilePath,
    long TotalRecords,
    int UniquePatterns,
    long DroppedPatterns);

internal sealed class ProtocolObservationCollector
{
    private const int MaximumUniquePatterns = 4096;
    private readonly object _gate = new();
    private readonly string _diagnosticsDirectory;
    private readonly Dictionary<(ushort Opcode, int Length), Observation> _observations = [];
    private volatile bool _recording;
    private long _totalRecords;
    private long _droppedPatterns;

    public ProtocolObservationCollector(string? diagnosticsDirectory = null)
    {
        _diagnosticsDirectory = diagnosticsDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LISERDI",
            "Presence",
            "Diagnostics");
    }

    public bool IsRecording => _recording;

    public void Start()
    {
        lock (_gate)
        {
            _observations.Clear();
            _totalRecords = 0;
            _droppedPatterns = 0;
            _recording = true;
        }
    }

    public void Record(ushort opcode, int frameLength, DateTimeOffset observedAtUtc)
    {
        if (!_recording || frameLength <= 0)
        {
            return;
        }

        lock (_gate)
        {
            if (!_recording)
            {
                return;
            }

            _totalRecords++;
            var key = (opcode, frameLength);
            if (_observations.TryGetValue(key, out var existing))
            {
                _observations[key] = existing with
                {
                    Count = existing.Count + 1,
                    LastSeenAtUtc = observedAtUtc
                };
                return;
            }

            if (_observations.Count >= MaximumUniquePatterns)
            {
                _droppedPatterns++;
                return;
            }

            _observations.Add(key, new Observation(1, observedAtUtc, observedAtUtc));
        }
    }

    public ProtocolObservationExportResult? StopAndSave()
    {
        KeyValuePair<(ushort Opcode, int Length), Observation>[] observations;
        long totalRecords;
        long droppedPatterns;

        lock (_gate)
        {
            if (!_recording)
            {
                return null;
            }

            _recording = false;
            observations = _observations.ToArray();
            totalRecords = _totalRecords;
            droppedPatterns = _droppedPatterns;
        }

        if (observations.Length == 0)
        {
            return null;
        }

        Directory.CreateDirectory(_diagnosticsDirectory);
        var fileName = $"protocol-observations-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmssfff}-{Guid.NewGuid():N}.csv";
        var filePath = Path.Combine(_diagnosticsDirectory, fileName);
        var lines = new List<string>(observations.Length + 1)
        {
            "opcode_hex,frame_length_bytes,count,first_seen_utc,last_seen_utc"
        };

        foreach (var entry in observations.OrderBy(item => item.Key.Opcode).ThenBy(item => item.Key.Length))
        {
            var row = entry.Value;
            lines.Add(string.Join(",",
                $"0x{entry.Key.Opcode:X4}",
                entry.Key.Length.ToString(CultureInfo.InvariantCulture),
                row.Count.ToString(CultureInfo.InvariantCulture),
                row.FirstSeenAtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
                row.LastSeenAtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)));
        }

        File.WriteAllLines(filePath, lines, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        return new ProtocolObservationExportResult(
            filePath,
            totalRecords,
            observations.Length,
            droppedPatterns);
    }

    private sealed record Observation(
        long Count,
        DateTimeOffset FirstSeenAtUtc,
        DateTimeOffset LastSeenAtUtc);
}
