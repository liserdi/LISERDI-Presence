using System.Text.Json;

namespace Liserdi.Presence.Aion2.Models;

/// <summary>
/// Complete read-only NCSOFT profile and equipment responses.
/// JsonElements are cloned before the HTTP response is disposed so future UI sections
/// can expose fields without losing values that this version does not yet understand.
/// </summary>
public sealed record Aion2ApiCharacterData(
    string CharacterId,
    string ServerId,
    string Region,
    DateTimeOffset RetrievedAtUtc,
    JsonElement CharacterInfo,
    JsonElement Equipment)
{
    public JsonElement? Profile => TryGet(CharacterInfo, "profile");
    public JsonElement? Stats => TryGet(CharacterInfo, "stat");
    public JsonElement? Titles => TryGet(CharacterInfo, "title");
    public JsonElement? Ranking => TryGet(CharacterInfo, "ranking");
    public JsonElement? Daevanion => TryGet(CharacterInfo, "daevanion");
    public JsonElement? EquipmentData => TryGet(Equipment, "equipment");
    public JsonElement? PetWing => TryGet(Equipment, "petwing");
    public JsonElement? Skills => TryGet(Equipment, "skill");

    public string? CharacterName => GetString(Profile, "characterName");
    public string? ApiClassName => GetString(Profile, "className");
    public string? ServerName => GetString(Profile, "serverName");
    public string? FactionName => GetString(Profile, "raceName");
    public long? CombatPower => GetInt64(Profile, "combatPower");
    public int? CharacterLevel => GetInt32(Profile, "characterLevel");
    public int? ItemLevel => GetStatInt32("ItemLevel");

    private int? GetStatInt32(string type)
    {
        var statList = TryGet(Stats, "statList");
        if (statList is not { ValueKind: JsonValueKind.Array } array)
        {
            return null;
        }

        foreach (var stat in array.EnumerateArray())
        {
            if (!stat.TryGetProperty("type", out var typeElement) ||
                typeElement.ValueKind != JsonValueKind.String ||
                !string.Equals(typeElement.GetString(), type, StringComparison.Ordinal))
            {
                continue;
            }

            if (!stat.TryGetProperty("value", out var valueElement))
            {
                return null;
            }

            if (valueElement.ValueKind == JsonValueKind.Number &&
                valueElement.TryGetInt32(out var number))
            {
                return number;
            }

            if (valueElement.ValueKind == JsonValueKind.String &&
                int.TryParse(valueElement.GetString(), out number))
            {
                return number;
            }

            return null;
        }

        return null;
    }

    public static JsonElement? TryGet(JsonElement? parent, string propertyName)
    {
        if (parent is not { ValueKind: JsonValueKind.Object } element ||
            !element.TryGetProperty(propertyName, out var value))
        {
            return null;
        }

        return value.Clone();
    }

    private static string? GetString(JsonElement? parent, string propertyName)
    {
        var value = TryGet(parent, propertyName);
        return value is { ValueKind: JsonValueKind.String } element
            ? element.GetString()
            : null;
    }

    private static long? GetInt64(JsonElement? parent, string propertyName)
    {
        var value = TryGet(parent, propertyName);
        if (value is not { } element)
        {
            return null;
        }

        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out var number))
        {
            return number;
        }

        return element.ValueKind == JsonValueKind.String &&
               long.TryParse(element.GetString(), out number)
            ? number
            : null;
    }

    private static int? GetInt32(JsonElement? parent, string propertyName)
    {
        var value = TryGet(parent, propertyName);
        if (value is not { } element)
        {
            return null;
        }

        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var number))
        {
            return number;
        }

        return element.ValueKind == JsonValueKind.String &&
               int.TryParse(element.GetString(), out number)
            ? number
            : null;
    }
}
