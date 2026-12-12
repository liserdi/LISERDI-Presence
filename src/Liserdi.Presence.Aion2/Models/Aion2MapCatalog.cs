namespace Liserdi.Presence.Aion2.Models;

/// <summary>
/// Small, hand-maintained catalogue of verified Global AION 2 map IDs.
/// Unknown IDs deliberately return no display label instead of leaking raw numbers.
/// </summary>
public static class Aion2MapCatalog
{
    private static readonly IReadOnlyDictionary<int, string> Names =
        new Dictionary<int, string>
        {
            [1010] = "Verteron",
            [1110] = "Altgard",
            [600001] = "Krao Cave",
            [600002] = "Krao Cave",
            [600004] = "Krao Cave",
            [600011] = "Urugugu Canyon",
            [600012] = "Urugugu Canyon",
            [600013] = "Urugugu Canyon",
            [600021] = "Fire Temple",
            [600022] = "Fire Temple",
            [600023] = "Fire Temple",
            [600031] = "Draupnir",
            [600032] = "Draupnir",
            [600033] = "Draupnir",
            [600041] = "Dying Dramata's Nest",
            [600042] = "Dying Dramata's Nest",
            [610044] = "Dying Dramata's Nest",
            [600051] = "Deus Research Base",
            [600052] = "Deus Research Base",
            [600053] = "Deus Research Base",
            [600055] = "Deus Research Base",
            [600058] = "Deus Research Base",
            [610052] = "Deus Research Base",
            [600063] = "Shattered Arkanis",
            [600065] = "Shattered Arkanis",
            [600068] = "Shattered Arkanis",
            [610062] = "Shattered Arkanis",
            [600071] = "Vakron Sky Island",
            [600072] = "Vakron Sky Island",
            [600073] = "Vakron Sky Island",
            [600082] = "Abyssal Forge: Ludra",
            [600091] = "Ferocious Horn Den",
            [600092] = "Ferocious Horn Den",
            [600093] = "Ferocious Horn Den",
            [600121] = "Cradle of Nihility",
            [600122] = "Cradle of Nihility",
            [600123] = "Cradle of Nihility",
            [600131] = "Hall of Illusion",
            [600132] = "Hall of Illusion",
            [600133] = "Hall of Illusion",
            [600141] = "Azure Breath Island",
            [600142] = "Azure Breath Island",
            [600143] = "Azure Breath Island",
            [600151] = "Citadel of the Fallen Daeva",
            [600152] = "Citadel of the Fallen Daeva",
            [600153] = "Citadel of the Fallen Daeva",
            [910041] = "Depository of Fates"
        };

    public static string? GetName(int mapId) =>
        Names.TryGetValue(mapId, out var name) ? name : null;

    public static string? GetLocationLabelUk(int? mapId, byte? contentCode)
    {
        if (mapId is not int id || GetName(id) is not { } name)
        {
            return null;
        }

        return IsDungeonOrInstance(id, contentCode)
            ? $"Підземелля · {name}"
            : name;
    }

    public static bool IsKnownContentCode(byte contentCode) =>
        contentCode is 0 or 12 or 30 or 37 or 38 or 40 or 65 or 72 or 79 or 80;

    public static bool IsDungeonOrInstance(int? mapId, byte? contentCode)
    {
        if (contentCode is byte code)
        {
            return code switch
            {
                0 => false,
                12 or 72 or 79 or 80 => true,
                30 => mapId != 1110,
                // Content codes 37, 38, 40 and 65 describe strongholds, not dungeons.
                37 or 38 or 40 or 65 => false,
                _ => IsInstanceMapId(mapId)
            };
        }

        return IsInstanceMapId(mapId);
    }

    private static bool IsInstanceMapId(int? mapId)
    {
        if (mapId is not int id)
        {
            return false;
        }

        return id is >= 200_000 and < 220_000
            or >= 310_000 and < 310_100
            or 400_001
            or >= 600_000 and < 700_000
            or >= 800_000 and < 1_000_000;
    }
}
