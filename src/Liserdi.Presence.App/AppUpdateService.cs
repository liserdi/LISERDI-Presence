using System.IO;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace Liserdi.Presence.App;

internal sealed record AppUpdateRelease(
    Version Version,
    string TagName,
    string DownloadUrl,
    string Sha256,
    long AssetSize,
    string ReleaseNotes);

internal sealed record AppReleaseHistoryItem(
    Version Version,
    DateTimeOffset PublishedAtUtc,
    string ReleaseNotes);

internal static class AppUpdateService
{
    private const string LatestReleaseUrl =
        "https://api.github.com/repos/liserdi/LISERDI-Presence-Releases/releases/latest";
    private const string RecentReleasesUrl =
        "https://api.github.com/repos/liserdi/LISERDI-Presence-Releases/releases?per_page=20";
    private const int MaximumHistoryResponseBytes = 2 * 1024 * 1024;
    private const string AllowedAssetPrefix =
        "https://github.com/liserdi/LISERDI-Presence-Releases/releases/download/";
    internal const string DesktopRuntimeDownloadUrl =
        "https://dotnet.microsoft.com/en-us/download/dotnet/10.0";
    private const string FrameworkDependentAssetName = "LISERDI-Presence-Net10.exe";
    private const long MaximumAssetBytes = 20L * 1024 * 1024;

    private static readonly HttpClient HttpClient = CreateHttpClient();

    public static Version CurrentVersion
    {
        get
        {
            var version = Assembly.GetEntryAssembly()?.GetName().Version
                ?? new Version(0, 4, 0, 0);

            return new Version(
                version.Major,
                version.Minor,
                Math.Max(0, version.Build),
                Math.Max(0, version.Revision));
        }
    }

    public static string CurrentVersionLabel =>
        $"{CurrentVersion.Major}.{CurrentVersion.Minor}.{CurrentVersion.Build}";

