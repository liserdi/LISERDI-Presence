namespace Liserdi.Presence.Aion2.Models;

public sealed record Aion2SessionDataUpdate(
    int? MapId,
    int? PartySize,
    int? ItemLevel,
    DateTimeOffset ObservedAtUtc)
{
    public Aion2SessionDataUpdate(
        int? MapId,
        int? PartySize,
        DateTimeOffset ObservedAtUtc)
        : this(MapId, PartySize, null, ObservedAtUtc)
    {
    }
}
