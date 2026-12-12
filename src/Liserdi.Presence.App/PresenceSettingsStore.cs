using System.IO;
using System.Text.Json;

namespace Liserdi.Presence.App;

internal sealed record PresenceSettings(
    string DiscordApplicationId,
    string? Aion2ClassId = null,
    bool ShowCharacterName = false,
    bool ShowServer = false,
    bool ShowLocation = false,
    bool ShowCombatPower = false,
    bool ShowItemLevel = false,
    bool ShowFaction = false,
    bool ShowPartySize = false,
    bool ShowCharacterLevel = false,
    bool ShowRegion = false,
    bool ShowClassIcon = true,
    bool ShowSessionTimer = true,
    bool StartWithWindows = false)
{
    public static PresenceSettings Empty { get; } = new(string.Empty);
}

internal static class PresenceSettingsStore
{
    private static readonly string SettingsDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LISERDI",
        "Presence");

    private static readonly string SettingsPath = Path.Combine(SettingsDirectory, "settings.json");

    public static PresenceSettings LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath))
            {
                return PresenceSettings.Empty;
            }

            var json = File.ReadAllText(SettingsPath);
            return JsonSerializer.Deserialize<PresenceSettings>(json)
                ?? PresenceSettings.Empty;
        }
        catch (IOException)
        {
            return PresenceSettings.Empty;
        }
        catch (JsonException)
        {
            return PresenceSettings.Empty;
        }
        catch (UnauthorizedAccessException)
        {
            return PresenceSettings.Empty;
        }
    }

    public static async Task SaveSettingsAsync(
        PresenceSettings settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Directory.CreateDirectory(SettingsDirectory);

        var temporaryPath = SettingsPath + ".tmp";
        var json = JsonSerializer.Serialize(settings);

        await File.WriteAllTextAsync(temporaryPath, json, cancellationToken)
            .ConfigureAwait(false);

        File.Move(temporaryPath, SettingsPath, overwrite: true);
    }

    public static bool IsValidApplicationId(string value)
    {
        return value.Length is >= 17 and <= 20 && value.All(char.IsAsciiDigit);
    }
}