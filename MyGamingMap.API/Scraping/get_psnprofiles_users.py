from __future__ import annotations

import argparse
import json
import random
import time
from datetime import datetime, timezone
from pathlib import Path
from typing import Iterable
from urllib.parse import unquote, urlsplit

from playwright.sync_api import BrowserContext, Page, sync_playwright

# In a command prompt, run the following command to start Chrome with remote debugging enabled:
# "C:\Program Files\Google\Chrome\Application\chrome.exe" --remote-debugging-port=9222 --user-data-dir="C:\temp\chrome-debug"
# Then run this script to open a new tab to scrape the top PSNProfiles users.
# Don't click any new links or open a new tab while the script is running

SCRIPT_DIR = Path(__file__).resolve().parent
DEFAULT_LIMIT = 6000
DEFAULT_OUTPUT = SCRIPT_DIR / "psn_top_6000.json"
MAX_PAGE_ATTEMPTS = 3

# Keep the exclusions used by the original scraper. PSNProfiles navigation links
# share the same root-relative URL shape as profile links, so these are filtered.
IGNORED_PREFIXES = (
    "login",
    "leaderboard",
    "account",
    "about",
    "guides",
    "trophies",
    "sessions",
    "games",
    "users",
)


def atomic_write_json(path: Path, value: object) -> None:
    """Write JSON atomically so an interruption cannot leave a truncated file."""
    path.parent.mkdir(parents=True, exist_ok=True)
    temporary_path = path.with_suffix(path.suffix + ".tmp")
    temporary_path.write_text(
        json.dumps(value, indent=2, ensure_ascii=False),
        encoding="utf-8",
    )
    temporary_path.replace(path)


def extract_usernames(hrefs: Iterable[str | None], existing: set[str]) -> list[str]:
    """Extract unique, root-level profile names while preserving page order."""
    page_users: list[str] = []

    for href in hrefs:
        if not href:
            continue

        path = unquote(urlsplit(href).path).strip("/")
        if not path or "/" in path or path.startswith("?"):
            continue
        if path.startswith(IGNORED_PREFIXES):
            continue
        if path in existing:
            continue

        existing.add(path)
        page_users.append(path)

    return page_users


def save_progress(
    progress_path: Path,
    limit: int,
    users: list[str],
    next_page: int,
) -> None:
    atomic_write_json(
        progress_path,
        {
            "limit": limit,
            "next_page": next_page,
            "users": users,
            "updated_at": datetime.now(timezone.utc).isoformat(),
        },
    )


def wait_for_cloudflare(page: Page) -> None:
    title = page.title().lower()

    if "attention required" in title or "blocked" in title:
        print("Cloudflare/block page detected; waiting 30 seconds before reload...")
        time.sleep(30)
        page.reload(wait_until="domcontentloaded", timeout=60000)
        title = page.title().lower()

    if "just a moment" in title:
        print("Cloudflare challenge detected; waiting for it to clear...")
        for _ in range(12):
            time.sleep(5)
            if "just a moment" not in page.title().lower():
                print("Cloudflare challenge passed.")
                return

        raise RuntimeError("Cloudflare challenge did not clear within 60 seconds.")

    if "attention required" in title or "blocked" in title:
        raise RuntimeError("PSNProfiles is still showing a blocked page after reload.")


def scrape_page(page: Page, page_number: int) -> list[str]:
    url = f"https://psnprofiles.com/leaderboard/all?page={page_number}"
    page.goto(url, wait_until="domcontentloaded", timeout=60000)

    # Preserve the original scraper's post-navigation delay and broad link
    # selection, but retrieve all hrefs in one browser call rather than making
    # one Playwright round-trip per anchor.
    time.sleep(2)
    wait_for_cloudflare(page)
    page.wait_for_selector("a[href^='/']", timeout=15000)
    hrefs = page.locator("a[href^='/']").evaluate_all(
        "elements => elements.map(element => element.getAttribute('href'))"
    )

    # De-duplication is performed by the caller against the accumulated set.
    return [href for href in hrefs if href]


