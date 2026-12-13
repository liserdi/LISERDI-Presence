using System.Text.Json;

namespace Liserdi.Presence.Aion2.Models;

/// <summary>
/// Minimal, typed character data needed by Discord Rich Presence.
/// Only selected fields are retained; the raw NCSOFT response is discarded.
/// </summary>
public sealed record Aion2ApiCharacterData(
    DateTimeOffset RetrievedAtUtc,
    string? ServerName,
    string? FactionName,
    long? CombatPower,
    int? CharacterLevel,
    int? ItemLevel,
    string? LegionName = null)
{
    public static Aion2ApiCharacterData FromInfo(DateTimeOffset retrievedAtUtc, JsonElement info)
    {
        var profile = GetProperty(info, "profile");
        var stats = GetProperty(info, "stat");
        return new Aion2ApiCharacterData(
            retrievedAtUtc,
            GetString(profile, "serverName"),
            GetString(profile, "raceName"),
            GetInt64(profile, "combatPower"),
            GetInt32(profile, "characterLevel"),
            GetStatInt32(stats, "ItemLevel"),
            GetLegionName(profile, "regionName"));
    }

    private static JsonElement? GetProperty(JsonElement? parent, string propertyName)
    {
        if (parent is not { ValueKind: JsonValueKind.Object } element ||
            !element.TryGetProperty(propertyName, out var value))
        {
            return null;
        }

        return value;
    }

    private static string? GetString(JsonElement? parent, string propertyName)
    {
        var value = GetProperty(parent, propertyName);
        return value is { ValueKind: JsonValueKind.String } element
            ? element.GetString()
            : null;
    }

    private static string? GetLegionName(JsonElement? parent, string propertyName)
    {
        var value = GetString(parent, propertyName);
        if (string.IsNullOrWhiteSpace(value)) return null;

        var normalized = value.Trim();
        if (normalized.Length > 48 || normalized.Any(char.IsControl)) return null;

        // The observed API field is also named "regionName" in some schemas.
        // Avoid publishing known region codes as a legion name.
        if (normalized.Equals("eu", StringComparison.OrdinalIgnoreCase) ||
            normalized.Equals("nae", StringComparison.OrdinalIgnoreCase) ||
            normalized.Equals("naw", StringComparison.OrdinalIgnoreCase) ||
            normalized.Equals("la", StringComparison.OrdinalIgnoreCase) ||
            normalized.Equals("as", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return normalized;
    }

    private static long? GetInt64(JsonElement? parent, string propertyName)
    {
        var value = GetProperty(parent, propertyName);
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
        var value = GetProperty(parent, propertyName);
        if (value is not { } element) return null;
        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var number)) return number;
        return element.ValueKind == JsonValueKind.String && int.TryParse(element.GetString(), out number) ? number : null;
    }

    private static int? GetStatInt32(JsonElement? stats, string type)
    {
        var statList = GetProperty(stats, "statList");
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
}
