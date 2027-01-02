#!/usr/bin/env python3
"""Discover official AION 2 coupons and rebuild the active client feed automatically."""
import base64
import html
import json
import os
import re
import urllib.request
import urllib.error
import xml.etree.ElementTree as ET
from datetime import datetime, timedelta, timezone
from email.utils import parsedate_to_datetime
from html.parser import HTMLParser
from pathlib import Path

FEED_URL = "https://raw.githubusercontent.com/liserdi/LISERDI-Presence-Releases/main/data/aion2-coupons.json"
STEAM_NEWS_API_URL = (
    "https://api.steampowered.com/ISteamNews/GetNewsForApp/v2/"
    "?appid=3393110&count=100&maxlength=0"
)
SOURCES = [
    ("PURPLE Lounge · AION2", "https://lounge.plaync.com/", "html", "official"),
    ("AION 2 Steam News API", STEAM_NEWS_API_URL, "steam-api", "official"),
    ("AION 2 Steam News RSS", "https://store.steampowered.com/feeds/news/app/3393110/?l=english", "xml", "official"),
    ("Aion2Classes · community code tracker", "https://aion2classes.com/codes", "active-html", "community-discovery"),
    ("Kinah Ledger · community code tracker", "https://kinahledger.com/guides/aion-2-codes", "active-html", "community-discovery"),
]
CODE_PATTERN = re.compile(
    r"(?i)(?:coupon\s*code|redeem\s+code|enter\s+the\s+code|code\s+in[- ]game)"
    r"[\s:：=|｜\-]{0,100}([A-Z0-9][A-Z0-9\-]{5,31})"
)
CODE_TOKEN_PATTERN = re.compile(r"\b[A-Z0-9][A-Z0-9-]{7,31}\b")
SPACE = re.compile(r"\s+")
MONTH_DATE = re.compile(r"([A-Z][a-z]+\s+\d{1,2},\s+\d{4})")
GENERIC_TOKENS = {"AION2", "AION", "GLOBAL", "COUPON", "NCSOFT", "STEAM", "ACTIVE", "REWARDS"}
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


def fetch(url):
    request = urllib.request.Request(
        url,
        headers={"User-Agent": "LISERDI-AION2-CouponMonitor/2.0"},
    )
    with urllib.request.urlopen(request, timeout=25) as response:
        raw = response.read(3 * 1024 * 1024 + 1)
    if len(raw) > 3 * 1024 * 1024:
        raise ValueError("Source exceeded 3 MiB")
    return raw.decode("utf-8", errors="replace")


def extract_official_code_matches(text):
    found = []
    for match in CODE_PATTERN.finditer(text):
        code = match.group(1).upper().rstrip("-")
        if code in GENERIC_TOKENS or not any(character.isalpha() for character in code):
            continue
        found.append((
            code,
            text[max(0, match.start() - 180):min(len(text), match.end() + 500)],
        ))
    return found


def parse_steam_api_documents(raw, source_url=STEAM_NEWS_API_URL):
    payload = json.loads(raw)
    items = payload.get("appnews", {}).get("newsitems", [])
    if not isinstance(items, list):
        raise ValueError("Steam News API response has no valid newsitems list")

    documents = []
    for item in items:
        if not isinstance(item, dict):
            continue
        title = item.get("title") or "AION 2 news"
        contents = item.get("contents") or ""
        link = item.get("url") or source_url
        documents.append({
            "source_name": "AION 2 Steam News API",
            "source_url": link,
            "title": title,
            "text": clean(title + " " + contents),
            "html": contents,
            "source_type": "official",
            "kind": "steam-api",
            "published_at": item.get("date"),
        })
    return documents


def parse_steam_rss_documents(raw, source_name, source_url):
    root = ET.fromstring(raw)
    documents = []
    for item in root.findall(".//item"):
        title = item.findtext("title") or "AION 2 news"
        link = item.findtext("link") or source_url
        content_parts = []
        for element in item.iter():
            local_name = element.tag.split("}")[-1].lower()
            if local_name in {"description", "encoded", "summary"} and element.text:
                content_parts.append(element.text)
        content = " ".join(content_parts)
        documents.append({
            "source_name": source_name,
            "source_url": link,
            "title": title,
            "text": clean(title + " " + content),
            "html": content,
            "source_type": "official",
            "kind": "xml",
            "published_at": None,
        })
    return documents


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
        found.append((
            code,
            section[max(0, match.start() - 140):min(len(section), match.end() + 300)],
        ))
    return found


