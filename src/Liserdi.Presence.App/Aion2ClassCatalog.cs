namespace Liserdi.Presence.App;

internal sealed record Aion2Class(
    string Id,
    string DisplayName,
    string DiscordAssetKey,
    string AssetUrl);

internal static class Aion2ClassCatalog
{
    private const string AssetBaseUrl =
        "https://assets.playnccdn.com/static-aion2/characters/img/class/class_icon_";

    private static readonly IReadOnlyDictionary<string, Aion2Class> Classes =
        new Dictionary<string, Aion2Class>(StringComparer.Ordinal)
        {
            ["gladiator"] = Create("gladiator", "Гладіатор"),
            ["templar"] = Create("templar", "Темплар"),
            ["ranger"] = Create("ranger", "Стрілець"),
            ["assassin"] = Create("assassin", "Асасин"),
            ["elementalist"] = Create(
                "elementalist",
                "Елементаліст",
                discordAssetKey: "class_spiritmaster"),
            ["sorcerer"] = Create("sorcerer", "Чарівник"),
            ["cleric"] = Create("cleric", "Клірик"),
            ["chanter"] = Create("chanter", "Чародій"),
            // NCSOFT uses "fighter" in the CDN filename; the in-game class and Discord key are Brawler.
            ["brawler"] = Create(
                "brawler",
                "Боєць",
                cdnAssetName: "fighter")
        };

    public static Aion2Class? Find(string? id)
    {
        return id is not null && Classes.TryGetValue(id, out var value)
            ? value
            : null;
    }

    private static Aion2Class Create(
        string classId,
        string displayName,
        string? cdnAssetName = null,
        string? discordAssetKey = null)
    {
        return new Aion2Class(
            classId,
            displayName,
            discordAssetKey ?? $"class_{classId}",
            $"{AssetBaseUrl}{cdnAssetName ?? classId}.png");
    }
}
