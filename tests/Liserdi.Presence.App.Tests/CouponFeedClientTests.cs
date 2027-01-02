using Liserdi.Presence.App;
using Xunit;

namespace Liserdi.Presence.App.Tests;

public sealed class CouponFeedClientTests
{
    [Fact]
    public void ParseFeedReturnsOnlyConfirmedActiveCoupons()
    {
        const string json = """
            {
              "schemaVersion": 1,
              "updatedAtUtc": "2026-12-15T00:00:00Z",
              "checkedAtUtc": "2026-12-15T01:00:00Z",
              "codes": [
                {
                  "code": "VALIDCODE",
                  "title": "Confirmed",
                  "region": "Global",
                  "status": "active",
                  "confirmedActive": true,
                  "verifiedAtUtc": "2026-12-14T12:00:00Z",
                  "expiresAtUtc": "2027-03-03T07:00:00Z",
                  "expiryLabel": "03.03.2027",
                  "rewards": ["Reward ×1"],
                  "sourceName": "Official notice",
                  "sourceUrl": "https://store.steampowered.com/news/"
                },
                {
                  "code": "UNVERIFIED",
                  "title": "Not confirmed",
                  "region": "Global",
                  "status": "active",
                  "confirmedActive": false,
                  "verifiedAtUtc": "2026-12-14T12:00:00Z",
                  "expiresAtUtc": null,
                  "expiryLabel": "Unknown",
                  "rewards": ["Reward ×1"],
                  "sourceName": "Official notice",
                  "sourceUrl": "https://lounge.plaync.com/"
                },
                {
                  "code": "EXPIREDCODE",
                  "title": "Expired",
                  "region": "Global",
                  "status": "active",
                  "confirmedActive": true,
                  "verifiedAtUtc": "2026-12-14T12:00:00Z",
                  "expiresAtUtc": "2026-12-14T23:00:00Z",
                  "expiryLabel": "14.12.2026",
                  "rewards": ["Reward ×1"],
                  "sourceName": "Official notice",
                  "sourceUrl": "https://lounge.plaync.com/"
                }
              ]
            }
            """;

        var feed = CouponFeedClient.ParseFeed(json);
        Assert.Equal(
            new DateTimeOffset(2026, 12, 15, 1, 0, 0, TimeSpan.Zero),
            feed.CheckedAtUtc);
        var active = CouponFeedClient.GetConfirmedActiveCoupons(
            feed,
            new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero));

        var coupon = Assert.Single(active);
        Assert.Equal("VALIDCODE", coupon.Code);
    }

    [Fact]
    public void ParseFeedRejectsNonHttpsOrUnknownSourceHosts()
    {
        const string json = """
            {
              "schemaVersion": 1,
              "updatedAtUtc": "2026-12-15T00:00:00Z",
              "codes": [
                {
                  "code": "BADURLCODE",
                  "title": "Bad source",
                  "region": "Global",
                  "status": "active",
                  "confirmedActive": true,
                  "verifiedAtUtc": "2026-12-14T12:00:00Z",
                  "expiresAtUtc": null,
                  "expiryLabel": "Unknown",
                  "rewards": ["Reward ×1"],
                  "sourceName": "Unknown site",
                  "sourceUrl": "https://example.com/coupons"
                }
              ]
            }
            """;

        var feed = CouponFeedClient.ParseFeed(json);
        Assert.Empty(CouponFeedClient.GetConfirmedActiveCoupons(
            feed,
            new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void ParseFeedRejectsUnsupportedSchemaVersion()
    {
        const string json = """
            {
              "schemaVersion": 99,
              "updatedAtUtc": "2026-12-15T00:00:00Z",
              "codes": []
            }
            """;

        Assert.Throws<InvalidOperationException>(() => CouponFeedClient.ParseFeed(json));
    }
}
