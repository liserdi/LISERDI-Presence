using System.IO;
using System.Text.Json;

namespace Liserdi.Presence.App;

internal sealed class TwitchDropSeenStore
{
    private readonly string _filePath;

    public TwitchDropSeenStore(string? filePath = null)
    {
        _filePath = filePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LISERDI",
            "Presence",
            "seen-twitch-drop-campaigns.json");
    }

    public HashSet<string> Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }

            var savedIds = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(_filePath));
            return (savedIds ?? [])
                .Where(IsValidId)
                .Select(id => id.ToUpperInvariant())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public void Save(IEnumerable<string> seenCampaignIds)
    {
        ArgumentNullException.ThrowIfNull(seenCampaignIds);

        var normalizedIds = seenCampaignIds
            .Where(IsValidId)
            .Select(id => id.ToUpperInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToArray();

        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporaryPath = _filePath + ".tmp";
        try
        {
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(normalizedIds));
            File.Move(temporaryPath, _filePath, overwrite: true);
        }
        catch
        {
            TryDeleteTemporaryFile(temporaryPath);
            throw;
        }
    }

    private static bool IsValidId(string? id)
    {
        return !string.IsNullOrWhiteSpace(id)
            && id.Length is >= 1 and <= 80
            && id.All(character =>
                character is >= 'A' and <= 'Z'
                    or >= 'a' and <= 'z'
                    or >= '0' and <= '9'
                    or '-');
    }

    private static void TryDeleteTemporaryFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup.
        }
        catch (UnauthorizedAccessException)
        {
            // Best-effort cleanup.
        }
    }
}
