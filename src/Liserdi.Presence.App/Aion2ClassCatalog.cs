namespace Liserdi.Presence.App;

internal sealed record Aion2Class(string Id, string DisplayName, string AssetUrl);

internal static class Aion2ClassCatalog
{
    private const string AssetBaseUrl =
        "https://assets.playnccdn.com/static-aion2/characters/img/class/class_icon_";

    private static readonly Aion2Class[] Options =
    [
        new(string.Empty, "Не вибрано", string.Empty),
        Create("gladiator", "Gladiator"),
        Create("templar", "Templar"),
        Create("assassin", "Assassin"),
        Create("ranger", "Ranger"),
        Create("chanter", "Chanter"),
        Create("cleric", "Cleric"),
        Create("sorcerer", "Sorcerer"),
        Create("elementalist", "Spiritmaster")
    ];

    public static IReadOnlyList<Aion2Class> All => Options;

    public static Aion2Class? Find(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        return Options.FirstOrDefault(item =>
            string.Equals(item.Id, id, StringComparison.Ordinal));
    }

    private static Aion2Class Create(string assetName, string displayName)
    {
        return new Aion2Class(
            assetName,
            displayName,
            $"{AssetBaseUrl}{assetName}.png");
    }
}
