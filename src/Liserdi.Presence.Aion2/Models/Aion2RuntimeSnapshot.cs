using Liserdi.Presence.Aion2.Capture;

namespace Liserdi.Presence.Aion2.Models;

public sealed record Aion2RuntimeSnapshot(
    NpcapCaptureStatus CaptureStatus,
    Aion2CharacterIdentity? Identity,
    Aion2ApiCharacterData? ApiData,
    string ApiMessage,
    int? CurrentMapId = null,
    int? PartySize = null,
    DateTimeOffset? SessionDataUpdatedAtUtc = null,
    int? ItemLevel = null,
    Aion2PlayerActivity? PlayerActivity = null,
    byte? CurrentMapContentCode = null,
    long? CombatPower = null,
    int? PartyCapacity = null)
{
    /// <summary>
    /// Changes the active character without discarding the current client map.
    /// AION 2 may not send another map-load record when switching characters in the same zone.
    /// </summary>
    public Aion2RuntimeSnapshot WithNewCharacter(Aion2CharacterIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        return this with
        {
            Identity = identity,
            ApiData = null,
            PartySize = null,
            PartyCapacity = null,
            SessionDataUpdatedAtUtc = null,
            ItemLevel = null,
            CombatPower = null,
            PlayerActivity = null,
            ApiMessage = "Персонажа визначено. Отримую додаткові дані для Discord…"
        };
    }

    public long? EffectiveCombatPower => CombatPower ?? ApiData?.CombatPower;

    public int? EffectiveItemLevel => ItemLevel ?? ApiData?.ItemLevel;

    public string? LocationNameUk =>
        CurrentMapId is int mapId ? Aion2MapCatalog.GetNameUk(mapId) : null;

    public Aion2PlayerActivity? ActivePlayerActivity =>
        PlayerActivity is { } activity && activity.ExpiresAtUtc > DateTimeOffset.UtcNow
            ? activity
            : null;

    public string? LocationLabelUk =>
        Aion2MapCatalog.GetLocationLabelUk(CurrentMapId, CurrentMapContentCode);

    public static Aion2RuntimeSnapshot Initial { get; } = new(
        new NpcapCaptureStatus(
            NpcapCaptureState.Stopped,
            "Захоплення не запущено.",
            0),
        null,
        null,
        "Очікую на визначення персонажа.");
}
