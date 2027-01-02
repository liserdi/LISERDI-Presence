using Liserdi.Presence.App;
using Xunit;

namespace Liserdi.Presence.App.Tests;

public sealed class TwitchDropsFeedClientTests
{
    [Fact]
    public void ParseFeedShowsActiveCampaignAndClaimWindowSeparately()
    {
        const string json = """
            {
              "schemaVersion": 1,
              "updatedAtUtc": "2026-12-15T18:23:00Z",
              "checkedAtUtc": "2026-12-15T19:00:00Z",
              "campaigns": [
                {
                  "id": "badge-campaign",
                  "title": "Aion 2 Badge",
                  "campaignType": "subscription",
                  "region": "AION 2 Twitch category",
                  "description": "Subscription badge, not an in-game item.",
                  "startsAtUtc": null,
                  "endsAtUtc": "2026-12-19T07:58:00Z",
                  "claimUntilUtc": null,
                  "requiresPaidSubscription": true,
                  "isInGameReward": false,
                  "verifiedAtUtc": "2026-12-15T18:23:00Z",
                  "rewards": [
                    { "name": "AION 2 Twitch badge", "quantity": "×1", "watchMinutes": null }
                  ],
                  "sourceName": "DropScope",
                  "sourceUrl": "https://dropscope.games/game/aion-2",
                  "officialUrl": "https://www.twitch.tv/directory/category/aion-2"
                },
                {
                  "id": "daevasgiving",
                  "title": "Daevasgiving",
                  "campaignType": "watch",
                  "region": "Global",
                  "description": "Watch period ended; earned items can still be claimed.",
                  "startsAtUtc": "2026-11-25T14:00:00Z",
                  "endsAtUtc": "2026-12-10T07:59:00Z",
                  "claimUntilUtc": "2026-12-24T07:59:00Z",
                  "requiresPaidSubscription": false,
                  "isInGameReward": true,
                  "verifiedAtUtc": "2026-12-15T18:23:00Z",
                  "rewards": [
                    { "name": "Resurrection Spiritstone", "quantity": "×15", "watchMinutes": 30 }
                  ],
                  "sourceName": "Official Steam News",
                  "sourceUrl": "https://store.steampowered.com/news/app/3393110/view/675137971401261893",
                  "officialUrl": "https://aion2.plaync.com/en-us/twitchdrops/index"
                },
                {
                  "id": "expired-campaign",
                  "title": "Expired campaign",
                  "campaignType": "watch",
                  "region": "Global",
                  "description": "No longer available.",
                  "startsAtUtc": "2026-11-01T00:00:00Z",
                  "endsAtUtc": "2026-11-02T00:00:00Z",
                  "claimUntilUtc": "2026-11-03T00:00:00Z",
                  "requiresPaidSubscription": false,
                  "isInGameReward": true,
                  "verifiedAtUtc": "2026-11-01T00:00:00Z",
                  "rewards": [
                    { "name": "Old reward", "quantity": "×1", "watchMinutes": 30 }
                  ],
                  "sourceName": "Official Steam News",
                  "sourceUrl": "https://store.steampowered.com/news/",
                  "officialUrl": "https://aion2.plaync.com/en-us/twitchdrops/index"
                }
              ]
            }
            """;

        var feed = TwitchDropsFeedClient.ParseFeed(json);
        Assert.Equal(
            new DateTimeOffset(2026, 12, 15, 19, 0, 0, TimeSpan.Zero),
            feed.CheckedAtUtc);
        var now = new DateTimeOffset(2026, 12, 15, 18, 30, 0, TimeSpan.Zero);
        var visible = TwitchDropsFeedClient.GetVisibleCampaigns(feed, now);

        Assert.Equal(2, visible.Count);
        Assert.Equal("badge-campaign", visible[0].Id);
        Assert.Equal(TwitchDropCampaignStatus.Active, TwitchDropsFeedClient.GetStatus(visible[0], now));
        Assert.Equal("daevasgiving", visible[1].Id);
        Assert.Equal(TwitchDropCampaignStatus.Claiming, TwitchDropsFeedClient.GetStatus(visible[1], now));
    }

