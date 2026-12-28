#!/usr/bin/env python3
"""Monitor official AION 2 Twitch Drops announcements and independent discovery trackers."""
import hashlib
import html
import json
import os
import re
import urllib.request
from html.parser import HTMLParser
from pathlib import Path

STEAM_NEWS_API_URL = (
    "https://api.steampowered.com/ISteamNews/GetNewsForApp/v2/"
    "?appid=3393110&count=100&maxlength=10000"
)

SOURCES = [
    ("NCSOFT · official Twitch Drops page", "https://aion2.plaync.com/en-us/twitchdrops/index", "html", "official"),
    ("AION 2 · official Steam News API", STEAM_NEWS_API_URL, "steam-api", "official"),
    ("DropScope · independent tracker", "https://dropscope.games/game/aion-2", "html", "discovery"),
    ("TwitchDrops.app · independent tracker", "https://twitchdrops.app/game/aion-2", "html", "discovery"),
]

SPACE = re.compile(r"\s+")
COUNTDOWN = re.compile(r"\b\d+\s*(?:DAYS?|HOURS?|MIN(?:UTES?)?|SEC(?:ONDS?)?)\b", re.IGNORECASE)
RELATIVE_UPDATE = re.compile(r"\bupdated\s+(?:just now|\d+\s+(?:minutes?|hours?)\s+ago)\b", re.IGNORECASE)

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

def normalize(value):
    value = COUNTDOWN.sub(" ", value)
    value = RELATIVE_UPDATE.sub(" ", value)
    return SPACE.sub(" ", value).strip()

def fetch(url):
    request = urllib.request.Request(
        url,
        headers={"User-Agent": "LISERDI-AION2-TwitchDropsMonitor/1.0"}
    )
    with urllib.request.urlopen(request, timeout=25) as response:
        raw = response.read(4 * 1024 * 1024 + 1)
    if len(raw) > 4 * 1024 * 1024:
        raise ValueError("Source exceeded 4 MiB")
    return raw.decode("utf-8", errors="replace")

def parse_steam_api_documents(raw, source_url=STEAM_NEWS_API_URL):
    """Return official AION 2 Steam News items that describe Twitch Drops."""
    payload = json.loads(raw)
    items = payload.get("appnews", {}).get("newsitems", [])
    if not isinstance(items, list):
        raise ValueError("Steam News API response has no valid newsitems list")

    documents = []
    for item in items:
        if not isinstance(item, dict):
            continue

        title = item.get("title") or "AION 2 news"
        link = item.get("url") or source_url
        contents = item.get("contents") or ""
        text = clean(title + " " + contents)
        lowered = text.lower()

        if (
            "twitch" in lowered
            and ("drop" in lowered or "campaign" in lowered or "badge" in lowered)
        ):
            documents.append((title, link, text))

    return documents


def main():
    sources = []
    errors = []

    for name, url, kind, source_type in SOURCES:
        try:
            raw = fetch(url)
            documents = []

            if kind == "steam-api":
                documents.extend(parse_steam_api_documents(raw, url))
            else:
                text = clean(raw)
                lowered = text.lower()
                if (
                    "twitch" in lowered
                    and ("drop" in lowered or "campaign" in lowered or "badge" in lowered)
                ):
                    documents.append((name, url, text))

            if not documents:
                if source_type == "official" and kind == "html" and (
                    "aion 2" in raw.lower() or "aion2" in raw.lower()
                ):
                    documents.append((
                        name,
                        url,
                        "Official AION 2 Twitch Drops endpoint responded; campaign details may be rendered client-side."
                    ))
                else:
                    raise ValueError("No AION 2 Twitch Drops announcement or campaign data found")

            stable_text = normalize(" ".join(document[2] for document in documents))[:9000]
            digest = hashlib.sha256((url + "\n" + stable_text).encode("utf-8")).hexdigest()[:16]
            sources.append({
                "name": name,
                "url": url,
                "sourceType": source_type,
                "status": "ok",
                "fingerprint": digest,
                "excerpt": stable_text[:2200]
            })
        except Exception as exc:
            message = type(exc).__name__ + ": " + str(exc)
            errors.append(name + ": " + message)
            sources.append({
                "name": name,
                "url": url,
                "sourceType": source_type,
                "status": "error",
                "fingerprint": "",
                "excerpt": message
            })

    Path("twitch-drops-source-snapshot.json").write_text(json.dumps({
        "sources": sources,
        "errors": errors
    }, ensure_ascii=False, indent=2), encoding="utf-8")

    output = os.environ.get("GITHUB_OUTPUT")
    if output:
        with open(output, "a", encoding="utf-8") as handle:
            handle.write(f"source_error_count={len(errors)}\n")

    print(json.dumps({
        "source_errors": errors,
        "checked_sources": len(sources)
    }, ensure_ascii=False))

if __name__ == "__main__":
    main()
