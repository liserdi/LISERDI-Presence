namespace Liserdi.Presence.Aion2.Models;

public sealed record Aion2SessionDataUpdate(
    int? MapId,
    int? PartySize,
    int? ItemLevel,
    DateTimeOffset ObservedAtUtc,
    Aion2PlayerActivity? PlayerActivity = null,
    bool ClearPlayerActivity = false,
    byte? MapContentCode = null,
    long? CombatPower = null,
    int? PartyCapacity = null,
    bool ClearParty = false)
{
    public Aion2SessionDataUpdate(
        int? MapId,
        int? PartySize,
        DateTimeOffset ObservedAtUtc)
        : this(MapId, PartySize, null, ObservedAtUtc)
    {
    }
}
