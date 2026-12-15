#!/usr/bin/env python3
"""Discover possible new coupons in official AION 2 sources; never auto-publish."""
import html
import json
import os
import re
import urllib.request
import xml.etree.ElementTree as ET
from html.parser import HTMLParser
from pathlib import Path

FEED_URL = "https://raw.githubusercontent.com/liserdi/LISERDI-Presence-Releases/main/data/aion2-coupons.json"
SOURCES = [
    ("PURPLE Lounge · AION2", "https://lounge.plaync.com/", "html"),
    ("AION 2 Steam News", "https://store.steampowered.com/feeds/news/app/3393110/?l=english", "xml"),
]
CODE_PATTERN = re.compile(
    r"(?i)(?:coupon\\s*code|redeem\\s+code|enter\\s+the\\s+code|code\\s+in[- ]game)"
    r"[\\s:：=\\-]{0,100}([A-Z0-9][A-Z0-9\\-]{5,31})"
)
SPACE = re.compile(r"\\s+")

class Extractor(HTMLParser):
    def __init__(self):
        super().__init__()
        self.parts = []
    def handle_data(self, data):
        if data.strip():
            self.parts.append(data.strip())

def clean(value):
    parser = Extractor()
    parser.feed(value)
    return SPACE.sub(" ", html.unescape(" ".join(parser.parts))).strip()

def fetch(url):
    request = urllib.request.Request(url, headers={"User-Agent": "LISERDI-AION2-CouponMonitor/1.0"})
    with urllib.request.urlopen(request, timeout=25) as response:
        raw = response.read(3 * 1024 * 1024 + 1)
    if len(raw) > 3 * 1024 * 1024:
        raise ValueError("Source exceeded 3 MiB")
    return raw.decode("utf-8", errors="replace")

def main():
    known_data = json.loads(fetch(FEED_URL))
    known = {str(item.get("code", "")).upper() for item in known_data.get("codes", [])}
    docs = []
    errors = []
    for name, url, kind in SOURCES:
        try:
            raw = fetch(url)
            if kind == "xml":
                root = ET.fromstring(raw)
                for item in root.findall(".//item"):
                    title = item.findtext("title") or "AION 2 news"
                    link = item.findtext("link") or url
                    desc = item.findtext("description") or ""
                    docs.append((name, link, clean(title + " " + desc)))
            else:
                docs.append((name, url, clean(raw)))
                links = sorted(set(re.findall(r"""href=["']([^"']*/feed/\\d+[^"']*)["']""", raw)))
                for link in links[:30]:
                    if link.startswith("/"):
                        link = "https://lounge.plaync.com" + link
                    if not link.startswith("https://lounge.plaync.com/"):
                        continue
                    try:
                        docs.append((name, link, clean(fetch(link))))
                    except Exception:
                        pass
        except Exception as exc:
            errors.append(f"{name}: {type(exc).__name__}: {exc}")

    candidates = {}
    for name, url, text in docs:
        for match in CODE_PATTERN.finditer(text):
            code = match.group(1).upper().rstrip("-")
            if code in known or code in {"AION2", "AION", "GLOBAL", "COUPON"}:
                continue
            candidates.setdefault(code, {
                "code": code, "source_name": name, "source_url": url,
                "excerpt": text[max(0, match.start()-180):min(len(text), match.end()+500)]
            })

    Path("coupon-candidates.json").write_text(json.dumps({
        "candidates": list(candidates.values()), "errors": errors
    }, ensure_ascii=False, indent=2), encoding="utf-8")
    output = os.environ.get("GITHUB_OUTPUT")
    if output:
        with open(output, "a", encoding="utf-8") as handle:
            handle.write(f"candidate_count={len(candidates)}\\n")
            handle.write(f"source_error_count={len(errors)}\\n")
    print(json.dumps({"candidate_codes": sorted(candidates), "source_errors": errors}, ensure_ascii=False))

if __name__ == "__main__":
    main()
