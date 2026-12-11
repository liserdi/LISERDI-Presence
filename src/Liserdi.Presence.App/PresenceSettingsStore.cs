using System.IO;
using System.Text.Json;

namespace Liserdi.Presence.App;

internal sealed record PresenceSettings(
    string DiscordApplicationId,
    string? Aion2ClassId = null);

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
                return new PresenceSettings(string.Empty);
            }

            var json = File.ReadAllText(SettingsPath);
            return JsonSerializer.Deserialize<PresenceSettings>(json)
                ?? new PresenceSettings(string.Empty);
        }
        catch (IOException)
        {
            return new PresenceSettings(string.Empty);
        }
        catch (JsonException)
        {
            return new PresenceSettings(string.Empty);
        }
        catch (UnauthorizedAccessException)
        {
            return new PresenceSettings(string.Empty);
        }
    }

    public static async Task SaveSettingsAsync(
        string applicationId,
        string? aion2ClassId,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(SettingsDirectory);

        var temporaryPath = SettingsPath + ".tmp";
        var json = JsonSerializer.Serialize(
            new PresenceSettings(applicationId, aion2ClassId));

        await File.WriteAllTextAsync(temporaryPath, json, cancellationToken)
            .ConfigureAwait(false);

        File.Move(temporaryPath, SettingsPath, overwrite: true);
    }

    public static bool IsValidApplicationId(string value)
    {
        return value.Length is >= 17 and <= 20 && value.All(char.IsAsciiDigit);
    }
}
