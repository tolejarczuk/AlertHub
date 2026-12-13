#!/usr/bin/env python3
"""Replay recorded Zabbix-shaped events through the real ingest path.

The file may contain one event, an array of events, or an object with an
`events` array. By default the clock is set to now so a demo fallback does not
show an old "since" time; use --keep-clock to preserve the recorded clocks.
"""

import argparse
import copy
import datetime
import hashlib
import hmac
import json
import os
import sys
import time
import urllib.error
import urllib.request
import uuid


def load_events(path: str) -> list[dict]:
    with open(path, encoding="utf-8") as handle:
        data = json.load(handle)

    if isinstance(data, list):
        events = data
    elif isinstance(data, dict) and isinstance(data.get("events"), list):
        events = data["events"]
    elif isinstance(data, dict):
        events = [data]
    else:
        raise ValueError("The replay file must contain an event, an array, or an {events: []} object.")

    if not events or not all(isinstance(event, dict) for event in events):
        raise ValueError("The replay file contains no event objects.")
    return events


def post(url: str, secret: str, payload: dict) -> tuple[int, str]:
    body = json.dumps(payload, separators=(",", ":"))
    timestamp = datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
    signature = hmac.new(
        secret.encode(),
        (timestamp + "\n" + body).encode(),
        hashlib.sha256,
    ).hexdigest()

    request = urllib.request.Request(
        url,
        data=body.encode(),
        headers={
            "Content-Type": "application/json",
            "X-AlertHub-Timestamp": timestamp,
            "X-AlertHub-Signature": f"sha256={signature}",
        },
    )

    try:
        with urllib.request.urlopen(request) as response:
            return response.status, response.read().decode()
    except urllib.error.HTTPError as error:
        return error.code, error.read().decode()


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--file", required=True, help="Recorded event file.")
    parser.add_argument("--url", default=os.environ.get("ALERTHUB_URL", "http://localhost:8080"))
    parser.add_argument(
        "--secret",
        default=os.environ.get("ALERTHUB_HMAC_SECRET", "dev-hmac-secret-change-me"),
    )
    parser.add_argument("--repeat", type=int, default=1, help="Repeat the file N times.")
    parser.add_argument(
        "--vary-id",
        action="store_true",
        help="Append -r<repeat>-<index> to the event ID so each replay is a distinct source event.",
    )
    parser.add_argument("--interval", type=float, default=0.2, help="Seconds between requests.")
    parser.add_argument(
        "--keep-clock",
        action="store_true",
        help="Keep the recorded clock instead of setting it to now.",
    )
    args = parser.parse_args()

    if args.repeat < 1:
        parser.error("--repeat must be at least 1")

    events = load_events(args.file)
    ingest_url = f"{args.url.rstrip('/')}/api/v1/ingest/zabbix"
    failures = 0
    sent = 0

    for repeat in range(args.repeat):
        for index, event in enumerate(events):
            payload = copy.deepcopy(event)
            base_id = payload.get("event_id") or f"replay-{uuid.uuid4().hex[:8]}"
            payload["event_id"] = f"{base_id}-r{repeat}-{index}" if args.vary_id else base_id
            if not args.keep_clock:
                payload["clock"] = int(time.time())

            status, body = post(ingest_url, args.secret, payload)
            sent += 1
            print(f"{status} {payload['event_id']} {body}")

            if status not in (200, 202):
                failures += 1
            if args.interval > 0:
                time.sleep(args.interval)

    print(f"replayed {sent} event(s); {failures} failure(s)", file=sys.stderr)
    return 1 if failures else 0


if __name__ == "__main__":
    raise SystemExit(main())