    [Fact]
    public void TwitchDropCardExposesPersistedSeenStateAndRaisesChangeNotification()
    {
        var now = new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);
        var campaign = new TwitchDropCampaign
        {
            Id = "daevasgiving",
            Title = "Daevasgiving",
            CampaignType = "watch",
            Region = "Global",
            Description = "Test campaign.",
            RequiresPaidSubscription = false,
            IsInGameReward = true,
            VerifiedAtUtc = now,
            Rewards = [new TwitchDropReward { Name = "Reward", Quantity = "×1", WatchMinutes = 30 }],
            SourceName = "DropScope",
            SourceUrl = "https://dropscope.games/game/aion-2",
            OfficialUrl = "https://aion2.plaync.com/en-us/twitchdrops/index"
        };

        var card = new TwitchDropCardViewModel(campaign, now, isSeen: true);
        Assert.True(card.IsSeen);

        var changedProperty = string.Empty;
        card.PropertyChanged += (_, eventArgs) => changedProperty = eventArgs.PropertyName ?? string.Empty;

        card.IsSeen = false;

        Assert.False(card.IsSeen);
        Assert.Equal(nameof(TwitchDropCardViewModel.IsSeen), changedProperty);
    }

    [Fact]
    public void ParseFeedIgnoresUnknownSourceHosts()
    {
        const string json = """
            {
              "schemaVersion": 1,
              "updatedAtUtc": "2026-12-15T18:23:00Z",
              "campaigns": [
                {
                  "id": "unknown-source",
                  "title": "Unknown source",
                  "campaignType": "watch",
                  "region": "Global",
                  "description": "Must be rejected.",
                  "startsAtUtc": null,
                  "endsAtUtc": "2027-01-01T00:00:00Z",
                  "claimUntilUtc": null,
                  "requiresPaidSubscription": false,
                  "isInGameReward": true,
                  "verifiedAtUtc": "2026-12-15T18:23:00Z",
                  "rewards": [
                    { "name": "Reward", "quantity": "×1", "watchMinutes": 60 }
                  ],
                  "sourceName": "Unknown",
                  "sourceUrl": "https://example.com/drops",
                  "officialUrl": "https://aion2.plaync.com/en-us/twitchdrops/index"
                }
              ]
            }
            """;

        var feed = TwitchDropsFeedClient.ParseFeed(json);
        Assert.Empty(feed.Campaigns!);
    }


    [Fact]
    public void ParseFeedAcceptsCanonicalSteamCommunityAnnouncementSource()
    {
        const string json = """
            {
              "schemaVersion": 1,
              "updatedAtUtc": "2027-01-02T08:00:00Z",
              "campaigns": [
                {
                  "id": "aion2-twitch-1852363463777124",
                  "title": "Holiday Twitch Drops",
                  "campaignType": "watch",
                  "region": "Global",
                  "description": "Official AION 2 Twitch Drops campaign.",
                  "startsAtUtc": "2026-12-30T17:00:00Z",
                  "endsAtUtc": "2027-01-06T07:59:00Z",
                  "claimUntilUtc": "2027-01-20T07:59:00Z",
                  "requiresPaidSubscription": false,
                  "isInGameReward": true,
                  "verifiedAtUtc": "2027-01-02T08:00:00Z",
                  "rewards": [
                    { "name": "Resurrection Spiritstone (Bound)", "quantity": "×15", "watchMinutes": 30 }
                  ],
                  "sourceName": "Steam · official AION 2 announcement",
                  "sourceUrl": "https://steamcommunity.com/games/3393110/announcements/detail/1852363463777124",
                  "officialUrl": "https://aion2.plaync.com/en-us/twitchdrops/index"
                }
              ]
            }
            """;

        var feed = TwitchDropsFeedClient.ParseFeed(json);

        var campaign = Assert.Single(feed.Campaigns!);
        Assert.Equal("aion2-twitch-1852363463777124", campaign.Id);
        Assert.Contains("steamcommunity.com", campaign.SourceUrl);
    }

    [Fact]
    public void SubscriptionCampaignCannotBeMarkedAsFreeInGameReward()
    {
        const string json = """
            {
              "schemaVersion": 1,
              "updatedAtUtc": "2026-12-15T18:23:00Z",
              "campaigns": [
                {
                  "id": "invalid-subscription",
                  "title": "Invalid subscription",
                  "campaignType": "subscription",
                  "region": "AION 2 category",
                  "description": "Invalid classification.",
                  "startsAtUtc": null,
                  "endsAtUtc": "2027-01-01T00:00:00Z",
                  "claimUntilUtc": null,
                  "requiresPaidSubscription": false,
                  "isInGameReward": true,
                  "verifiedAtUtc": "2026-12-15T18:23:00Z",
                  "rewards": [
                    { "name": "Badge", "quantity": "×1", "watchMinutes": null }
                  ],
                  "sourceName": "DropScope",
                  "sourceUrl": "https://dropscope.games/game/aion-2",
                  "officialUrl": "https://www.twitch.tv/directory/category/aion-2"
                }
              ]
            }
            """;

        var feed = TwitchDropsFeedClient.ParseFeed(json);
        Assert.Empty(feed.Campaigns!);
    }
    [Fact]
    public void ParseFeedShowsCurrentOfficialSeason2DropsAndClaimDeadline()
    {
        const string json = """
            {
              "schemaVersion": 1,
              "updatedAtUtc": "2026-12-28T00:00:00Z",
              "campaigns": [
                {
                  "id": "aion2-holidays-in-atreia-season2-2026",
                  "title": "Holidays in Atreia — Season 2 Twitch Drops",
                  "campaignType": "watch",
                  "region": "Global",
                  "description": "Watch AION 2 Twitch streams during Season 2.",
                  "startsAtUtc": "2026-12-16T17:00:00Z",
                  "endsAtUtc": "2027-01-06T07:59:00Z",
                  "claimUntilUtc": "2027-01-20T07:59:00Z",
                  "requiresPaidSubscription": false,
                  "isInGameReward": true,
                  "verifiedAtUtc": "2026-12-28T00:00:00Z",
                  "rewards": [
                    { "name": "Resurrection Spiritstone (Bound)", "quantity": "×15", "watchMinutes": 30 },
                    { "name": "Customization Voucher (Bound)", "quantity": "×3", "watchMinutes": 60 },
                    { "name": "Appearance Change Voucher (7 Days) (Bound)", "quantity": "×1", "watchMinutes": 120 },
                    { "name": "Soul Codex: Reset (Bound)", "quantity": "×6", "watchMinutes": 240 },
                    { "name": "Odyle Energy (Bound)", "quantity": "×8", "watchMinutes": 360 },
                    { "name": "Sync Stone (Bound)", "quantity": "×3", "watchMinutes": 480 },
                    { "name": "Frosty Snowman (Shoulder)", "quantity": "×1", "watchMinutes": 600 }
                  ],
                  "sourceName": "Steam · official AION 2 announcement",
                  "sourceUrl": "https://store.steampowered.com/news/app/3393110/view/675139239859455583",
                  "officialUrl": "https://aion2.plaync.com/en-us/twitchdrops/index"
                }
              ]
            }
            """;

        var feed = TwitchDropsFeedClient.ParseFeed(json);
        var now = new DateTimeOffset(2026, 12, 28, 2, 55, 0, TimeSpan.Zero);
        var visible = TwitchDropsFeedClient.GetVisibleCampaigns(feed, now);

        var campaign = Assert.Single(visible);
        Assert.Equal("aion2-holidays-in-atreia-season2-2026", campaign.Id);
        Assert.Equal(TwitchDropCampaignStatus.Active, TwitchDropsFeedClient.GetStatus(campaign, now));
        Assert.Equal(7, campaign.Rewards!.Count);
        Assert.Equal(600, campaign.Rewards[^1].WatchMinutes!.Value);
        Assert.Equal(
            new DateTimeOffset(2027, 1, 20, 7, 59, 0, TimeSpan.Zero),
            campaign.ClaimUntilUtc!.Value);
    }

}
