import json
import unittest
from datetime import datetime, timezone

import scan_aion2_coupons as scanner


class CouponScannerTests(unittest.TestCase):
    def test_builds_confirmed_coupon_from_official_steam_notice(self):
        contents = """
        <p>Redeem Period</p>
        <p>CET: Wednesday, December 16, 2026 after maintenance - Wednesday, March 3, 2027 before maintenance</p>
        <p>Coupon Code | NEWYEARCODE</p>
        <table>
          <tr><th>Rewards</th><th>Quantity</th></tr>
          <tr><td>Resurrection Spiritstone (Bound)</td><td>10</td></tr>
          <tr><td>Odyle Energy (Bound)</td><td>5</td></tr>
        </table>
        <p>Important Notes: Eligible on all servers.</p>
        """
        payload = {
            "appnews": {
                "newsitems": [{
                    "title": "[Notice] New Year Celebration Coupon",
                    "url": "https://store.steampowered.com/news/app/3393110/view/1234567890",
                    "date": 1798675200,
                    "contents": contents,
                }]
            }
        }
        documents = scanner.parse_steam_api_documents(json.dumps(payload))
        now = datetime(2027, 1, 2, 8, 0, tzinfo=timezone.utc)
        feed, candidates, published = scanner.build_feed(
            {"schemaVersion": 1, "updatedAtUtc": "2026-12-28T00:00:00Z", "codes": []},
            documents,
            now,
        )

        self.assertEqual(["NEWYEARCODE"], published)
        self.assertEqual({}, candidates)
        coupon = feed["codes"][0]
        self.assertEqual("Global", coupon["region"])
        self.assertTrue(coupon["confirmedActive"])
        self.assertEqual("До техобслуговування 03.03.2027", coupon["expiryLabel"])
        self.assertEqual(
            ["Resurrection Spiritstone (Bound) ×10", "Odyle Energy (Bound) ×5"],
            coupon["rewards"],
        )
        self.assertEqual("2027-01-02T08:00:00Z", feed["updatedAtUtc"])

    def test_does_not_auto_publish_community_discovery(self):
        document = {
            "source_name": "Community tracker",
            "source_url": "https://aion2classes.com/codes",
            "title": "Community tracker",
            "text": "Active AION 2 codes and their rewards: COMMUNITY123",
            "html": "",
            "source_type": "community-discovery",
            "kind": "active-html",
            "published_at": None,
        }
        now = datetime(2027, 1, 2, 8, 0, tzinfo=timezone.utc)
        feed, candidates, published = scanner.build_feed(
            {"schemaVersion": 1, "updatedAtUtc": "2026-12-28T00:00:00Z", "codes": []},
            [document],
            now,
        )

        self.assertEqual([], published)
        self.assertEqual(["COMMUNITY123"], list(candidates))
        self.assertEqual([], feed["codes"])

    def test_marks_known_expired_coupon_inactive(self):
        existing = {
            "schemaVersion": 1,
            "updatedAtUtc": "2026-12-28T00:00:00Z",
            "codes": [{
                "code": "OLDCODE123",
                "status": "active",
                "confirmedActive": True,
                "expiresAtUtc": "2026-12-31T00:00:00Z",
            }],
        }
        now = datetime(2027, 1, 2, 8, 0, tzinfo=timezone.utc)
        feed, _, _ = scanner.build_feed(existing, [], now)

        self.assertEqual("expired", feed["codes"][0]["status"])
        self.assertFalse(feed["codes"][0]["confirmedActive"])
        self.assertEqual("2027-01-02T08:00:00Z", feed["updatedAtUtc"])

    def test_extracts_pipe_delimited_steam_coupon_code(self):
        matches = scanner.extract_official_code_matches("Coupon Code | AION2WITHYOU")
        self.assertEqual(["AION2WITHYOU"], [code for code, _ in matches])


    def test_marks_coupon_expired_from_date_only_maintenance_label(self):
        existing = {
            "schemaVersion": 1,
            "updatedAtUtc": "2026-12-28T00:00:00Z",
            "codes": [{
                "code": "MAINTENANCECODE",
                "status": "active",
                "confirmedActive": True,
                "expiresAtUtc": None,
                "expiryLabel": "До техобслуговування 03.03.2027",
            }],
        }
        now = datetime(2027, 3, 2, 23, 30, tzinfo=timezone.utc)

        feed, _, _ = scanner.build_feed(existing, [], now)

        self.assertEqual("expired", feed["codes"][0]["status"])
        self.assertFalse(feed["codes"][0]["confirmedActive"])
        self.assertEqual("2027-03-02T23:30:00Z", feed["updatedAtUtc"])

    def test_does_not_publish_official_code_without_explicit_validity_boundary(self):
        document = {
            "source_name": "Steam",
            "source_url": "https://store.steampowered.com/news/app/3393110/view/1234567890",
            "title": "New AION 2 Coupon",
            "text": "New AION 2 Coupon Coupon Code | NOEXPIRY123",
            "html": "<p>Coupon Code | NOEXPIRY123</p>",
            "source_type": "official",
            "kind": "steam-api",
            "published_at": 1798675200,
        }
        now = datetime(2027, 1, 2, 8, 0, tzinfo=timezone.utc)

        feed, candidates, published = scanner.build_feed(
            {"schemaVersion": 1, "updatedAtUtc": "2026-12-28T00:00:00Z", "codes": []},
            [document],
            now,
        )

        self.assertEqual([], published)
        self.assertEqual(["NOEXPIRY123"], list(candidates))
        self.assertEqual([], feed["codes"])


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
