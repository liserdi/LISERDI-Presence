using Liserdi.Presence.Aion2.Models;

namespace Liserdi.Presence.App;

internal static class PresenceTextFormatter
{
    /// <summary>
    /// Discord displays the state field on one line. Keep the most useful identity
    /// details first so the class, nickname and Combat Power survive narrow layouts.
    /// </summary>
    public static string BuildStateText(Aion2RuntimeSnapshot snapshot, PresenceSettings settings)
    {
        var identity = snapshot.Identity;
        if (identity is null) return string.Empty;

        var parts = new List<string> { identity.ClassNameUk };

        if (settings.ShowCharacterName && !string.IsNullOrWhiteSpace(identity.CharacterName))
            parts.Add(identity.CharacterName);

        var apiData = snapshot.ApiData;
        if (settings.ShowCombatPower && apiData?.CombatPower is long combatPower && combatPower > 0)
            parts.Add($"БС {combatPower:N0}");

        if (settings.ShowServer && !string.IsNullOrWhiteSpace(apiData?.ServerName))
            parts.Add($"Сервер {apiData.ServerName}");

        if (settings.ShowRegion && LocalizeRegion(identity.Region) is { } region)
            parts.Add(region);

        if (settings.ShowCharacterLevel && apiData?.CharacterLevel is int characterLevel && characterLevel > 0)
            parts.Add($"Рів. {characterLevel}");

        if (settings.ShowFaction && LocalizeFaction(apiData?.FactionName) is { } faction)
            parts.Add(faction);

        if (settings.ShowItemLevel && snapshot.EffectiveItemLevel is int itemLevel && itemLevel > 0)
            parts.Add($"IL {itemLevel:N0}");

        if (settings.ShowLocation && snapshot.LocationLabelUk is { } location)
            parts.Add(location);

        if (settings.ShowPartySize && snapshot.PartySize is int partySize && partySize > 0)
            parts.Add($"Група {partySize}");

        return LimitDiscordText(string.Join(" · ", parts));
    }

    /// <summary>
    /// Full optional information is available in Discord's hover tooltip on the class image.
    /// </summary>
    public static string BuildTooltipText(Aion2RuntimeSnapshot snapshot, PresenceSettings settings)
    {
        var identity = snapshot.Identity;
        if (identity is null) return string.Empty;

        var parts = new List<string> { $"Клас: {identity.ClassNameUk}" };
        var apiData = snapshot.ApiData;

        if (settings.ShowCharacterName && !string.IsNullOrWhiteSpace(identity.CharacterName))
            parts.Add($"Персонаж: {identity.CharacterName}");

        if (settings.ShowCombatPower && apiData?.CombatPower is long combatPower && combatPower > 0)
            parts.Add($"Бойова сила: {combatPower:N0}");

        if (settings.ShowServer && !string.IsNullOrWhiteSpace(apiData?.ServerName))
            parts.Add($"Сервер: {apiData.ServerName}");

        if (settings.ShowRegion && LocalizeRegion(identity.Region) is { } region)
            parts.Add($"Регіон: {region}");

        if (settings.ShowCharacterLevel && apiData?.CharacterLevel is int characterLevel && characterLevel > 0)
            parts.Add($"Рівень: {characterLevel}");

        if (settings.ShowFaction && LocalizeFaction(apiData?.FactionName) is { } faction)
            parts.Add($"Фракція: {faction}");

        if (settings.ShowItemLevel && snapshot.EffectiveItemLevel is int itemLevel && itemLevel > 0)
            parts.Add($"Рівень спорядження: {itemLevel:N0}");

        if (settings.ShowLocation && snapshot.LocationLabelUk is { } location)
            parts.Add(location);

        if (settings.ShowPartySize && snapshot.PartySize is int partySize && partySize > 0)
            parts.Add($"Група: {partySize}");

        return LimitDiscordText(string.Join(" · ", parts));
    }

    private static string? LocalizeRegion(string? source) => source?.Trim().ToLowerInvariant() switch
    {
        "eu" => "Європа",
        "nae" => "Північна Америка · схід",
        "naw" => "Північна Америка · захід",
        "la" => "Південна Америка",
        "as" => "Азія",
        _ => null
    };

    private static string? LocalizeFaction(string? source) => source?.Trim() switch
    {
        "Elyos" => "Елійці",
        "Asmodian" => "Асмодійці",
        _ => null
    };

    private static string LimitDiscordText(string value)
    {
        const int maximumLength = 128;
        return value.Length <= maximumLength ? value : value[..(maximumLength - 1)] + "…";
    }
}
