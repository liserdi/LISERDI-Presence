namespace Liserdi.Presence.Core.Models;

public sealed record GameDefinition(string Id, string DisplayName, IReadOnlyList<string> ProcessNames)
{
    public static GameDefinition Aion2 { get; } = new(
        Id: "aion2",
        DisplayName: "AION 2",
        ProcessNames: ["AION2"]);
}
