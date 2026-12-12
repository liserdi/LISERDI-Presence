namespace Liserdi.Presence.Aion2.Models;

/// <summary>
/// Hand-maintained Global AION 2 map catalogue.
/// English client names are retained for reference; Ukrainian labels are authored for LISERDI Presence.
/// Unknown IDs deliberately return no display label instead of leaking raw numbers.
/// </summary>
public static class Aion2MapCatalog
{
    private static readonly IReadOnlyDictionary<int, (string English, string Ukrainian)> Names =
        new Dictionary<int, (string English, string Ukrainian)>
        {
            [1010] = ("Verteron", "Вертерон"),
            [1110] = ("Altgard", "Альтґард"),

            [600001] = ("Krao Cave", "Печера Крао"),
            [600002] = ("Krao Cave", "Печера Крао"),
            [600004] = ("Krao Cave", "Печера Крао"),

            [600011] = ("Urugugu Canyon", "Каньйон Уругугу"),
            [600012] = ("Urugugu Canyon", "Каньйон Уругугу"),
            [600013] = ("Urugugu Canyon", "Каньйон Уругугу"),

            [600021] = ("Fire Temple", "Храм Вогню"),
            [600022] = ("Fire Temple", "Храм Вогню"),
            [600023] = ("Fire Temple", "Храм Вогню"),

            [600031] = ("Draupnir", "Драупнір"),
            [600032] = ("Draupnir", "Драупнір"),
            [600033] = ("Draupnir", "Драупнір"),

            [600041] = ("Dying Dramata's Nest", "Гніздо Вмираючої Драмати"),
            [600042] = ("Dying Dramata's Nest", "Гніздо Вмираючої Драмати"),
            [610044] = ("Dying Dramata's Nest", "Гніздо Вмираючої Драмати"),

            [600051] = ("Deus Research Base", "Дослідницька база Деус"),
            [600052] = ("Deus Research Base", "Дослідницька база Деус"),
            [600053] = ("Deus Research Base", "Дослідницька база Деус"),
            [600055] = ("Deus Research Base", "Дослідницька база Деус"),
            [600058] = ("Deus Research Base", "Дослідницька база Деус"),
            [610052] = ("Deus Research Base", "Дослідницька база Деус"),

            [600063] = ("Shattered Arkanis", "Зруйнований Арканіс"),
            [600065] = ("Shattered Arkanis", "Зруйнований Арканіс"),
            [600068] = ("Shattered Arkanis", "Зруйнований Арканіс"),
            [610062] = ("Shattered Arkanis", "Зруйнований Арканіс"),

            [600071] = ("Vakron Sky Island", "Небесний острів Вакрона"),
            [600072] = ("Vakron Sky Island", "Небесний острів Вакрона"),
            [600073] = ("Vakron Sky Island", "Небесний острів Вакрона"),

            [600082] = ("Abyssal Forge: Ludra", "Плавильня Безодні: Лудра"),

            [600091] = ("Ferocious Horn Den", "Лігво Лютого Рогу"),
            [600092] = ("Ferocious Horn Den", "Лігво Лютого Рогу"),
            [600093] = ("Ferocious Horn Den", "Лігво Лютого Рогу"),

            [600121] = ("Cradle of Nihility", "Колиска Небуття"),
            [600122] = ("Cradle of Nihility", "Колиска Небуття"),
            [600123] = ("Cradle of Nihility", "Колиска Небуття"),

            [600131] = ("Hall of Illusion", "Зала Ілюзій"),
            [600132] = ("Hall of Illusion", "Зала Ілюзій"),
            [600133] = ("Hall of Illusion", "Зала Ілюзій"),

            [600141] = ("Azure Breath Island", "Острів Лазурового Подиху"),
            [600142] = ("Azure Breath Island", "Острів Лазурового Подиху"),
            [600143] = ("Azure Breath Island", "Острів Лазурового Подиху"),

            [600151] = ("Citadel of the Fallen Daeva", "Цитадель Полеглого Даева"),
            [600152] = ("Citadel of the Fallen Daeva", "Цитадель Полеглого Даева"),
            [600153] = ("Citadel of the Fallen Daeva", "Цитадель Полеглого Даева"),

            [620011] = ("Corroded Decontamination Facility", "Іржавий комплекс знезараження"),

            [910041] = ("Depository of Fates", "Сховище Доль")
        };

    public static string? GetName(int mapId) =>
        Names.TryGetValue(mapId, out var name) ? name.English : null;

    public static string? GetNameUk(int mapId) =>
        Names.TryGetValue(mapId, out var name) ? name.Ukrainian : null;

    public static string? GetLocationLabelUk(int? mapId, byte? contentCode)
    {
        if (mapId is not int id || GetNameUk(id) is not { } name)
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
