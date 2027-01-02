#!/usr/bin/env python3
"""Discover and publish verified AION 2 Twitch Drops from official announcements."""
import hashlib
import html
import json
import os
import re
import urllib.request
from datetime import datetime, timedelta, timezone
from html.parser import HTMLParser
from pathlib import Path

FEED_URL = "https://raw.githubusercontent.com/liserdi/LISERDI-Presence-Releases/main/data/aion2-twitch-drops.json"
STEAM_NEWS_API_URL = (
    "https://api.steampowered.com/ISteamNews/GetNewsForApp/v2/"
    "?appid=3393110&count=100&maxlength=10000"
)
OFFICIAL_DROPS_URL = "https://aion2.plaync.com/en-us/twitchdrops/index"
SOURCES = [
    ("NCSOFT · official Twitch Drops page", OFFICIAL_DROPS_URL, "html", "official"),
    ("AION 2 · official Steam News API", STEAM_NEWS_API_URL, "steam-api", "official"),
    ("DropScope · independent tracker", "https://dropscope.games/game/aion-2", "html", "discovery"),
    ("TwitchDrops.app · independent tracker", "https://twitchdrops.app/game/aion-2", "html", "discovery"),
]
SPACE = re.compile(r"\s+")
DATE_TIME = re.compile(
    r"(?i)([A-Z][a-z]+\s+\d{1,2},\s+\d{4})"
    r"(?:\s+\([^)]+\))?\s+at\s+(\d{1,2}:\d{2})"
)
MONTH_DATE = re.compile(r"([A-Z][a-z]+\s+\d{1,2},\s+\d{4})")
TIME_VALUE = re.compile(r"(?i)^\s*(\d+(?:\.\d+)?)\s*(min|m|hr|h|hour|hours)\s*$")
QUANTITY_VALUE = re.compile(r"(?i)^(?:x|×)\s*(\d+)\s*$")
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


class TableRowsParser(HTMLParser):
    def __init__(self):
        super().__init__()
        self.rows = []
        self.current_row = None
        self.current_cell = None

    def handle_starttag(self, tag, attrs):
        tag = tag.lower()
        if tag == "tr":
            self.current_row = []
        elif tag in {"td", "th"} and self.current_row is not None:
            self.current_cell = []
        elif tag == "img" and self.current_cell is not None:
            alt = dict(attrs).get("alt", "").strip()
            if alt:
                self.current_cell.append(alt)

    def handle_data(self, data):
        if self.current_cell is not None:
            self.current_cell.append(data)

    def handle_endtag(self, tag):
        tag = tag.lower()
        if tag in {"td", "th"} and self.current_cell is not None:
            value = SPACE.sub(" ", html.unescape(" ".join(self.current_cell))).strip()
            self.current_row.append(value)
            self.current_cell = None
        elif tag == "tr" and self.current_row is not None:
            if self.current_row:
                self.rows.append(self.current_row)
            self.current_row = None


def clean(value):
    parser = Extractor()
    parser.feed(value or "")
    return SPACE.sub(" ", html.unescape(" ".join(parser.parts))).strip()


def normalize(value):
    value = COUNTDOWN.sub(" ", value)
    value = RELATIVE_UPDATE.sub(" ", value)
    return SPACE.sub(" ", value).strip()


