using System.IO;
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
    long AssetSize);

internal static class AppUpdateService
{
    private const string LatestReleaseUrl =
        "https://api.github.com/repos/liserdi/LISERDI-Presence-Releases/releases/latest";
    private const string AllowedAssetPrefix =
        "https://github.com/liserdi/LISERDI-Presence-Releases/releases/download/";
    private const string AssetName = "LISERDI-Presence.exe";
    private const long MaximumAssetBytes = 120L * 1024 * 1024;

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

        foreach (var asset in assets.EnumerateArray())
        {
            if (!asset.TryGetProperty("name", out var nameElement) ||
                !string.Equals(nameElement.GetString(), AssetName, StringComparison.Ordinal))
            {
                continue;
            }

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

            return new AppUpdateRelease(
                releaseVersion,
                tagName,
                downloadUrl,
                digest[7..].ToLowerInvariant(),
                size);
        }

        throw new InvalidDataException("У найновішому релізі не знайдено LISERDI-Presence.exe.");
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

        var fileName = $"LISERDI-Presence-{release.Version.Major}.{release.Version.Minor}.{release.Version.Build}.exe";
        var finalPath = Path.Combine(updateDirectory, fileName);
        if (File.Exists(finalPath) &&
            await FileHasExpectedHashAsync(finalPath, release.Sha256, cancellationToken).ConfigureAwait(false))
        {
            return finalPath;
        }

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
            await using var output = new FileStream(
                partialPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                128 * 1024,
                FileOptions.Asynchronous | FileOptions.SequentialScan);

            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[128 * 1024];
            long totalBytes = 0;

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

            if (totalBytes != release.AssetSize)
            {
                throw new InvalidDataException("Завантажений файл має неочікуваний розмір.");
            }

            var actualHash = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
            var expectedBytes = Convert.FromHexString(release.Sha256);
            var actualBytes = Convert.FromHexString(actualHash);
            if (!CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes))
            {
                throw new InvalidDataException("SHA-256 не збігся. Файл оновлення відхилено.");
            }

            File.Move(partialPath, finalPath, overwrite: true);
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
                // A partial download is harmless and will be replaced on the next attempt.
            }
            catch (UnauthorizedAccessException)
            {
                // A partial download is harmless and will be replaced on the next attempt.
            }

            throw;
        }
    }

    private static async Task<bool> FileHasExpectedHashAsync(
        string path,
        string expectedHash,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            128 * 1024,
            FileOptions.Asynchronous | FileOptions.SequentialScan);

        var actualHash = await SHA256.HashDataAsync(stream, cancellationToken)
            .ConfigureAwait(false);
        var expectedBytes = Convert.FromHexString(expectedHash);
        return CryptographicOperations.FixedTimeEquals(expectedBytes, actualHash);
    }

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
