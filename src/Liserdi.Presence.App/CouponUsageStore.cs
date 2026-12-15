using System.IO;
using System.Text.Json;

namespace Liserdi.Presence.App;

internal sealed class CouponUsageStore
{
    private readonly string _filePath;

    public CouponUsageStore(string? filePath = null)
    {
        _filePath = filePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LISERDI",
            "Presence",
            "used-coupon-codes.json");
    }

    public HashSet<string> Load()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }

            var savedCodes = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(_filePath));
            return (savedCodes ?? [])
                .Where(IsValidCode)
                .Select(code => code.ToUpperInvariant())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public void Save(IEnumerable<string> usedCodes)
    {
        ArgumentNullException.ThrowIfNull(usedCodes);

        var normalizedCodes = usedCodes
            .Where(IsValidCode)
            .Select(code => code.ToUpperInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(code => code, StringComparer.Ordinal)
            .ToArray();

        var directory = Path.GetDirectoryName(_filePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporaryPath = _filePath + ".tmp";
        try
        {
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(normalizedCodes));
            File.Move(temporaryPath, _filePath, overwrite: true);
        }
        catch
        {
            TryDeleteTemporaryFile(temporaryPath);
            throw;
        }
    }

    private static bool IsValidCode(string? code)
    {
        return !string.IsNullOrWhiteSpace(code)
            && code.Length is >= 4 and <= 48
            && code.All(character =>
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
