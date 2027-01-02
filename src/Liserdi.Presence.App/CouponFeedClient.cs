using System.IO;
using System.ComponentModel;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Liserdi.Presence.App.Tests")]

namespace Liserdi.Presence.App;

internal sealed class CouponFeedClient
{
    private const string FeedUrl =
        "https://raw.githubusercontent.com/liserdi/LISERDI-Presence-Releases/main/data/aion2-coupons.json";
    private const int MaximumFeedBytes = 512 * 1024;

    private static readonly HashSet<string> ApprovedSourceHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "lounge.plaync.com",
        "aion2.plaync.com",
        "store.steampowered.com"
    };

    private static readonly HttpClient HttpClient = CreateHttpClient();
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly string _cachePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LISERDI",
        "Presence",
        "aion2-coupons-cache.json");

    public async Task<CouponFeedResult> RefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, FeedUrl);
            request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };

            using var response = await HttpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            response.EnsureSuccessStatusCode();

            if (response.Content.Headers.ContentLength is long contentLength
                && contentLength > MaximumFeedBytes)
            {
                throw new InvalidOperationException("Coupon feed is too large.");
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            if (Encoding.UTF8.GetByteCount(json) > MaximumFeedBytes)
            {
                throw new InvalidOperationException("Coupon feed is too large.");
            }

            var feed = ParseFeed(json);
            await TrySaveCacheAsync(json, cancellationToken);
            return new CouponFeedResult(feed, IsFromCache: false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is HttpRequestException
                or TaskCanceledException
                or JsonException
                or InvalidOperationException
                or IOException)
        {
            var cachedFeed = await TryReadCacheAsync(cancellationToken);
            if (cachedFeed is not null)
            {
                return new CouponFeedResult(cachedFeed, IsFromCache: true);
            }

            throw new InvalidOperationException(
                "The coupon list could not be downloaded and no valid local copy exists.",
                exception);
        }
    }

    internal static CouponFeedDocument ParseFeed(string json)
    {
        var feed = JsonSerializer.Deserialize<CouponFeedDocument>(json, JsonOptions)
            ?? throw new InvalidOperationException("Coupon feed is empty.");

        if (feed.SchemaVersion != 1 || feed.UpdatedAtUtc == default || feed.Codes is null)
        {
            throw new InvalidOperationException("Coupon feed schema is invalid or unsupported.");
        }

        if (feed.UpdatedAtUtc > DateTimeOffset.UtcNow.AddDays(1)
            || (feed.CheckedAtUtc is DateTimeOffset checkedAt
                && checkedAt > DateTimeOffset.UtcNow.AddDays(1)))
        {
            throw new InvalidOperationException("Coupon feed timestamp is in the future.");
        }

        feed.Codes = feed.Codes
            .Where(IsValidEntry)
            .ToList();

        return feed;
    }

    internal static IReadOnlyList<CouponFeedEntry> GetConfirmedActiveCoupons(
        CouponFeedDocument feed,
        DateTimeOffset now)
    {
        return feed.Codes!
            .Where(coupon =>
                coupon.ConfirmedActive
                && string.Equals(coupon.Status, "active", StringComparison.OrdinalIgnoreCase)
                && (coupon.ExpiresAtUtc is null || coupon.ExpiresAtUtc > now))
            .OrderByDescending(coupon => coupon.VerifiedAtUtc)
            .ToArray();
    }

    private static bool IsValidEntry(CouponFeedEntry? coupon)
    {
        if (coupon is null
            || string.IsNullOrWhiteSpace(coupon.Code)
            || coupon.Code.Length is < 4 or > 48
            || coupon.Code.Any(character =>
                !(character is >= 'A' and <= 'Z'
                    or >= '0' and <= '9'
                    or '-'))
            || string.IsNullOrWhiteSpace(coupon.Title)
            || coupon.Title.Length > 120
            || string.IsNullOrWhiteSpace(coupon.Region)
            || coupon.Region.Length > 40
            || string.IsNullOrWhiteSpace(coupon.Status)
            || string.IsNullOrWhiteSpace(coupon.ExpiryLabel)
            || coupon.ExpiryLabel.Length > 120
            || coupon.VerifiedAtUtc is null
            || string.IsNullOrWhiteSpace(coupon.SourceName)
            || coupon.SourceName.Length > 100
            || string.IsNullOrWhiteSpace(coupon.SourceUrl)
            || coupon.Rewards is null
            || coupon.Rewards.Count is < 1 or > 30
            || coupon.Rewards.Any(reward =>
                string.IsNullOrWhiteSpace(reward) || reward.Length > 200))
        {
            return false;
        }

        return Uri.TryCreate(coupon.SourceUrl, UriKind.Absolute, out var sourceUri)
            && sourceUri.Scheme == Uri.UriSchemeHttps
            && ApprovedSourceHosts.Contains(sourceUri.Host);
    }

    private async Task TrySaveCacheAsync(string json, CancellationToken cancellationToken)
    {
        var temporaryPath = _cachePath + ".tmp";
        try
        {
            var directory = Path.GetDirectoryName(_cachePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await File.WriteAllTextAsync(temporaryPath, json, cancellationToken);
            File.Move(temporaryPath, _cachePath, overwrite: true);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            TryDeleteTemporaryFile(temporaryPath);
            // The live feed remains usable even if the optional offline cache cannot be saved.
        }
    }

    private async Task<CouponFeedDocument?> TryReadCacheAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (!File.Exists(_cachePath))
            {
                return null;
            }

            var json = await File.ReadAllTextAsync(_cachePath, cancellationToken);
            if (Encoding.UTF8.GetByteCount(json) > MaximumFeedBytes)
            {
                return null;
            }

            return ParseFeed(json);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is IOException
                or UnauthorizedAccessException
                or JsonException
                or InvalidOperationException)
        {
            return null;
        }
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(12)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("LISERDI-Presence/1.0");
        return client;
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
            // Best-effort cleanup only.
        }
        catch (UnauthorizedAccessException)
        {
            // Best-effort cleanup only.
        }
    }
}

