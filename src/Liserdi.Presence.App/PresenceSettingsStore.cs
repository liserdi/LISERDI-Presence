using System.IO;
using System.Text.Json;

namespace Liserdi.Presence.App;

internal static class PresenceSettingsStore
{
    private static readonly string SettingsDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LISERDI",
        "Presence");

    private static readonly string SettingsPath = Path.Combine(SettingsDirectory, "settings.json");

    public static string LoadApplicationId()
    {
        try
        {
            if (!File.Exists(SettingsPath))
            {
                return string.Empty;
            }

            var json = File.ReadAllText(SettingsPath);
            var settings = JsonSerializer.Deserialize<PresenceSettings>(json);
            return settings?.DiscordApplicationId ?? string.Empty;
        }
        catch (IOException)
        {
            return string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
        catch (UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }

    public static async Task SaveApplicationIdAsync(
        string applicationId,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(SettingsDirectory);

        var temporaryPath = SettingsPath + ".tmp";
        var json = JsonSerializer.Serialize(new PresenceSettings(applicationId));

        await File.WriteAllTextAsync(temporaryPath, json, cancellationToken).ConfigureAwait(false);
        File.Move(temporaryPath, SettingsPath, overwrite: true);
    }

    public static bool IsValidApplicationId(string value)
    {
        return value.Length is >= 17 and <= 20 && value.All(char.IsAsciiDigit);
    }

    private sealed record PresenceSettings(string DiscordApplicationId);
}
