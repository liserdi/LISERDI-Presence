#!/usr/bin/env python3
"""Discover possible new AION 2 coupon codes; community trackers are discovery-only."""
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
    ("PURPLE Lounge · AION2", "https://lounge.plaync.com/", "html", "official"),
    ("AION 2 Steam News", "https://store.steampowered.com/feeds/news/app/3393110/?l=english", "xml", "official"),
    ("Aion2Classes · community code tracker", "https://aion2classes.com/codes", "active-html", "community-discovery"),
    ("Kinah Ledger · community code tracker", "https://kinahledger.com/guides/aion-2-codes", "active-html", "community-discovery"),
]
CODE_PATTERN = re.compile(
    r"(?i)(?:coupon\s*code|redeem\s+code|enter\s+the\s+code|code\s+in[- ]game)"
    r"[\s:：=\-]{0,100}([A-Z0-9][A-Z0-9\-]{5,31})"
)
CODE_TOKEN_PATTERN = re.compile(r"\b[A-Z0-9][A-Z0-9-]{7,31}\b")
SPACE = re.compile(r"\s+")
ACTIVE_SECTION_MARKERS = (
    "active aion 2 codes and their rewards",
    "codes that work now",
    "working codes right now",
)
ACTIVE_SECTION_END_MARKERS = (
    "newly added and recently expired",
    "codes that have ended",
    "expired codes",
    "how to redeem",
)
GENERIC_TOKENS = {"AION2", "AION", "GLOBAL", "COUPON", "NCSOFT", "STEAM", "ACTIVE", "REWARDS"}

class Extractor(HTMLParser):
    def __init__(self):
        super().__init__()
        self.parts = []
        self.skip_depth = 0

    def handle_starttag(self, tag, attrs):
        if tag in {"script", "style", "noscript"}:
            self.skip_depth += 1

    def handle_endtag(self, tag):
        if tag in {"script", "style", "noscript"} and self.skip_depth:
            self.skip_depth -= 1

    def handle_data(self, data):
        if not self.skip_depth and data.strip():
            self.parts.append(data.strip())

def clean(value):
    parser = Extractor()
    parser.feed(value)
    return SPACE.sub(" ", html.unescape(" ".join(parser.parts))).strip()

def fetch(url):
    request = urllib.request.Request(url, headers={"User-Agent": "LISERDI-AION2-CouponMonitor/1.1"})
    with urllib.request.urlopen(request, timeout=25) as response:
        raw = response.read(3 * 1024 * 1024 + 1)
    if len(raw) > 3 * 1024 * 1024:
        raise ValueError("Source exceeded 3 MiB")
    return raw.decode("utf-8", errors="replace")

def find_active_code_tokens(text):
    lower = text.lower()
    starts = [lower.find(marker) for marker in ACTIVE_SECTION_MARKERS if lower.find(marker) >= 0]
    if not starts:
        return []

    start = min(starts)
    ends = [
        lower.find(marker, start + 1)
        for marker in ACTIVE_SECTION_END_MARKERS
        if lower.find(marker, start + 1) >= 0
    ]
    end = min(ends) if ends else len(text)
    section = text[start:end]

    found = []
    for match in CODE_TOKEN_PATTERN.finditer(section):
        code = match.group(0).upper()
        if code in GENERIC_TOKENS or not any(character.isalpha() for character in code):
            continue
        found.append((code, section[max(0, match.start()-140):min(len(section), match.end()+300)]))
    return found

def main():
    known_data = json.loads(fetch(FEED_URL))
    known = {str(item.get("code", "")).upper() for item in known_data.get("codes", [])}
    docs = []
    errors = []

    for name, url, kind, source_type in SOURCES:
        try:
            raw = fetch(url)
            if kind == "xml":
                root = ET.fromstring(raw)
                for item in root.findall(".//item"):
                    title = item.findtext("title") or "AION 2 news"
                    link = item.findtext("link") or url
                    desc = item.findtext("description") or ""
                    docs.append((name, link, clean(title + " " + desc), source_type, kind))
            else:
                docs.append((name, url, clean(raw), source_type, kind))
                if kind == "html":
                    links = sorted(set(re.findall(r"""href=["']([^"']*/feed/\d+[^"']*)["']""", raw)))
                    for link in links[:30]:
                        if link.startswith("/"):
                            link = "https://lounge.plaync.com" + link
                        if not link.startswith("https://lounge.plaync.com/"):
                            continue
                        try:
                            docs.append((name, link, clean(fetch(link)), source_type, kind))
                        except Exception:
                            pass
        except Exception as exc:
            errors.append(name + ": " + type(exc).__name__ + ": " + str(exc))

    candidates = {}
    for name, url, text, source_type, kind in docs:
        if kind == "active-html":
            matches = find_active_code_tokens(text)
        else:
            matches = [
                (
                    match.group(1).upper().rstrip("-"),
                    text[max(0, match.start()-180):min(len(text), match.end()+500)]
                )
                for match in CODE_PATTERN.finditer(text)
            ]

        for code, excerpt in matches:
            if code in known or code in GENERIC_TOKENS:
                continue
            candidates.setdefault(code, {
                "code": code,
                "source_name": name,
                "source_url": url,
                "source_type": source_type,
                "excerpt": excerpt[:900]
            })

    Path("coupon-candidates.json").write_text(json.dumps({
        "candidates": list(candidates.values()),
        "errors": errors
    }, ensure_ascii=False, indent=2), encoding="utf-8")

    output = os.environ.get("GITHUB_OUTPUT")
    if output:
        with open(output, "a", encoding="utf-8") as handle:
            handle.write(f"candidate_count={len(candidates)}\n")
            handle.write(f"source_error_count={len(errors)}\n")

    print(json.dumps({
        "candidate_codes": sorted(candidates),
        "source_errors": errors
    }, ensure_ascii=False))

if __name__ == "__main__":
    main()
