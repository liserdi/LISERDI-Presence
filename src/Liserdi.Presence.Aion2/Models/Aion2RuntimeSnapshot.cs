using Liserdi.Presence.Aion2.Capture;

namespace Liserdi.Presence.Aion2.Models;

public sealed record Aion2RuntimeSnapshot(
    NpcapCaptureStatus CaptureStatus,
    Aion2CharacterIdentity? Identity,
    Aion2ApiCharacterData? ApiData,
    string ApiMessage,
    IReadOnlyList<Aion2DaevanionBoard> DaevanionBoards)
{
    public static Aion2RuntimeSnapshot Initial { get; } = new(
        new NpcapCaptureStatus(
            NpcapCaptureState.Stopped,
            "Захоплення не запущено.",
            0),
        null,
        null,
        "Очікую на визначення персонажа.",
        []);
}
