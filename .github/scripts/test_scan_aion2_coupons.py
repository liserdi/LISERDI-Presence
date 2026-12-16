import json
import unittest

import scan_aion2_coupons as scanner


class CouponScannerTests(unittest.TestCase):
    def test_extracts_pipe_delimited_steam_coupon_code(self):
        text = "2026 Holiday Coupon Code | AION2WITHYOU"
        matches = scanner.extract_official_code_matches(text)
        self.assertEqual(["AION2WITHYOU"], [code for code, _ in matches])

    def test_extracts_coupon_code_from_html_table(self):
        text = scanner.clean(
            "<table><tr><td>Coupon Code</td><td>AION2WITHYOU</td></tr></table>"
        )
        matches = scanner.extract_official_code_matches(text)
        self.assertEqual(["AION2WITHYOU"], [code for code, _ in matches])

    def test_reads_full_content_from_steam_news_api(self):
        payload = {
            "appnews": {
                "newsitems": [{
                    "title": "[Notice] 2026 Holiday & New Year Celebration Coupon",
                    "url": "https://store.steampowered.com/news/app/3393110/view/670636273800579324",
                    "contents": "<table><tr><td>Coupon Code</td><td>AION2WITHYOU</td></tr></table>",
                }]
            }
        }
        documents = scanner.parse_steam_api_documents(json.dumps(payload))
        self.assertEqual(1, len(documents))
        self.assertEqual("official", documents[0][3])
        matches = scanner.extract_official_code_matches(documents[0][2])
        self.assertEqual(["AION2WITHYOU"], [code for code, _ in matches])


if __name__ == "__main__":
    unittest.main()
