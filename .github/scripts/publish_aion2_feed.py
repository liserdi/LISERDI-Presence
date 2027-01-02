#!/usr/bin/env python3
"""Publish a generated AION 2 JSON feed to the public releases repository."""
import argparse
import base64
import json
import os
import urllib.error
import urllib.parse
import urllib.request
from pathlib import Path

OWNER = "liserdi"
REPOSITORY = "LISERDI-Presence-Releases"
BRANCH = "main"
API_ROOT = "https://api.github.com"


def api_request(url, token, method="GET", payload=None):
    body = None if payload is None else json.dumps(payload, ensure_ascii=False).encode("utf-8")
    request = urllib.request.Request(
        url,
        data=body,
        method=method,
        headers={
            "Accept": "application/vnd.github+json",
            "Authorization": "Bearer " + token,
            "X-GitHub-Api-Version": "2022-11-28",
            "User-Agent": "LISERDI-AION2-FeedPublisher/1.0",
            **({"Content-Type": "application/json"} if body is not None else {}),
        },
    )
    try:
        with urllib.request.urlopen(request, timeout=30) as response:
            raw = response.read(2 * 1024 * 1024 + 1)
        if len(raw) > 2 * 1024 * 1024:
            raise ValueError("GitHub API response exceeded 2 MiB")
        return json.loads(raw.decode("utf-8")) if raw else {}
    except urllib.error.HTTPError as exc:
        details = exc.read(4096).decode("utf-8", errors="replace")
        if exc.code == 404:
            return None
        raise RuntimeError(f"GitHub API returned HTTP {exc.code}: {details}") from exc


def publish(local_path, destination_path, token):
    source = Path(local_path)
    if not source.is_file():
        raise FileNotFoundError(f"Generated feed not found: {source}")
    content = source.read_text(encoding="utf-8")
    parsed = json.loads(content)
    normalized = json.dumps(parsed, ensure_ascii=False, indent=2) + "\n"
    encoded = base64.b64encode(normalized.encode("utf-8")).decode("ascii")

    escaped_path = urllib.parse.quote(destination_path, safe="/")
    file_url = (
        f"{API_ROOT}/repos/{OWNER}/{REPOSITORY}/contents/{escaped_path}"
        f"?ref={urllib.parse.quote(BRANCH)}"
    )
    current = api_request(file_url, token)
    current_sha = current.get("sha") if current else None
    current_content = None
    if current and current.get("content"):
        current_content = base64.b64decode(current["content"]).decode("utf-8")
    if current_content == normalized:
        print(f"No feed changes: {destination_path}")
        return False

    payload = {
        "message": "Update AION 2 live feed: " + Path(destination_path).name,
        "content": encoded,
        "branch": BRANCH,
    }
    if current_sha:
        payload["sha"] = current_sha

    result = api_request(
        f"{API_ROOT}/repos/{OWNER}/{REPOSITORY}/contents/{escaped_path}",
        token,
        method="PUT",
        payload=payload,
    )
    commit_sha = result.get("commit", {}).get("sha", "unknown")
    print(f"Published {destination_path} ({commit_sha})")
    return True


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--file", required=True)
    parser.add_argument("--path", required=True)
    args = parser.parse_args()

    token = os.environ.get("PRESENCE_RELEASES_TOKEN", "").strip()
    if not token:
        raise SystemExit("PRESENCE_RELEASES_TOKEN secret is not configured.")

    publish(args.file, args.path, token)


if __name__ == "__main__":
    main()
