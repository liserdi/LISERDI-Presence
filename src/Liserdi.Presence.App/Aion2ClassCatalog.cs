namespace Liserdi.Presence.App;

internal sealed record Aion2Class(string Id, string DisplayName, string AssetUrl);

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
            ["elementalist"] = Create("elementalist", "Елементаліст"),
            ["sorcerer"] = Create("sorcerer", "Чарівник"),
            ["cleric"] = Create("cleric", "Клірик"),
            ["chanter"] = Create("chanter", "Чародій"),
            // The wire class is supported, but an official CDN emblem URL has not yet been verified.
            ["brawler"] = new Aion2Class("brawler", "Боєць", string.Empty)
        };

    public static Aion2Class? Find(string? id)
    {
        return id is not null && Classes.TryGetValue(id, out var value)
            ? value
            : null;
    }

    private static Aion2Class Create(string assetName, string displayName)
    {
        return new Aion2Class(
            assetName,
            displayName,
            $"{AssetBaseUrl}{assetName}.png");
    }
}