def get_top_users(
    limit: int,
    *,
    initial_users: list[str] | None = None,
    start_page: int = 1,
    progress_path: Path | None = None,
) -> list[str]:
    users = list(dict.fromkeys(initial_users or []))[:limit]
    seen_users = set(users)
    current_page = start_page

    with sync_playwright() as playwright:
        browser = playwright.chromium.connect_over_cdp("http://127.0.0.1:9222")
        if not browser.contexts:
            raise RuntimeError(
                "No Chrome browser context found. Start Chrome with remote debugging on port 9222."
            )

        context: BrowserContext = browser.contexts[0]
        page = context.new_page()

        try:
            while len(users) < limit:
                print(
                    f"Scraping leaderboard page {current_page}... "
                    f"({len(users)}/{limit} usernames)"
                )

                hrefs: list[str] | None = None
                last_error: Exception | None = None

                for attempt in range(1, MAX_PAGE_ATTEMPTS + 1):
                    try:
                        hrefs = scrape_page(page, current_page)
                        break
                    except Exception as error:
                        last_error = error
                        print(
                            f"Page {current_page} attempt {attempt}/"
                            f"{MAX_PAGE_ATTEMPTS} failed: {error}"
                        )
                        try:
                            page.screenshot(
                                path=str(SCRIPT_DIR / f"failed_page_{current_page}.png"),
                                timeout=5000,
                            )
                        except Exception:
                            pass

                        if attempt < MAX_PAGE_ATTEMPTS:
                            delay = 5 * attempt
                            print(f"Retrying page {current_page} in {delay}s...")
                            time.sleep(delay)

                if hrefs is None:
                    raise RuntimeError(
                        f"Could not scrape leaderboard page {current_page} after "
                        f"{MAX_PAGE_ATTEMPTS} attempts. Progress has been preserved."
                    ) from last_error

                new_users = extract_usernames(hrefs, seen_users)
                if not new_users:
                    raise RuntimeError(
                        f"Leaderboard page {current_page} contained no new usernames. "
                        "Stopping rather than saving an incomplete top-user list. "
                        "Progress has been preserved."
                    )

                users.extend(new_users[: limit - len(users)])
                print(f"Found {len(new_users)} new usernames; total {len(users)}/{limit}.")

                if progress_path is not None:
                    save_progress(progress_path, limit, users, current_page + 1)

                if len(users) >= limit:
                    break

                current_page += 1
                delay = random.uniform(3, 5)
                print(f"Waiting {delay:.1f}s before the next page...")
                time.sleep(delay)
        finally:
            page.close()

    return users[:limit]


def load_progress(progress_path: Path, limit: int) -> tuple[list[str], int]:
    if not progress_path.exists():
        return [], 1

    saved = json.loads(progress_path.read_text(encoding="utf-8"))
    saved_limit = saved.get("limit")
    if saved_limit != limit:
        raise ValueError(
            f"Found progress for a {saved_limit}-user scrape, not {limit}. "
            "Use --restart to discard it and start again."
        )

    users = saved.get("users")
    next_page = saved.get("next_page")
    if not isinstance(users, list) or not all(isinstance(user, str) for user in users):
        raise ValueError(f"Progress file has an invalid users list: {progress_path}")
    if not isinstance(next_page, int) or next_page < 1:
        raise ValueError(f"Progress file has an invalid next_page: {progress_path}")

    return users, next_page


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(
        description="Collect the current top PSNProfiles leaderboard usernames."
    )
    parser.add_argument(
        "--limit",
        type=int,
        default=DEFAULT_LIMIT,
        help=f"Number of usernames to collect (default: {DEFAULT_LIMIT}).",
    )
    parser.add_argument(
        "--output",
        type=Path,
        default=DEFAULT_OUTPUT,
        help=f"Output JSON path (default: {DEFAULT_OUTPUT}).",
    )
    parser.add_argument(
        "--restart",
        action="store_true",
        help="Discard any saved progress and start at leaderboard page 1.",
    )
    return parser.parse_args()


def main() -> None:
    args = parse_args()
    if args.limit <= 0:
        raise ValueError("--limit must be greater than zero.")

    output_path = args.output.expanduser().resolve()
    progress_path = output_path.with_name(f"{output_path.stem}.progress.json")

    if args.restart and progress_path.exists():
        progress_path.unlink()
        print(f"Removed previous progress: {progress_path}")

    existing_users, start_page = load_progress(progress_path, args.limit)
    if existing_users:
        print(
            f"Resuming at leaderboard page {start_page} with "
            f"{len(existing_users)} previously collected usernames."
        )
    else:
        print(f"Starting a fresh scrape of the top {args.limit} PSNProfiles users.")

    usernames = get_top_users(
        args.limit,
        initial_users=existing_users,
        start_page=start_page,
        progress_path=progress_path,
    )

    if len(usernames) != args.limit:
        raise RuntimeError(
            f"Expected {args.limit} usernames but collected {len(usernames)}. "
            "The output file has not been replaced."
        )

    atomic_write_json(output_path, usernames)
    if progress_path.exists():
        progress_path.unlink()

    print(f"\nCollected {len(usernames)} unique usernames.")
    print(f"Saved to: {output_path}")


if __name__ == "__main__":
    main()