def extract_coupon_rewards(raw_html, text):
    parser = TableRowsParser()
    parser.feed(raw_html or "")
    for index, row in enumerate(parser.rows):
        header = " ".join(row).lower()
        if not any(marker in header for marker in ("item name", "rewards", "reward")):
            continue
        rewards = []
        for reward_row in parser.rows[index + 1:]:
            if len(reward_row) < 2:
                continue
            name = reward_row[0].strip()
            quantity = reward_row[1].strip()
            if not name or not quantity or name.lower() in {"important notes", "how to redeem"}:
                break
            if re.fullmatch(r"\d+(?:\.\d+)?", quantity):
                quantity = "×" + quantity
            rewards.append(name + (" " + quantity if not quantity.startswith(("×", "x", "X")) else " " + quantity))
        if rewards:
            return rewards[:30]

    # Some official articles render their reward list as text rather than a table.
    reward_section = re.search(
        r"(?i)(?:rewards|coupon details)\s*[:：]?\s*(.{0,1800}?)(?:important notes|how to redeem|coupon period|$)",
        text,
    )
    if reward_section:
        matches = re.findall(
            r"([A-Z][A-Za-z0-9'’():,\- ]{2,90}?)\s+(?:x|×)\s*(\d{1,4})\b",
            reward_section.group(1),
        )
        if matches:
            return [name.strip() + " ×" + quantity for name, quantity in matches[:30]]
    return ["Нагороди наведені в офіційному оголошенні"]


def parse_expiry(text):
    lower = text.lower()
    markers = ["redeem period", "coupon period", "coupon validity", "valid until", "expires"]
    positions = [lower.find(marker) for marker in markers if lower.find(marker) >= 0]
    if not positions:
        return None, None

    start = min(positions)
    section = text[start:start + 900]
    dates = list(MONTH_DATE.finditer(section))
    if not dates:
        return None, None
    last_date = dates[-1].group(1)
    parsed_date = datetime.strptime(last_date, "%B %d, %Y").date()

    time_match = re.search(r"(?i)\b(\d{1,2}:\d{2})\s*(CET|CEST)\b", section)
    if time_match:
        offset = timedelta(hours=2 if time_match.group(2).upper() == "CEST" else 1)
        time_value = datetime.strptime(time_match.group(1), "%H:%M").time()
        expires = datetime.combine(parsed_date, time_value, tzinfo=timezone(offset)).astimezone(timezone.utc)
        expiry_label = expires.astimezone(timezone(offset)).strftime("%d.%m.%Y о %H:%M ") + time_match.group(2).upper()
        return expires.isoformat().replace("+00:00", "Z"), expiry_label

    if "maintenance" in section.lower():
        return None, "До техобслуговування " + parsed_date.strftime("%d.%m.%Y")
    return None, "До " + parsed_date.strftime("%d.%m.%Y")



def coupon_expired(item, now):
    expires_at = item.get("expiresAtUtc")
    if expires_at:
        expires = datetime.fromisoformat(expires_at.replace("Z", "+00:00"))
        return expires <= now

    # Some official notices specify expiration before maintenance on a date,
    # without providing the maintenance time. Hide the code from that date
    # rather than leaving it visible indefinitely.
    label = item.get("expiryLabel") or ""
    match = re.search(r"\b(\d{2})\.(\d{2})\.(\d{4})\b", label)
    if not match:
        return False

    day, month, year = (int(value) for value in match.groups())
    cutoff = datetime(year, month, day, tzinfo=timezone(timedelta(hours=1)))
    return cutoff.astimezone(timezone.utc) <= now


