namespace Liserdi.Presence.Core.Models;

public sealed record GameSessionSnapshot(
    bool IsRunning,
    string? ProcessName,
    int? ProcessId,
    DateTimeOffset? StartedAt,
    string? WindowTitle = null)
{
    public static GameSessionSnapshot NotRunning { get; } = new(false, null, null, null);
}