def fetch(url):
    request = urllib.request.Request(
        url,
        headers={"User-Agent": "LISERDI-AION2-TwitchDropsMonitor/2.0"},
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
        title = item.get("title") or "AION 2 Twitch Drops"
        link = item.get("url") or source_url
        contents = item.get("contents") or ""
        text = clean(title + " " + contents)
        lowered = text.lower()
        if "twitch" in lowered and ("drop" in lowered or "campaign" in lowered or "badge" in lowered):
            documents.append({
                "title": title,
                "url": link,
                "text": text,
                "html": contents,
                "published_at": item.get("date"),
            })
    return documents


def parse_cet_datetime(date_text, time_text, timezone_label="CET"):
    tz = timezone(timedelta(hours=2 if timezone_label.upper() == "CEST" else 1))
    parsed = datetime.strptime(date_text + " " + time_text, "%B %d, %Y %H:%M")
    return parsed.replace(tzinfo=tz).astimezone(timezone.utc)


def parse_schedule(text):
    match = re.search(
        r"(?i)CET:\s*(?:\w+,\s*)?([A-Z][a-z]+\s+\d{1,2},\s+\d{4})"
        r"(?:\s+\([^)]+\))?\s+at\s+(\d{1,2}:\d{2})\s+to\s+"
        r"(?:\w+,\s*)?([A-Z][a-z]+\s+\d{1,2},\s+\d{4})"
        r"(?:\s+\([^)]+\))?\s+at\s+(\d{1,2}:\d{2})",
        text,
    )
    if not match:
        return None, None
    return (
        parse_cet_datetime(match.group(1), match.group(2)),
        parse_cet_datetime(match.group(3), match.group(4)),
    )


def parse_claim_deadline(text):
    matches = list(re.finditer(
        r"(?i)([A-Z][a-z]+\s+\d{1,2},\s+\d{4})"
        r"\s+at\s+(\d{1,2}:\d{2})\s+(CET|CEST)\b",
        text,
    ))
    if not matches:
        return None
    match = matches[-1]
    return parse_cet_datetime(match.group(1), match.group(2), match.group(3))


def parse_watch_minutes(value):
    match = TIME_VALUE.match(value or "")
    if not match:
        return None
    amount = float(match.group(1))
    unit = match.group(2).lower()
    return int(amount * (60 if unit in {"hr", "h", "hour", "hours"} else 1))


def extract_rewards(contents, fallback_text=""):
    parser = TableRowsParser()
    parser.feed(contents or "")
    rewards = []
    for row in parser.rows:
        if len(row) < 3:
            continue
        minutes = parse_watch_minutes(row[0])
        quantity_match = QUANTITY_VALUE.match(row[2])
        name = row[1].strip()
        if minutes is None or not quantity_match or not name:
            continue
        rewards.append({
            "name": name,
            "quantity": "×" + quantity_match.group(1),
            "watchMinutes": minutes,
        })
    if rewards:
        return rewards

    # Steam's bbcode-style announcement markup may flatten the reward table into
    # one uninterrupted text run (for example: 30 minReward (Bound)x151 hr...).
    # Parse the table's row boundaries from each successive watch-time marker.
    text = fallback_text or clean(contents)
    lowered = text.lower()
    table_start = lowered.find("watch time")
    if table_start >= 0:
        text = text[table_start + len("watch time"):]
    table_endings = [
        text.lower().find(marker)
        for marker in ("check out", "important note", "claim the twitch drops")
        if text.lower().find(marker) >= 0
    ]
    if table_endings:
        text = text[:min(table_endings)]

    watch_times = list(re.finditer(
        r"(?i)(30\s*(?:min|m)|1\s*hr|2\s*hr|4\s*hr|6\s*hr|8\s*hr|10\s*hr)",
        text,
    ))
    for index, time_match in enumerate(watch_times):
        segment_end = watch_times[index + 1].start() if index + 1 < len(watch_times) else len(text)
        segment = text[time_match.end():segment_end]
        quantity_match = re.search(r"(?i)(?:x|×)(\d+?)\s*$", segment)
        if not quantity_match:
            continue
        minutes = parse_watch_minutes(time_match.group(1))
        name = SPACE.sub(" ", segment[:quantity_match.start()]).strip(" |\t\r\n")
        if minutes is None or not name:
            continue
        rewards.append({
            "name": name,
            "quantity": "×" + quantity_match.group(1),
            "watchMinutes": minutes,
        })
    return rewards

def canonical_steam_url(value):
    if value.startswith("https://store.steampowered.com/"):
        return value
    match = re.search(r"/(\d+)(?:[/?#]|$)", value)
    if match:
        return (
            "https://steamcommunity.com/games/3393110/announcements/detail/"
            + match.group(1)
        )
    return value


def rewards_overlap(left, right):
    left_rewards = {
        (reward.get("watchMinutes"), SPACE.sub(" ", reward.get("name", "")).lower())
        for reward in left.get("rewards", [])
        if isinstance(reward, dict)
    }
    right_rewards = {
        (reward.get("watchMinutes"), SPACE.sub(" ", reward.get("name", "")).lower())
        for reward in right.get("rewards", [])
        if isinstance(reward, dict)
    }
    return len(left_rewards & right_rewards)


def same_campaign(left, right):
    return (
        left.get("campaignType") == right.get("campaignType") == "watch"
        and left.get("startsAtUtc") == right.get("startsAtUtc")
        and left.get("endsAtUtc") == right.get("endsAtUtc")
        and left.get("claimUntilUtc") == right.get("claimUntilUtc")
        and rewards_overlap(left, right) >= 4
    )


def campaign_from_document(document, now):
    starts_at, ends_at = parse_schedule(document["text"])
    claim_until = parse_claim_deadline(document["text"])
    rewards = extract_rewards(document["html"], document["text"])
    if starts_at is None or ends_at is None or claim_until is None or not rewards:
        return None

    canonical_url = canonical_steam_url(document["url"])
    url_match = re.search(r"/view/(\d+)", document["url"])
    numeric_ids = re.findall(r"/(\d+)(?:[/?#]|$)", document["url"])
    stable_id = (
        url_match.group(1) if url_match
        else numeric_ids[-1] if numeric_ids
        else hashlib.sha256(document["url"].encode("utf-8")).hexdigest()[:16]
    )
    title = document["title"].strip()
    title = re.sub(r"^\[Notice\]\s*", "", title, flags=re.IGNORECASE)
    if title.lower() == "twitch drops" and "season 2" in document["text"].lower():
        title = "Holidays in Atreia — Season 2 Twitch Drops"
    return {
        "id": "aion2-twitch-" + stable_id,
        "title": title[:120],
        "campaignType": "watch",
        "region": "Global",
        "description": (
            "Дивись Twitch-стрими AION 2 під час кампанії. "
            "Нагороди відкриваються за накопичений час перегляду; "
            "зароблені Drops потрібно забрати з інвентарю Twitch до вказаного дедлайну."
        ),
        "startsAtUtc": starts_at.isoformat().replace("+00:00", "Z"),
        "endsAtUtc": ends_at.isoformat().replace("+00:00", "Z"),
        "claimUntilUtc": claim_until.isoformat().replace("+00:00", "Z"),
        "requiresPaidSubscription": False,
        "isInGameReward": True,
        "verifiedAtUtc": now.isoformat().replace("+00:00", "Z"),
        "rewards": rewards,
        "sourceName": "Steam · офіційне оголошення AION 2",
        "sourceUrl": canonical_url,
        "officialUrl": OFFICIAL_DROPS_URL,
    }


def is_still_relevant(campaign, now):
    def parse(value):
        if not value:
            return None
        return datetime.fromisoformat(value.replace("Z", "+00:00"))
    ends = parse(campaign.get("endsAtUtc"))
    claim_until = parse(campaign.get("claimUntilUtc"))
    starts = parse(campaign.get("startsAtUtc"))
    if starts and starts > now:
        return True
    if ends and ends > now:
        return True
    if claim_until and claim_until > now:
        return True
    return ends is None and claim_until is None


def checked_at_for_feed(existing_feed, now):
    previous = existing_feed.get("checkedAtUtc")
    if previous:
        try:
            previous_time = datetime.fromisoformat(previous.replace("Z", "+00:00"))
            previous_bucket = previous_time.astimezone(timezone.utc).replace(
                minute=0, second=0, microsecond=0
            )
            current_bucket = now.astimezone(timezone.utc).replace(
                minute=0, second=0, microsecond=0
            )
            if previous_bucket == current_bucket:
                return previous
        except (TypeError, ValueError):
            pass
    return now.astimezone(timezone.utc).isoformat().replace("+00:00", "Z")


def build_feed(existing_feed, documents, now):
    # Keep one best record when Steam publishes the same reward track through
    # both the app news feed and the community announcement feed.
    existing_campaigns = [
        campaign for campaign in existing_feed.get("campaigns", [])
        if isinstance(campaign, dict)
        and campaign.get("id")
        and is_still_relevant(campaign, now)
    ]
    existing_campaigns.sort(
        key=lambda item: (
            len(item.get("rewards", [])),
            item.get("sourceUrl", "").startswith("https://store.steampowered.com/"),
            item.get("sourceUrl", "").startswith("https://steamcommunity.com/"),
        ),
        reverse=True,
    )

    campaigns = {}
    for campaign in existing_campaigns:
        if any(same_campaign(campaign, saved) for saved in campaigns.values()):
            continue
        campaigns[campaign["id"]] = campaign

    discovered = []
    for document in documents:
        campaign = campaign_from_document(document, now)
        if campaign is None:
            continue

        existing = campaigns.get(campaign["id"])
        if existing:
            comparable_old = dict(existing)
            comparable_new = dict(campaign)
            comparable_old.pop("verifiedAtUtc", None)
            comparable_new.pop("verifiedAtUtc", None)
            if comparable_old != comparable_new:
                campaigns[campaign["id"]] = campaign
                discovered.append(campaign["id"])
            continue

        duplicate_id = next((
            campaign_id for campaign_id, saved in campaigns.items()
            if same_campaign(campaign, saved)
        ), None)
        if duplicate_id is not None:
            del campaigns[duplicate_id]

        campaigns[campaign["id"]] = campaign
        discovered.append(campaign["id"])

    updated = {
        "schemaVersion": 1,
        "updatedAtUtc": existing_feed.get("updatedAtUtc", now.isoformat().replace("+00:00", "Z")),
        "checkedAtUtc": checked_at_for_feed(existing_feed, now),
        "campaigns": sorted(campaigns.values(), key=lambda item: (
            item.get("startsAtUtc") or "",
            item.get("id") or "",
        )),
    }
    old_comparable = {
        "schemaVersion": existing_feed.get("schemaVersion", 1),
        "campaigns": existing_feed.get("campaigns", []),
    }
    new_comparable = {
        "schemaVersion": updated["schemaVersion"],
        "campaigns": updated["campaigns"],
    }
    if old_comparable != new_comparable:
        updated["updatedAtUtc"] = now.isoformat().replace("+00:00", "Z")
    return updated, discovered

def main():
    now = datetime.now(timezone.utc)
    cache_bust = int(now.timestamp() * 1000)
    existing_feed = json.loads(fetch(FEED_URL + "?cache_bust=" + str(cache_bust)))
    sources = []
    errors = []
    documents = []

    for name, url, kind, source_type in SOURCES:
        try:
            raw = fetch(url)
            if kind == "steam-api":
                found = parse_steam_api_documents(raw, url)
                documents.extend(found)
                stable_text = normalize(" ".join(item["text"] for item in found))[:9000]
                if not found:
                    stable_text = "Steam News API responded; no Twitch Drops announcement found in latest 100 items."
            else:
                text = clean(raw)
                lowered = text.lower()
                relevant = "twitch" in lowered and (
                    "drop" in lowered or "campaign" in lowered or "badge" in lowered
                )
                if not relevant and source_type == "official":
                    stable_text = "Official AION 2 Twitch Drops page responded; campaign data may be rendered client-side."
                elif not relevant:
                    raise ValueError("No AION 2 Twitch Drops data found")
                else:
                    stable_text = normalize(text)[:9000]

            digest = hashlib.sha256((url + "\n" + stable_text).encode("utf-8")).hexdigest()[:16]
            sources.append({
                "name": name,
                "url": url,
                "sourceType": source_type,
                "status": "ok",
                "fingerprint": digest,
                "excerpt": stable_text[:2200],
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
                "excerpt": message,
            })

    feed, discovered = build_feed(existing_feed, documents, now)
    Path("twitch-drops-feed.json").write_text(
        json.dumps(feed, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8",
    )
    Path("twitch-drops-source-snapshot.json").write_text(json.dumps({
        "checkedAtUtc": now.isoformat().replace("+00:00", "Z"),
        "sources": sources,
        "errors": errors,
        "publishedCampaignIds": discovered,
    }, ensure_ascii=False, indent=2), encoding="utf-8")

    output = os.environ.get("GITHUB_OUTPUT")
    if output:
        with open(output, "a", encoding="utf-8") as handle:
            handle.write(f"source_error_count={len(errors)}\n")
            handle.write(f"campaign_count={len(discovered)}\n")

    print(json.dumps({
        "source_errors": errors,
        "checked_sources": len(sources),
        "published_campaign_ids": discovered,
        "total_visible_or_claimable_campaigns": len(feed["campaigns"]),
    }, ensure_ascii=False))


if __name__ == "__main__":
    main()
