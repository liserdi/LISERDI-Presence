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
    byte? CurrentMapContentCode = null)
{
    public int? EffectiveItemLevel => ApiData?.ItemLevel ?? ItemLevel;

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
