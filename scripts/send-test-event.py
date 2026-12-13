#!/usr/bin/env python3
"""Send a signed Zabbix-shaped event to the Alert Hub ingest API.

This is the manual test/demo tool. It exercises the real ingest path:
HMAC validation, idempotent source-event storage, the outbox and the worker.
"""

import argparse
import datetime
import hashlib
import hmac
import json
import os
import sys
import urllib.error
import urllib.request
import uuid


def parse_tag(value: str) -> tuple[str, str]:
    key, separator, tag_value = value.partition("=")
    if not separator or not key.strip():
        raise argparse.ArgumentTypeError("tags must use KEY=VALUE")
    return key.strip(), tag_value.strip()


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--url", default=os.environ.get("ALERTHUB_URL", "http://localhost:8080"))
    parser.add_argument(
        "--secret",
        default=os.environ.get("ALERTHUB_HMAC_SECRET", "dev-hmac-secret-change-me"),
    )
    parser.add_argument("--event-id", default=f"test-{uuid.uuid4().hex[:12]}")
    parser.add_argument("--event-type", choices=["problem", "recovery"], default="problem")
    parser.add_argument("--event-name", default="No MQTT messages received")
    parser.add_argument("--host", default="prod-ingress-01")
    parser.add_argument("--service", default="portal")
    parser.add_argument("--component", default="ingress")
    parser.add_argument("--environment", default="prod")
    parser.add_argument("--failure-class", default="data_flow")
    parser.add_argument("--trigger-key", default="portal.ingress.mqtt.no_messages")
    parser.add_argument(
        "--evidence",
        default="No MQTT messages for 6 min (threshold 3 min)",
    )
    parser.add_argument("--severity", default="High")
    parser.add_argument("--zabbix-url", default="https://status.yamabikorobots.net/")
    parser.add_argument("--tag", action="append", type=parse_tag, default=[])
    args = parser.parse_args()

    tags = {
        "service": args.service,
        "env": args.environment,
        "failure_class": args.failure_class,
    }
    if args.component:
        tags["component"] = args.component
    tags.update(dict(args.tag))

    payload = {
        "event_id": args.event_id,
        "event_type": args.event_type,
        "event_name": args.event_name,
        "host": args.host,
        "severity": args.severity,
        "clock": int(datetime.datetime.now(datetime.timezone.utc).timestamp()),
        "tags": tags,
        "trigger_key": args.trigger_key,
        "evidence_summary": args.evidence,
        "zabbix_url": args.zabbix_url,
    }
    body = json.dumps(payload, separators=(",", ":"))
    timestamp = datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
    signature = hmac.new(
        args.secret.encode(),
        (timestamp + "\n" + body).encode(),
        hashlib.sha256,
    ).hexdigest()

    request = urllib.request.Request(
        f"{args.url.rstrip('/')}/api/v1/ingest/zabbix",
        data=body.encode(),
        headers={
            "Content-Type": "application/json",
            "X-AlertHub-Timestamp": timestamp,
            "X-AlertHub-Signature": f"sha256={signature}",
        },
    )

    try:
        with urllib.request.urlopen(request) as response:
            print(f"{response.status} {response.read().decode()}")
            return 0
    except urllib.error.HTTPError as error:
        print(f"{error.code} {error.read().decode()}", file=sys.stderr)
        return 1
    except urllib.error.URLError as error:
        print(f"Could not reach {args.url}: {error.reason}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