internal sealed class CouponFeedDocument
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; }

    [JsonPropertyName("updatedAtUtc")]
    public DateTimeOffset UpdatedAtUtc { get; set; }

    [JsonPropertyName("checkedAtUtc")]
    public DateTimeOffset? CheckedAtUtc { get; set; }

    [JsonPropertyName("codes")]
    public List<CouponFeedEntry>? Codes { get; set; } = [];
}

internal sealed class CouponFeedEntry
{
    [JsonPropertyName("code")]
    public string Code { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("region")]
    public string Region { get; set; } = string.Empty;

    [JsonPropertyName("status")]
    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("confirmedActive")]
    public bool ConfirmedActive { get; set; }

    [JsonPropertyName("verifiedAtUtc")]
    public DateTimeOffset? VerifiedAtUtc { get; set; }

    [JsonPropertyName("expiresAtUtc")]
    public DateTimeOffset? ExpiresAtUtc { get; set; }

    [JsonPropertyName("expiryLabel")]
    public string ExpiryLabel { get; set; } = string.Empty;

    [JsonPropertyName("rewards")]
    public List<string>? Rewards { get; set; } = [];

    [JsonPropertyName("sourceName")]
    public string SourceName { get; set; } = string.Empty;

    [JsonPropertyName("sourceUrl")]
    public string SourceUrl { get; set; } = string.Empty;
}

internal sealed record CouponFeedResult(
    CouponFeedDocument Feed,
    bool IsFromCache);

public sealed class CouponCardViewModel : INotifyPropertyChanged
{
    private bool _isUsed;

    public CouponCardViewModel(
        string code,
        string title,
        string region,
        string expiryLabel,
        DateTimeOffset verifiedAtUtc,
        IReadOnlyList<string> rewards,
        string sourceName,
        string sourceUrl,
        bool isUsed = false)
    {
        Code = code;
        Title = title;
        Region = region;
        ExpiryLabel = expiryLabel;
        VerifiedAtUtc = verifiedAtUtc;
        Rewards = rewards;
        SourceName = sourceName;
        SourceUrl = sourceUrl;
        _isUsed = isUsed;
    }

    public string Code { get; }
    public string Title { get; }
    public string Region { get; }
    public string ExpiryLabel { get; }
    public DateTimeOffset VerifiedAtUtc { get; }
    public IReadOnlyList<string> Rewards { get; }
    public string SourceName { get; }
    public string SourceUrl { get; }

    public bool IsUsed
    {
        get => _isUsed;
        set
        {
            if (_isUsed == value)
            {
                return;
            }

            _isUsed = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsUsed)));
        }
    }

    public string MetadataText =>
        $"{Region} · Діє до: {ExpiryLabel} · Перевірено: {VerifiedAtUtc.ToLocalTime():dd.MM.yyyy}";

    public string RewardsText =>
        string.Join(Environment.NewLine, Rewards.Select(reward => $"• {reward}"));

    public event PropertyChangedEventHandler? PropertyChanged;
}