    public static async Task<IReadOnlyList<AppReleaseHistoryItem>> GetRecentReleaseHistoryAsync(
        int maximumEntries = 5,
        CancellationToken cancellationToken = default)
    {
        if (maximumEntries is < 1 or > 5)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumEntries));
        }

        using var response = await HttpClient.GetAsync(
            RecentReleasesUrl,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync(cancellationToken)
            .ConfigureAwait(false);
        if (System.Text.Encoding.UTF8.GetByteCount(json) > MaximumHistoryResponseBytes)
        {
            throw new InvalidDataException("Відповідь з історією релізів завелика.");
        }

        return ParseRecentReleaseHistory(json, maximumEntries);
    }

    internal static IReadOnlyList<AppReleaseHistoryItem> ParseRecentReleaseHistory(
        string json,
        int maximumEntries = 5)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (maximumEntries is < 1 or > 5)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumEntries));
        }

        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("GitHub повернув некоректний список релізів.");
        }

        var result = new List<AppReleaseHistoryItem>(maximumEntries);
        var uniqueChangeLists = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var release in document.RootElement.EnumerateArray())
        {
            if (release.ValueKind != JsonValueKind.Object ||
                IsTrue(release, "draft") ||
                IsTrue(release, "prerelease"))
            {
                continue;
            }

            var tagName = ReadString(release, "tag_name");
            if (string.IsNullOrWhiteSpace(tagName) ||
                !Version.TryParse(tagName.TrimStart('v', 'V'), out var parsedVersion) ||
                parsedVersion.Build < 0)
            {
                continue;
            }

            var publishedAtText = ReadString(release, "published_at");
            if (!DateTimeOffset.TryParse(
                    publishedAtText,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                    out var publishedAtUtc))
            {
                continue;
            }

            var releaseNotes = FormatReleaseNotes(ReadString(release, "body"));
            // GitHub can contain multiple build tags with the same release notes.
            // Keep the newest copy and do not repeat identical change lists.
            if (!uniqueChangeLists.Add(releaseNotes))
            {
                continue;
            }

            result.Add(new AppReleaseHistoryItem(
                new Version(parsedVersion.Major, parsedVersion.Minor, parsedVersion.Build, 0),
                publishedAtUtc,
                releaseNotes));

            if (result.Count >= maximumEntries)
            {
                break;
            }
        }

        return result;
    }

    private static string? ReadString(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out var value) &&
               value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static bool IsTrue(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out var value) &&
               value.ValueKind == JsonValueKind.True;
    }

    internal static void EnsureDesktopRuntimeInstalled(bool runtimeInstalled)
    {
        if (!runtimeInstalled)
        {
            throw new InvalidOperationException(
                "Для компактного оновлення потрібен .NET 10 Desktop Runtime x64. " +
                $"Встанови його з офіційної сторінки Microsoft: {DesktopRuntimeDownloadUrl}");
        }
    }

    internal static JsonElement? FindFrameworkDependentAsset(JsonElement assets)
    {
        if (assets.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var assetCandidate in assets.EnumerateArray())
        {
            if (assetCandidate.ValueKind == JsonValueKind.Object &&
                assetCandidate.TryGetProperty("name", out var nameElement) &&
                string.Equals(nameElement.GetString(), FrameworkDependentAssetName, StringComparison.Ordinal))
            {
                return assetCandidate;
            }
        }

        return null;
    }

    public static async Task<AppUpdateRelease?> CheckForUpdateAsync(
        CancellationToken cancellationToken = default)
    {
        using var response = await HttpClient.GetAsync(
            LatestReleaseUrl,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        await using var responseStream = await response.Content
            .ReadAsStreamAsync(cancellationToken)
            .ConfigureAwait(false);

        using var document = await JsonDocument.ParseAsync(
            responseStream,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        var root = document.RootElement;
        if (root.TryGetProperty("draft", out var draftElement) &&
            draftElement.ValueKind == JsonValueKind.True)
        {
            return null;
        }

        var tagName = root.GetProperty("tag_name").GetString();
        if (string.IsNullOrWhiteSpace(tagName) ||
            !Version.TryParse(tagName.TrimStart('v', 'V'), out var parsedVersion) ||
            parsedVersion.Build < 0)
        {
            throw new InvalidDataException("GitHub повернув некоректну версію оновлення.");
        }

        var releaseVersion = new Version(
            parsedVersion.Major,
            parsedVersion.Minor,
            parsedVersion.Build,
            0);

        if (releaseVersion <= CurrentVersion)
        {
            return null;
        }

        if (!root.TryGetProperty("assets", out var assets) ||
            assets.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("У релізі немає списку файлів.");
        }

        EnsureDesktopRuntimeInstalled(DotNetRuntimeDetector.IsInstalled());
        var selectedAsset = FindFrameworkDependentAsset(assets);

        if (selectedAsset is null)
        {
            throw new InvalidDataException(
                "У релізі не знайдено компактний файл LISERDI-Presence-Net10.exe.");
        }

        var asset = selectedAsset.Value;
        var downloadUrl = asset.GetProperty("browser_download_url").GetString();
        var digest = asset.TryGetProperty("digest", out var digestElement)
            ? digestElement.GetString()
            : null;
        var size = asset.TryGetProperty("size", out var sizeElement)
            ? sizeElement.GetInt64()
            : 0;

        if (string.IsNullOrWhiteSpace(downloadUrl) ||
            !downloadUrl.StartsWith(AllowedAssetPrefix, StringComparison.Ordinal) ||
            !Uri.TryCreate(downloadUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Посилання на файл оновлення не пройшло перевірку.");
        }

        if (digest is null ||
            !digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ||
            digest.Length != 71 ||
            !digest.AsSpan(7).ToArray().All(Uri.IsHexDigit))
        {
            throw new InvalidDataException("GitHub не надав коректний SHA-256 для оновлення.");
        }

        if (size <= 0 || size > MaximumAssetBytes)
        {
            throw new InvalidDataException("Розмір файлу оновлення виходить за дозволені межі.");
        }

        var releaseNotes = root.TryGetProperty("body", out var bodyElement)
            ? FormatReleaseNotes(bodyElement.GetString())
            : "Опис змін не додано.";

        return new AppUpdateRelease(
            releaseVersion,
            tagName,
            downloadUrl,
            digest[7..].ToLowerInvariant(),
            size,
            releaseNotes);
    }

    public static async Task<string> DownloadUpdateAsync(
        AppUpdateRelease release,
        IProgress<long>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(release);

        var updateDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LISERDI",
            "Presence",
            "Updates");

        Directory.CreateDirectory(updateDirectory);

        // Each download gets its own paths. This prevents two running app instances
        // or a previous updater helper from contending for the same staged EXE.
        var downloadId = Guid.NewGuid().ToString("N");
        var versionLabel = $"{release.Version.Major}.{release.Version.Minor}.{release.Version.Build}";
        var finalPath = Path.Combine(
            updateDirectory,
            $"LISERDI-Presence-{versionLabel}-{downloadId}.exe");
        var partialPath = finalPath + ".download";

        try
        {
            using var response = await HttpClient.GetAsync(
                release.DownloadUrl,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false);

            response.EnsureSuccessStatusCode();

            if (response.Content.Headers.ContentLength is long contentLength &&
                (contentLength <= 0 || contentLength > MaximumAssetBytes))
            {
                throw new InvalidDataException("Розмір завантаження виходить за дозволені межі.");
            }

            await using var input = await response.Content
                .ReadAsStreamAsync(cancellationToken)
                .ConfigureAwait(false);

            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[128 * 1024];
            long totalBytes = 0;

            // Close the exclusively locked output stream before moving the file.
            // On Windows, moving a file while this FileShare.None handle is open fails
            // with "The process cannot access the file because it is being used by another process".
            await using (var output = new FileStream(
                partialPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                128 * 1024,
                FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                while (true)
                {
                    var read = await input.ReadAsync(buffer.AsMemory(), cancellationToken)
                        .ConfigureAwait(false);
                    if (read == 0)
                    {
                        break;
                    }

                    totalBytes += read;
                    if (totalBytes > MaximumAssetBytes)
                    {
                        throw new InvalidDataException("Файл оновлення перевищив максимальний дозволений розмір.");
                    }

                    hash.AppendData(buffer, 0, read);
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken)
                        .ConfigureAwait(false);
                    progress?.Report(totalBytes);
                }

                await output.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            if (totalBytes != release.AssetSize)
            {
                throw new InvalidDataException("Завантажений файл має неочікуваний розмір.");
            }

            var actualHash = hash.GetHashAndReset();
            var expectedBytes = Convert.FromHexString(release.Sha256);
            if (!CryptographicOperations.FixedTimeEquals(expectedBytes, actualHash))
            {
                throw new InvalidDataException("SHA-256 не збігся. Файл оновлення відхилено.");
            }

            // The destination name is unique and does not overwrite a file that
            // could already be in use by an updater process.
            File.Move(partialPath, finalPath);
            return finalPath;
        }
        catch
        {
            try
            {
                if (File.Exists(partialPath))
                {
                    File.Delete(partialPath);
                }
            }
            catch (IOException)
            {
                // A partial download is harmless; a later attempt uses a fresh unique path.
            }
            catch (UnauthorizedAccessException)
            {
                // A partial download is harmless; a later attempt uses a fresh unique path.
            }

            throw;
        }
    }

    internal static string FormatReleaseNotes(string? markdown)
    {
        const int maximumBullets = 3;
        const int maximumBulletLength = 140;
        const string emptyNotes = "Короткий опис змін не додано.";

        if (string.IsNullOrWhiteSpace(markdown))
        {
            return emptyNotes;
        }

        var lines = markdown
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n');
        var hasHighlightsHeading = lines.Any(IsReleaseHighlightsHeading);
        var insideHighlights = !hasHighlightsHeading;
        var bullets = new List<string>(maximumBullets);

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                if (insideHighlights)
                {
                    break;
                }

                insideHighlights = IsReleaseHighlightsHeading(line);
                continue;
            }

            if (!insideHighlights)
            {
                continue;
            }

            string? bullet = null;
            if (line.StartsWith("- ", StringComparison.Ordinal) ||
                line.StartsWith("* ", StringComparison.Ordinal) ||
                line.StartsWith("• ", StringComparison.Ordinal))
            {
                bullet = line[2..].Trim();
            }

            if (string.IsNullOrWhiteSpace(bullet))
            {
                continue;
            }

            bullet = bullet.Replace("**", string.Empty, StringComparison.Ordinal).Trim();

            if (bullet.Length > maximumBulletLength)
            {
                var preferredCutoff = maximumBulletLength - 1;
                var cutoff = bullet.LastIndexOf(' ', preferredCutoff);
                if (cutoff < maximumBulletLength / 2)
                {
                    cutoff = preferredCutoff;
                }

                bullet = bullet[..cutoff].TrimEnd() + "…";
            }

            bullets.Add("• " + bullet);
            if (bullets.Count == maximumBullets)
            {
                break;
            }
        }

        return bullets.Count == 0
            ? emptyNotes
            : string.Join(Environment.NewLine, bullets);
    }

    private static bool IsReleaseHighlightsHeading(string heading) =>
        string.Equals(heading, "## Що нового", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(heading, "## What's new", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(heading, "## What’s new", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(heading, "## Release highlights", StringComparison.OrdinalIgnoreCase);

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(10)
        };

        client.DefaultRequestHeaders.UserAgent.Add(
            new ProductInfoHeaderValue("LISERDI-Presence-Updater", "1.0"));
        client.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        client.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
        return client;
    }
}
