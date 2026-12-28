import json
import unittest

import scan_aion2_twitch_drops as scanner


class TwitchDropsScannerTests(unittest.TestCase):
    def test_extracts_current_twitch_drops_announcement_from_official_steam_api(self):
        payload = {
            "appnews": {
                "newsitems": [
                    {
                        "title": "Twitch Drops",
                        "url": "https://store.steampowered.com/news/app/3393110/view/675139239859455583",
                        "contents": (
                            "<p>Hello Daevas, with Season 2 you can earn in-game rewards "
                            "by watching participating AION 2 Twitch streams.</p>"
                            "<p>December 16, 2026 to January 5, 2027.</p>"
                        ),
                    },
                    {
                        "title": "December Patch Notes",
                        "url": "https://store.steampowered.com/news/app/3393110/view/other",
                        "contents": "General gameplay fixes and balance changes.",
                    },
                ]
            }
        }

        documents = scanner.parse_steam_api_documents(json.dumps(payload))

        self.assertEqual(1, len(documents))
        self.assertEqual("Twitch Drops", documents[0][0])
        self.assertTrue(documents[0][1].endswith("675139239859455583"))
        self.assertIn("AION 2 Twitch streams", documents[0][2])
        self.assertIn("January 5, 2027", documents[0][2])

    def test_ignores_unrelated_steam_announcements(self):
        payload = {
            "appnews": {
                "newsitems": [
                    {
                        "title": "December Patch Notes",
                        "url": "https://store.steampowered.com/news/app/3393110/view/other",
                        "contents": "General gameplay fixes and balance changes.",
                    }
                ]
            }
        }

        self.assertEqual([], scanner.parse_steam_api_documents(json.dumps(payload)))

    def test_rejects_invalid_steam_news_response(self):
        with self.assertRaises(ValueError):
            scanner.parse_steam_api_documents(json.dumps({"appnews": {"newsitems": "invalid"}}))


if __name__ == "__main__":
    unittest.main()
