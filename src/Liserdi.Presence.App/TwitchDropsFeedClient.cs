using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

[assembly: InternalsVisibleTo("Liserdi.Presence.App.Tests")]

namespace Liserdi.Presence.App;

internal sealed class TwitchDropsFeedClient
{
    private const string FeedUrl =
        "https://raw.githubusercontent.com/liserdi/LISERDI-Presence-Releases/main/data/aion2-twitch-drops.json";
    private const int MaximumFeedBytes = 512 * 1024;

    private static readonly HashSet<string> ApprovedSourceHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "aion2.plaync.com",
        "store.steampowered.com",
        "steamcommunity.com",
        "dropscope.games",
        "twitchdrops.app"
    };

    private static readonly HashSet<string> ApprovedOfficialHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "aion2.plaync.com",
        "store.steampowered.com",
        "twitch.tv",
        "www.twitch.tv"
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
        "aion2-twitch-drops-cache.json");

    public async Task<TwitchDropsFeedResult> RefreshAsync(CancellationToken cancellationToken)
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
                throw new InvalidOperationException("Twitch Drops feed is too large.");
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            if (Encoding.UTF8.GetByteCount(json) > MaximumFeedBytes)
            {
                throw new InvalidOperationException("Twitch Drops feed is too large.");
            }

            var feed = ParseFeed(json);
            await TrySaveCacheAsync(json, cancellationToken);
            return new TwitchDropsFeedResult(feed, IsFromCache: false);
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
                return new TwitchDropsFeedResult(cachedFeed, IsFromCache: true);
            }

            throw new InvalidOperationException(
                "The Twitch Drops list could not be downloaded and no valid local copy exists.",
                exception);
        }
    }

    internal static TwitchDropsFeedDocument ParseFeed(string json)
    {
        var feed = JsonSerializer.Deserialize<TwitchDropsFeedDocument>(json, JsonOptions)
            ?? throw new InvalidOperationException("Twitch Drops feed is empty.");

        if (feed.SchemaVersion != 1
            || feed.UpdatedAtUtc == default
            || feed.Campaigns is null
            || feed.Campaigns.Count > 50)
        {
            throw new InvalidOperationException("Twitch Drops feed schema is invalid or unsupported.");
        }

        if (feed.UpdatedAtUtc > DateTimeOffset.UtcNow.AddDays(1)
            || (feed.CheckedAtUtc is DateTimeOffset checkedAt
                && checkedAt > DateTimeOffset.UtcNow.AddDays(1)))
        {
            throw new InvalidOperationException("Twitch Drops feed timestamp is in the future.");
        }

        feed.Campaigns = feed.Campaigns.Where(IsValidEntry).ToList();
        return feed;
    }

    internal static IReadOnlyList<TwitchDropCampaign> GetVisibleCampaigns(
        TwitchDropsFeedDocument feed,
        DateTimeOffset now)
    {
        return feed.Campaigns!
            .Select(campaign => new { Campaign = campaign, Status = GetStatus(campaign, now) })
            .Where(item => item.Status != TwitchDropCampaignStatus.Ended)
            .OrderBy(item => item.Status switch
            {
                TwitchDropCampaignStatus.Active => 0,
                TwitchDropCampaignStatus.Claiming => 1,
                TwitchDropCampaignStatus.Upcoming => 2,
                _ => 3
            })
            .ThenBy(item => item.Campaign.EndsAtUtc ?? DateTimeOffset.MaxValue)
            .Select(item => item.Campaign)
            .ToArray();
    }

    internal static TwitchDropCampaignStatus GetStatus(
        TwitchDropCampaign campaign,
        DateTimeOffset now)
    {
        if (campaign.StartsAtUtc is DateTimeOffset startsAt && startsAt > now)
        {
            return TwitchDropCampaignStatus.Upcoming;
        }

        if (campaign.EndsAtUtc is null || campaign.EndsAtUtc > now)
        {
            return TwitchDropCampaignStatus.Active;
        }

        if (campaign.ClaimUntilUtc is DateTimeOffset claimUntil && claimUntil > now)
        {
            return TwitchDropCampaignStatus.Claiming;
        }

        return TwitchDropCampaignStatus.Ended;
    }

    private static bool IsValidEntry(TwitchDropCampaign? campaign)
    {
        if (campaign is null
            || string.IsNullOrWhiteSpace(campaign.Id)
            || campaign.Id.Length > 80
            || campaign.Id.Any(character =>
                !(character is >= 'a' and <= 'z'
                    or >= 'A' and <= 'Z'
                    or >= '0' and <= '9'
                    or '-'))
            || string.IsNullOrWhiteSpace(campaign.Title)
            || campaign.Title.Length > 120
            || campaign.CampaignType is not ("watch" or "subscription")
            || string.IsNullOrWhiteSpace(campaign.Region)
            || campaign.Region.Length > 120
            || string.IsNullOrWhiteSpace(campaign.Description)
            || campaign.Description.Length > 700
            || campaign.VerifiedAtUtc is null
            || string.IsNullOrWhiteSpace(campaign.SourceName)
            || campaign.SourceName.Length > 120
            || string.IsNullOrWhiteSpace(campaign.SourceUrl)
            || string.IsNullOrWhiteSpace(campaign.OfficialUrl))
        {
            return false;
        }

        var rewards = campaign.Rewards;
        if (rewards is null
            || rewards.Count is < 1 or > 20
            || rewards.Any(reward =>
                reward is null
                || string.IsNullOrWhiteSpace(reward.Name)
                || reward.Name.Length > 160
                || (reward.Quantity?.Length ?? 0) > 40
                || reward.WatchMinutes is < 0 or > 100000))
        {
            return false;
        }

        if (campaign.StartsAtUtc is DateTimeOffset start
            && campaign.EndsAtUtc is DateTimeOffset end
            && end <= start)
        {
            return false;
        }

        if (campaign.ClaimUntilUtc is DateTimeOffset claimUntil
            && campaign.EndsAtUtc is DateTimeOffset endsAt
            && claimUntil <= endsAt)
        {
            return false;
        }

        if (campaign.CampaignType == "subscription"
            && (!campaign.RequiresPaidSubscription || campaign.IsInGameReward))
        {
            return false;
        }

        return IsAllowedHttpsUrl(campaign.SourceUrl, ApprovedSourceHosts)
            && IsAllowedHttpsUrl(campaign.OfficialUrl, ApprovedOfficialHosts);
    }

    private static bool IsAllowedHttpsUrl(string value, HashSet<string> approvedHosts)
    {
        return Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && string.IsNullOrEmpty(uri.UserInfo)
            && approvedHosts.Contains(uri.Host);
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

    private async Task<TwitchDropsFeedDocument?> TryReadCacheAsync(CancellationToken cancellationToken)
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
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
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

internal enum TwitchDropCampaignStatus
{
    Active,
    Upcoming,
    Claiming,
    Ended
}

internal sealed class TwitchDropsFeedDocument
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; }

    [JsonPropertyName("updatedAtUtc")]
    public DateTimeOffset UpdatedAtUtc { get; set; }

    [JsonPropertyName("checkedAtUtc")]
    public DateTimeOffset? CheckedAtUtc { get; set; }

    [JsonPropertyName("campaigns")]
    public List<TwitchDropCampaign>? Campaigns { get; set; } = [];
}

