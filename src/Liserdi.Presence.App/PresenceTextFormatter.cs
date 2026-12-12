using Liserdi.Presence.Aion2.Models;

namespace Liserdi.Presence.App;

internal static class PresenceTextFormatter
{
    public static string BuildStateText(Aion2RuntimeSnapshot snapshot, PresenceSettings settings)
    {
        var identity = snapshot.Identity;
        if (identity is null) return string.Empty;

        var firstLine = new List<string> { $"Клас: {identity.ClassNameUk}" };
        var secondLine = new List<string>();

        if (settings.ShowCharacterName && !string.IsNullOrWhiteSpace(identity.CharacterName))
            firstLine.Add(identity.CharacterName);

        var apiData = snapshot.ApiData;

        if (settings.ShowServer && !string.IsNullOrWhiteSpace(apiData?.ServerName))
            secondLine.Add($"Сервер: {apiData.ServerName}");

        if (settings.ShowRegion && LocalizeRegion(identity.Region) is { } region)
            secondLine.Add($"Регіон: {region}");

        if (settings.ShowCharacterLevel && apiData?.CharacterLevel is int characterLevel && characterLevel > 0)
            secondLine.Add($"Рівень: {characterLevel}");

        if (settings.ShowCombatPower && apiData?.CombatPower is long combatPower && combatPower > 0)
            secondLine.Add($"Бойова сила: {combatPower:N0}");

        if (settings.ShowFaction && LocalizeFaction(apiData?.FactionName) is { } faction)
            secondLine.Add($"Фракція: {faction}");

        if (settings.ShowItemLevel && snapshot.EffectiveItemLevel is int itemLevel && itemLevel > 0)
            secondLine.Add($"Рівень спорядження: {itemLevel:N0}");

        if (settings.ShowLocation && snapshot.LocationLabelUk is { } location)
            secondLine.Add(location);

        if (settings.ShowPartySize && snapshot.PartySize is int partySize && partySize > 0)
            secondLine.Add($"Група: {partySize}");

        var lines = new List<string> { string.Join(" · ", firstLine) };
        if (secondLine.Count > 0) lines.Add(string.Join(" · ", secondLine));

        return LimitDiscordText(string.Join("\n", lines));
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
