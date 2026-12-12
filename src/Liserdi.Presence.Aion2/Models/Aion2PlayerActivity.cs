namespace Liserdi.Presence.Aion2.Models;

public enum Aion2PlayerActivityKind
{
    Gathering,
    Crafting
}

public sealed record Aion2PlayerActivity(
    Aion2PlayerActivityKind Kind,
    DateTimeOffset ExpiresAtUtc)
{
    public string DisplayNameUk => Kind switch
    {
        Aion2PlayerActivityKind.Gathering => "Збирає ресурси",
        Aion2PlayerActivityKind.Crafting => "Крафтить",
        _ => "У грі"
    };
}