internal sealed class TwitchDropCampaign
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("campaignType")]
    public string CampaignType { get; set; } = string.Empty;

    [JsonPropertyName("region")]
    public string Region { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("startsAtUtc")]
    public DateTimeOffset? StartsAtUtc { get; set; }

    [JsonPropertyName("endsAtUtc")]
    public DateTimeOffset? EndsAtUtc { get; set; }

    [JsonPropertyName("claimUntilUtc")]
    public DateTimeOffset? ClaimUntilUtc { get; set; }

    [JsonPropertyName("requiresPaidSubscription")]
    public bool RequiresPaidSubscription { get; set; }

    [JsonPropertyName("isInGameReward")]
    public bool IsInGameReward { get; set; }

    [JsonPropertyName("verifiedAtUtc")]
    public DateTimeOffset? VerifiedAtUtc { get; set; }

    [JsonPropertyName("rewards")]
    public List<TwitchDropReward>? Rewards { get; set; } = [];

    [JsonPropertyName("sourceName")]
    public string SourceName { get; set; } = string.Empty;

    [JsonPropertyName("sourceUrl")]
    public string SourceUrl { get; set; } = string.Empty;

    [JsonPropertyName("officialUrl")]
    public string OfficialUrl { get; set; } = string.Empty;
}

internal sealed class TwitchDropReward
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("quantity")]
    public string? Quantity { get; set; }

    [JsonPropertyName("watchMinutes")]
    public int? WatchMinutes { get; set; }
}

