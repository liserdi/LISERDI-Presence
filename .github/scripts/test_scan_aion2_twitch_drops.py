import json
import unittest
from datetime import datetime, timezone

import scan_aion2_twitch_drops as scanner


class TwitchDropsScannerTests(unittest.TestCase):
    def test_parses_current_official_holiday_campaign_and_all_rewards(self):
        contents = """
        <p>Hello Daevas, we have prepared an extra set of Twitch Drops.</p>
        <p>CET: December 30, 2026 (Wed) at 18:00 to January 6, 2027 (Wed) at 08:59</p>
        <table>
          <tr><th>Watch Time</th><th>Reward</th><th>Qty</th></tr>
          <tr><td>30 min</td><td>Resurrection Spiritstone (Bound)</td><td>x15</td></tr>
          <tr><td>1 hr</td><td>Mysterious Pet Chest (Bound)</td><td>x10</td></tr>
          <tr><td>2 hr</td><td>Appearance Change Voucher (7 Days) (Bound)</td><td>x1</td></tr>
          <tr><td>4 hr</td><td>Soul Codex: Reset (Bound)</td><td>x6</td></tr>
          <tr><td>6 hr</td><td>Odyle Energy (Bound)</td><td>x6</td></tr>
          <tr><td>8 hr</td><td>Lower Abyss Rift Stone (Bound)</td><td>x3</td></tr>
          <tr><td>10 hr</td><td>Sync Stone (Bound)</td><td>x6</td></tr>
        </table>
        <p>Claim the Twitch Drops from your inventory before January 19, 2027 at 23:59 PST / January 20, 2027 at 08:59 CET.</p>
        """
        payload = {
            "appnews": {
                "newsitems": [{
                    "title": "Holiday Twitch Drops: December 30 to January 5 (PST)",
                    "url": "https://store.steampowered.com/news/app/3393110/view/478108116433504540",
                    "date": 1798665600,
                    "contents": contents,
                }, {
                    "title": "December Patch Notes",
                    "url": "https://store.steampowered.com/news/app/3393110/view/unrelated",
                    "contents": "General gameplay fixes.",
                }]
            }
        }

        documents = scanner.parse_steam_api_documents(json.dumps(payload))
        self.assertEqual(1, len(documents))
        now = datetime(2027, 1, 2, 8, 0, tzinfo=timezone.utc)
        campaign = scanner.campaign_from_document(documents[0], now)

        self.assertIsNotNone(campaign)
        self.assertEqual("aion2-twitch-478108116433504540", campaign["id"])
        self.assertEqual("Global", campaign["region"])
        self.assertEqual("2026-12-30T17:00:00Z", campaign["startsAtUtc"])
        self.assertEqual("2027-01-06T07:59:00Z", campaign["endsAtUtc"])
        self.assertEqual("2027-01-20T07:59:00Z", campaign["claimUntilUtc"])
        self.assertEqual(7, len(campaign["rewards"]))
        self.assertEqual(600, campaign["rewards"][-1]["watchMinutes"])
        self.assertEqual("Mysterious Pet Chest (Bound)", campaign["rewards"][1]["name"])

    def test_feed_preserves_claimable_campaign_and_removes_expired_campaign(self):
        existing = {
            "schemaVersion": 1,
            "updatedAtUtc": "2026-12-28T00:00:00Z",
            "campaigns": [
                {
                    "id": "old-expired",
                    "startsAtUtc": "2026-11-01T00:00:00Z",
                    "endsAtUtc": "2026-11-02T00:00:00Z",
                    "claimUntilUtc": "2026-12-24T07:59:00Z",
                },
                {
                    "id": "still-claimable",
                    "startsAtUtc": "2026-12-16T17:00:00Z",
                    "endsAtUtc": "2027-01-06T07:59:00Z",
                    "claimUntilUtc": "2027-01-20T07:59:00Z",
                },
            ],
        }
        now = datetime(2027, 1, 2, 8, 0, tzinfo=timezone.utc)
        feed, discovered = scanner.build_feed(existing, [], now)

        self.assertEqual(["still-claimable"], [item["id"] for item in feed["campaigns"]])
        self.assertEqual([], discovered)
        self.assertEqual("2027-01-02T08:00:00Z", feed["updatedAtUtc"])


    def test_extracts_rewards_from_flattened_steam_bbcode_table(self):
        text = (
            "Watch TimeRewardQty30 minResurrection Spiritstone (Bound)x15"
            "1 hrMysterious Pet Chest (Bound)x10"
            "2 hrAppearance Change Voucher (7 Days) (Bound)x1"
            "4 hrSoul Codex: Reset (Bound)x6"
            "6 hrOdyle Energy (Bound)x6"
            "8 hrLower Abyss Rift Stone (Bound)x3"
            "10 hrSync Stone (Bound)x6 Check out our Twitch Drops FAQ"
        )

        rewards = scanner.extract_rewards("", text)

        self.assertEqual(7, len(rewards))
        self.assertEqual(30, rewards[0]["watchMinutes"])
        self.assertEqual(60, rewards[1]["watchMinutes"])
        self.assertEqual("Mysterious Pet Chest (Bound)", rewards[1]["name"])
        self.assertEqual("Appearance Change Voucher (7 Days) (Bound)", rewards[2]["name"])
        self.assertEqual(600, rewards[-1]["watchMinutes"])
        self.assertEqual("×6", rewards[-1]["quantity"])


    def test_builds_campaign_from_real_steam_flattened_announcement_shape(self):
        document = {
            "title": "Holiday Twitch Drops: December 30 to January 5 (PST)",
            "url": "https://store.steampowered.com/news/app/3393110/view/478108116433504540",
            "text": (
                "Holiday Twitch Drops Hello Daevas CET: December 30, 2026 (Wed) at 18:00 "
                "to January 6, 2027 (Wed) at 08:59 Watch TimeRewardQty "
                "30 minResurrection Spiritstone (Bound)x15 "
                "1 hrMysterious Pet Chest (Bound)x10 "
                "2 hrAppearance Change Voucher (7 Days) (Bound)x1 "
                "4 hrSoul Codex: Reset (Bound)x6 "
                "6 hrOdyle Energy (Bound)x6 "
                "8 hrLower Abyss Rift Stone (Bound)x3 "
                "10 hrSync Stone (Bound)x6 Check out our Twitch Drops FAQ "
                "Claim the Twitch Drops from your inventory before January 19, 2027 "
                "at 23:59 PST / January 20, 2027 at 08:59 CET"
            ),
            "html": "",
        }
        now = datetime(2027, 1, 2, 8, 0, tzinfo=timezone.utc)

        campaign = scanner.campaign_from_document(document, now)

        self.assertIsNotNone(campaign)
        self.assertEqual("2026-12-30T17:00:00Z", campaign["startsAtUtc"])
        self.assertEqual("2027-01-06T07:59:00Z", campaign["endsAtUtc"])
        self.assertEqual("2027-01-20T07:59:00Z", campaign["claimUntilUtc"])
        self.assertEqual(7, len(campaign["rewards"]))
        self.assertEqual("Mysterious Pet Chest (Bound)", campaign["rewards"][1]["name"])


    def test_canonicalizes_official_steam_community_announcement_url(self):
        url = (
            "https://steamstore-a.akamaihd.net/news/externalpost/"
            "steam_community_announcements/1852363463777124"
        )
        self.assertEqual(
            "https://steamcommunity.com/games/3393110/announcements/detail/1852363463777124",
            scanner.canonical_steam_url(url),
        )

    def test_build_feed_deduplicates_same_campaign_from_steam_feeds(self):
        primary = {
            "id": "known-season-campaign",
            "title": "Holidays in Atreia — Season 2 Twitch Drops",
            "campaignType": "watch",
            "startsAtUtc": "2026-12-16T17:00:00Z",
            "endsAtUtc": "2027-01-06T07:59:00Z",
            "claimUntilUtc": "2027-01-20T07:59:00Z",
            "rewards": [
                {"name": "Resurrection Spiritstone (Bound)", "quantity": "×15", "watchMinutes": 30},
                {"name": "Customization Voucher (Bound)", "quantity": "×3", "watchMinutes": 60},
                {"name": "Appearance Change Voucher (7 Days) (Bound)", "quantity": "×1", "watchMinutes": 120},
                {"name": "Soul Codex: Reset (Bound)", "quantity": "×6", "watchMinutes": 240},
                {"name": "Odyle Energy (Bound)", "quantity": "×8", "watchMinutes": 360},
                {"name": "Sync Stone (Bound)", "quantity": "×3", "watchMinutes": 480},
                {"name": "Frosty Snowman (Shoulder)", "quantity": "×1", "watchMinutes": 600},
            ],
            "verifiedAtUtc": "2026-12-28T00:00:00Z",
            "sourceUrl": "https://store.steampowered.com/news/app/3393110/view/675139239859455583",
        }
        duplicate = {
            **primary,
            "id": "duplicate-externalpost",
            "title": "Twitch Drops",
            "rewards": primary["rewards"][1:],
            "sourceUrl": (
                "https://steamcommunity.com/games/3393110/announcements/detail/1852363463724707"
            ),
        }
        now = datetime(2027, 1, 2, 8, 0, tzinfo=timezone.utc)

        feed, discovered = scanner.build_feed(
            {
                "schemaVersion": 1,
                "updatedAtUtc": "2026-12-28T00:00:00Z",
                "campaigns": [primary, duplicate],
            },
            [],
            now,
        )

        self.assertEqual(["known-season-campaign"], [item["id"] for item in feed["campaigns"]])
        self.assertEqual([], discovered)


    def test_parses_short_30m_reward_threshold(self):
        text = "Watch TimeRewardQty30 mResurrection Spiritstone (Bound)x151 hrNext Reward (Bound)x1"
        rewards = scanner.extract_rewards("", text)

        self.assertEqual(2, len(rewards))
        self.assertEqual(30, rewards[0]["watchMinutes"])
        self.assertEqual("×15", rewards[0]["quantity"])
        self.assertEqual(60, rewards[1]["watchMinutes"])


    def test_checked_timestamp_advances_once_per_hour_without_changing_data_timestamp(self):
        existing = {
            "schemaVersion": 1,
            "updatedAtUtc": "2026-12-28T00:00:00Z",
            "checkedAtUtc": "2027-01-02T07:12:00Z",
            "codes": [],
        }
        within_same_hour = datetime(2027, 1, 2, 7, 50, tzinfo=timezone.utc)
        next_hour = datetime(2027, 1, 2, 8, 2, tzinfo=timezone.utc)

        same_hour_feed, _, _ = scanner.build_feed(existing, [], within_same_hour)
        next_hour_feed, _, _ = scanner.build_feed(existing, [], next_hour)

        self.assertEqual("2027-01-02T07:12:00Z", same_hour_feed["checkedAtUtc"])
        self.assertEqual("2027-01-02T08:02:00Z", next_hour_feed["checkedAtUtc"])
        self.assertEqual("2026-12-28T00:00:00Z", next_hour_feed["updatedAtUtc"])

    def test_rejects_invalid_steam_news_response(self):
        with self.assertRaises(ValueError):
            scanner.parse_steam_api_documents(json.dumps({"appnews": {"newsitems": "invalid"}}))


if __name__ == "__main__":
    unittest.main()
