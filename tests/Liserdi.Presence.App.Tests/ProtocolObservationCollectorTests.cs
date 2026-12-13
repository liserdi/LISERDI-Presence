using System.IO;
using Liserdi.Presence.App;
using Xunit;

namespace Liserdi.Presence.App.Tests;

public sealed class ProtocolObservationCollectorTests
{
    [Fact]
    public void RecordsOnlyOpcodeAndFrameLengthWhenCollectionIsEnabled()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"liserdi-presence-{Guid.NewGuid():N}");
        var collector = new ProtocolObservationCollector(directory);

        collector.Record(0x2136, 44, DateTimeOffset.Parse("2026-12-13T08:00:00Z"));
        Assert.False(collector.IsRecording);

        collector.Start();
        var timestamp = DateTimeOffset.Parse("2026-12-13T08:00:01Z");
        collector.Record(0x2136, 44, timestamp);
        collector.Record(0x2136, 44, timestamp.AddSeconds(1));
        collector.Record(0x0092, 68, timestamp.AddSeconds(2));

        var result = collector.StopAndSave();

        Assert.NotNull(result);
        Assert.Equal(3, result.TotalRecords);
        Assert.Equal(2, result.UniquePatterns);
        var csv = File.ReadAllText(result.FilePath);
        Assert.Contains("0x2136,44,2,", csv);
        Assert.Contains("0x0092,68,1,", csv);
        Assert.DoesNotContain("payload", csv, StringComparison.OrdinalIgnoreCase);
        Directory.Delete(directory, recursive: true);
    }
}