internal sealed record TwitchDropsFeedResult(TwitchDropsFeedDocument Feed, bool IsFromCache);

internal sealed class TwitchDropCardViewModel : INotifyPropertyChanged
{
    private static readonly CultureInfo UkrainianCulture = CultureInfo.GetCultureInfo("uk-UA");
    private bool _isSeen;

    public TwitchDropCardViewModel(
        TwitchDropCampaign campaign,
        DateTimeOffset now,
        bool isSeen = false)
    {
        Id = campaign.Id;
        Title = campaign.Title;
        Description = campaign.Description;
        RegionText = "Регіон: " + campaign.Region;
        SourceName = campaign.SourceName;
        SourceUrl = campaign.SourceUrl;
        OfficialUrl = campaign.OfficialUrl;
        _isSeen = isSeen;

        var status = TwitchDropsFeedClient.GetStatus(campaign, now);
        StatusLabel = status switch
        {
            TwitchDropCampaignStatus.Active => "АКТИВНА КАМПАНІЯ",
            TwitchDropCampaignStatus.Upcoming => "СКОРО",
            TwitchDropCampaignStatus.Claiming => "МОЖНА ЗАБРАТИ НАГОРОДИ",
            _ => "ЗАВЕРШЕНО"
        };

        TypeLabel = campaign.RequiresPaidSubscription
            ? "ПЛАТНА ПІДПИСКА · БЕЙДЖ TWITCH"
            : campaign.IsInGameReward
                ? "ВНУТРІШНЬОІГРОВІ НАГОРОДИ"
                : "БЕЙДЖ TWITCH";

        ScheduleText = status switch
        {
            TwitchDropCampaignStatus.Upcoming when campaign.StartsAtUtc is DateTimeOffset startsAt =>
                "Початок: " + FormatDate(startsAt),
            TwitchDropCampaignStatus.Claiming when campaign.ClaimUntilUtc is DateTimeOffset claimUntil =>
                "Перегляд завершився · забрати до " + FormatDate(claimUntil),
            TwitchDropCampaignStatus.Active when campaign.EndsAtUtc is DateTimeOffset endsAt =>
                "Кампанія діє до " + FormatDate(endsAt),
            _ => "Дати кампанії уточнюються"
        };

        RewardsText = string.Join(
            Environment.NewLine,
            campaign.Rewards!.Select(FormatReward));
        VerifiedText = "Перевірено: " + campaign.VerifiedAtUtc!.Value.ToLocalTime()
            .ToString("dd.MM.yyyy HH:mm", UkrainianCulture);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Id { get; }
    public string Title { get; }
    public string Description { get; }
    public string RegionText { get; }
    public string StatusLabel { get; }
    public string TypeLabel { get; }
    public string ScheduleText { get; }
    public string RewardsText { get; }
    public string SourceName { get; }
    public string SourceUrl { get; }
    public string OfficialUrl { get; }
    public string VerifiedText { get; }

    public bool IsSeen
    {
        get => _isSeen;
        set
        {
            if (_isSeen == value)
            {
                return;
            }

            _isSeen = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSeen)));
        }
    }

    private static string FormatDate(DateTimeOffset value)
    {
        return value.ToLocalTime().ToString("dd.MM.yyyy HH:mm", UkrainianCulture);
    }

    private static string FormatReward(TwitchDropReward reward)
    {
        var watchTime = reward.WatchMinutes is int minutes
            ? FormatWatchTime(minutes) + " · "
            : string.Empty;
        var quantity = string.IsNullOrWhiteSpace(reward.Quantity) ? string.Empty : " " + reward.Quantity;
        return "• " + watchTime + reward.Name + quantity;
    }

    private static string FormatWatchTime(int minutes)
    {
        if (minutes < 60) return minutes + " хв";
        var hours = minutes / 60;
        var remainingMinutes = minutes % 60;
        return remainingMinutes == 0 ? hours + " год" : hours + " год " + remainingMinutes + " хв";
    }
}
