using Xunit;
using Liserdi.Presence.Core.Models;
using Liserdi.Presence.Core.Services;

namespace Liserdi.Presence.Core.Tests;

public sealed class ProcessGameDetectorTests
{
    [Fact]
    public void ReturnsNotRunningForAnUnknownProcessName()
    {
        var detector = new ProcessGameDetector();
        var game = new GameDefinition("test", "Test Game", ["LISERDI_PROCESS_THAT_SHOULD_NOT_EXIST_4D2F"]);

        var result = detector.GetSnapshot(game, DateTimeOffset.Parse("2026-12-11T10:00:00Z"));

        Assert.False(result.IsRunning);
        Assert.Null(result.ProcessName);
        Assert.Null(result.ProcessId);
        Assert.Null(result.StartedAt);
    }
}
