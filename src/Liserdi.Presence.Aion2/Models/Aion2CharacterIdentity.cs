namespace Liserdi.Presence.Aion2.Models;

public enum Aion2Class
{
    Unknown = 0,
    Gladiator,
    Templar,
    Ranger,
    Assassin,
    Elementalist,
    Sorcerer,
    Cleric,
    Chanter,
    Brawler
}

public sealed record Aion2CharacterIdentity(
    string CharacterName,
    string ServerId,
    string Region,
    Aion2Class Class,
    DateTimeOffset DetectedAtUtc)
{
    public string ClassId => Class switch
    {
        Aion2Class.Gladiator => "gladiator",
        Aion2Class.Templar => "templar",
        Aion2Class.Ranger => "ranger",
        Aion2Class.Assassin => "assassin",
        Aion2Class.Elementalist => "elementalist",
        Aion2Class.Sorcerer => "sorcerer",
        Aion2Class.Cleric => "cleric",
        Aion2Class.Chanter => "chanter",
        Aion2Class.Brawler => "brawler",
        _ => string.Empty
    };

    public string ClassNameUk => Class switch
    {
        Aion2Class.Gladiator => "Гладіатор",
        Aion2Class.Templar => "Темплар",
        Aion2Class.Ranger => "Стрілець",
        Aion2Class.Assassin => "Асасин",
        Aion2Class.Elementalist => "Елементаліст",
        Aion2Class.Sorcerer => "Чарівник",
        Aion2Class.Cleric => "Клірик",
        Aion2Class.Chanter => "Чародій",
        Aion2Class.Brawler => "Боєць",
        _ => string.Empty
    };

    public static string? RegionFromServerId(string? serverId)
    {
        if (serverId is not { Length: 4 } || !serverId.All(char.IsAsciiDigit))
        {
            return null;
        }

        return serverId[1] switch
        {
            '1' => "nae",
            '2' => "naw",
            '3' => "eu",
            '4' => "la",
            '5' => "as",
            _ => null
        };
    }
}