def build_coupon_entry(document, code, now):
    if document["kind"] != "steam-api":
        return None
    source_url = document["source_url"]
    if not source_url.startswith("https://store.steampowered.com/news/app/3393110/"):
        return None

    expires_at, expiry_label = parse_expiry(document["text"])
    published_at = document.get("published_at")
    if published_at:
        published = datetime.fromtimestamp(int(published_at), timezone.utc)
    else:
        published = None

    if not expiry_label:
        # Without an official validity boundary, keep the code as a review candidate.
        return None
    if coupon_expired({
        "expiresAtUtc": expires_at,
        "expiryLabel": expiry_label,
    }, now):
        return None
    if expires_at is None and published is not None and now - published > timedelta(days=45):
        return None

    text_lower = document["text"].lower()
    if "korea" in text_lower and "all servers" not in text_lower and "global" not in text_lower:
        return None

    return {
        "code": code,
        "title": document["title"][:120],
        "region": "Global",
        "status": "active",
        "confirmedActive": True,
        "verifiedAtUtc": now.isoformat().replace("+00:00", "Z"),
        "expiresAtUtc": expires_at,
        "expiryLabel": expiry_label or "Термін дії не вказано в оголошенні",
        "rewards": extract_coupon_rewards(document["html"], document["text"]),
        "sourceName": "Steam · офіційне оголошення AION 2",
        "sourceUrl": source_url,
    }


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
    original_codes = json.loads(json.dumps(existing_feed.get("codes", [])))
    codes = existing_feed.get("codes", [])
    by_code = {
        str(item.get("code", "")).upper(): item
        for item in codes if isinstance(item, dict) and item.get("code")
    }
    published_codes = []
    candidates = {}

    for document in documents:
        matches = (
            find_active_code_tokens(document["text"])
            if document["kind"] == "active-html"
            else extract_official_code_matches(document["text"])
        )
        for code, excerpt in matches:
            if code in by_code or code in GENERIC_TOKENS:
                continue
            entry = build_coupon_entry(document, code, now)
            if entry is not None:
                by_code[code] = entry
                published_codes.append(code)
            else:
                candidates.setdefault(code, {
                    "code": code,
                    "source_name": document["source_name"],
                    "source_url": document["source_url"],
                    "source_type": document["source_type"],
                    "excerpt": excerpt[:900],
                })

    for code, item in by_code.items():
        if coupon_expired(item, now):
            item["status"] = "expired"
            item["confirmedActive"] = False

    ordered_codes = sorted(by_code.values(), key=lambda item: (
        0 if item.get("confirmedActive") and item.get("status") == "active" else 1,
        str(item.get("code", "")),
    ))
    feed = {
        "schemaVersion": 1,
        "updatedAtUtc": existing_feed.get("updatedAtUtc", now.isoformat().replace("+00:00", "Z")),
        "checkedAtUtc": checked_at_for_feed(existing_feed, now),
        "codes": ordered_codes,
    }
    old_comparable = {
        "schemaVersion": existing_feed.get("schemaVersion", 1),
        "codes": original_codes,
    }
    new_comparable = {"schemaVersion": 1, "codes": ordered_codes}
    if old_comparable != new_comparable:
        feed["updatedAtUtc"] = now.isoformat().replace("+00:00", "Z")
    return feed, candidates, published_codes


def main():
    now = datetime.now(timezone.utc)
    cache_bust = int(now.timestamp() * 1000)
    existing_feed = json.loads(fetch(FEED_URL + "?cache_bust=" + str(cache_bust)))
    documents = []
    errors = []

    for name, url, kind, source_type in SOURCES:
        try:
            raw = fetch(url)
            if kind == "steam-api":
                documents.extend(parse_steam_api_documents(raw, url))
            elif kind == "xml":
                documents.extend(parse_steam_rss_documents(raw, name, url))
            elif kind == "active-html":
                documents.append({
                    "source_name": name,
                    "source_url": url,
                    "title": name,
                    "text": clean(raw),
                    "html": raw,
                    "source_type": source_type,
                    "kind": kind,
                    "published_at": None,
                })
            else:
                documents.append({
                    "source_name": name,
                    "source_url": url,
                    "title": name,
                    "text": clean(raw),
                    "html": raw,
                    "source_type": source_type,
                    "kind": kind,
                    "published_at": None,
                })
                links = sorted(set(re.findall(r"""href=["']([^"']*/feed/\d+[^"']*)["']""", raw)))
                for link in links[:30]:
                    if link.startswith("/"):
                        link = "https://lounge.plaync.com" + link
                    if not link.startswith("https://lounge.plaync.com/"):
                        continue
                    try:
                        page = fetch(link)
                        documents.append({
                            "source_name": name,
                            "source_url": link,
                            "title": name,
                            "text": clean(page),
                            "html": page,
                            "source_type": source_type,
                            "kind": "html",
                            "published_at": None,
                        })
                    except Exception:
                        pass
        except Exception as exc:
            errors.append(name + ": " + type(exc).__name__ + ": " + str(exc))

    feed, candidates, published_codes = build_feed(existing_feed, documents, now)
    Path("coupon-feed.json").write_text(
        json.dumps(feed, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8",
    )
    Path("coupon-candidates.json").write_text(json.dumps({
        "checkedAtUtc": now.isoformat().replace("+00:00", "Z"),
        "candidates": list(candidates.values()),
        "publishedCodes": published_codes,
        "errors": errors,
    }, ensure_ascii=False, indent=2), encoding="utf-8")

    output = os.environ.get("GITHUB_OUTPUT")
    if output:
        with open(output, "a", encoding="utf-8") as handle:
            handle.write(f"candidate_count={len(candidates)}\n")
            handle.write(f"source_error_count={len(errors)}\n")
            handle.write(f"published_code_count={len(published_codes)}\n")

    print(json.dumps({
        "published_codes": published_codes,
        "candidate_codes": sorted(candidates),
        "source_errors": errors,
        "active_codes": sum(
            bool(item.get("confirmedActive")) and item.get("status") == "active"
            for item in feed["codes"]
        ),
    }, ensure_ascii=False))


if __name__ == "__main__":
    main()
