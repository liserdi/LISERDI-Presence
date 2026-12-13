using System.Globalization;
using Liserdi.Presence.Aion2.Models;

namespace Liserdi.Presence.App;

internal static class PresenceTextFormatter
{
    /// <summary>
    /// Discord renders details as the first text row under the application name.
    /// Keep character identity and current location here; combat stats are displayed in state.
    /// </summary>
    public static string BuildDetailsText(Aion2RuntimeSnapshot snapshot, PresenceSettings settings)
    {
        var identity = snapshot.Identity;
        if (identity is null) return string.Empty;

        var parts = new List<string>();

        if (settings.ShowCharacterName && !string.IsNullOrWhiteSpace(identity.CharacterName))
            parts.Add(identity.CharacterName);

        if (!string.IsNullOrWhiteSpace(identity.ClassNameUk))
            parts.Add(identity.ClassNameUk);

        var apiData = snapshot.ApiData;

        if (settings.ShowLegion && !string.IsNullOrWhiteSpace(apiData?.LegionName))
            parts.Add($"Легіон {apiData.LegionName}");

        if (settings.ShowLocation && !string.IsNullOrWhiteSpace(snapshot.LocationNameUk))
            parts.Add(snapshot.LocationNameUk);

        // Secondary metadata follows the character's core identity.

        if (settings.ShowServer && !string.IsNullOrWhiteSpace(apiData?.ServerName))
            parts.Add($"Сервер {apiData.ServerName}");

        if (settings.ShowRegion && LocalizeRegion(identity.Region) is { } region)
            parts.Add(region);

        if (settings.ShowFaction && LocalizeFaction(apiData?.FactionName) is { } faction)
            parts.Add(faction);

        return LimitDiscordText(string.Join(" · ", parts));
    }

    /// <summary>
    /// Discord renders state as the second text row under the application name.
    /// Keep the current action first, followed by combat stats and party count.
    /// </summary>
    public static string BuildStateText(Aion2RuntimeSnapshot snapshot, PresenceSettings settings)
    {
        var parts = new List<string>();

        if (snapshot.ActivePlayerActivity is { } activity &&
            !string.IsNullOrWhiteSpace(activity.DisplayNameUk))
        {
            parts.Add(activity.DisplayNameUk);
        }

        var combatPower = snapshot.EffectiveCombatPower;
        if (settings.ShowCombatPower && combatPower is long value && value > 0)
            parts.Add($"CP {FormatCompactThousands(value)}");

        if (settings.ShowItemLevel && snapshot.EffectiveItemLevel is int itemLevel && itemLevel > 0)
            parts.Add($"GS {FormatCompactGearScore(itemLevel)}");

        if (settings.ShowPartySize && snapshot.PartySize is int partySize && partySize > 0)
        {
            var partyLabel = snapshot.PartyCapacity is int capacity && capacity > 0
                ? $"{partySize}/{capacity}"
                : partySize.ToString(CultureInfo.GetCultureInfo("uk-UA"));
            parts.Add($"Група {partyLabel}");
        }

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

        if (settings.ShowCombatPower && snapshot.EffectiveCombatPower is long combatPower && combatPower > 0)
            parts.Add($"CP (Combat Power): {FormatCompactThousands(combatPower)}");

        if (settings.ShowServer && !string.IsNullOrWhiteSpace(apiData?.ServerName))
            parts.Add($"Сервер: {apiData.ServerName}");

        if (settings.ShowRegion && LocalizeRegion(identity.Region) is { } region)
            parts.Add($"Регіон: {region}");

        if (settings.ShowCharacterLevel && apiData?.CharacterLevel is int characterLevel && characterLevel > 0)
            parts.Add($"Рівень: {characterLevel}");

        if (settings.ShowFaction && LocalizeFaction(apiData?.FactionName) is { } faction)
            parts.Add($"Фракція: {faction}");

        if (settings.ShowLegion && !string.IsNullOrWhiteSpace(apiData?.LegionName))
            parts.Add($"Легіон: {apiData.LegionName}");

        if (settings.ShowItemLevel && snapshot.EffectiveItemLevel is int itemLevel && itemLevel > 0)
            parts.Add($"GS (Gear Score): {FormatCompactGearScore(itemLevel)}");

        if (snapshot.ActivePlayerActivity is { } activity)
            parts.Add($"Дія: {activity.DisplayNameUk}");

        if (settings.ShowLocation && snapshot.LocationLabelUk is { } location)
            parts.Add($"Локація: {location}");

        if (settings.ShowPartySize && snapshot.PartySize is int partySize && partySize > 0)
        {
            var partyLabel = snapshot.PartyCapacity is int capacity && capacity > 0
                ? $"{partySize}/{capacity}"
                : partySize.ToString(CultureInfo.GetCultureInfo("uk-UA"));
            parts.Add($"Група: {partyLabel}");
        }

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

    // Gear Score keeps one decimal place: 2150 -> 2.2К.
    private static string FormatCompactGearScore(int value)
    {
        if (value < 1_000)
        {
            return value.ToString("N0", CultureInfo.GetCultureInfo("uk-UA"));
        }

        var thousands = Math.Round(value / 1_000m, 1, MidpointRounding.AwayFromZero);
        return $"{thousands.ToString("0.0", CultureInfo.InvariantCulture)}К";
    }

    // Combat Power is intentionally shown as whole thousands: 134590 -> 134К.
    private static string FormatCompactThousands(long value)
    {
        var culture = CultureInfo.GetCultureInfo("uk-UA");
        return value >= 1_000
            ? $"{(value / 1_000).ToString("N0", culture)}К"
            : value.ToString("N0", culture);
    }

    private static string LimitDiscordText(string value)
    {
        const int maximumLength = 128;
        return value.Length <= maximumLength ? value : value[..(maximumLength - 1)] + "…";
    }
}
