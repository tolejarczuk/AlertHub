#!/usr/bin/env python3
"""Check a read-only Zabbix API token and see how many problems are in scope.

Usage:
    python3 scripts/check-zabbix-api.py
    python3 scripts/check-zabbix-api.py --url https://zabbix.example --token ...
    python3 scripts/check-zabbix-api.py --json

Reads ZABBIX_URL and ZABBIX_TOKEN from the environment, then from .env.
The token is never printed.
"""

import argparse
import json
import os
import re
import sys
import urllib.error
import urllib.request
from pathlib import Path

REQUIRED_TAGS = ("service", "env", "failure_class")


def read_dotenv(path):
    values = {}
    if not path.exists():
        return values
    for line in path.read_text().splitlines():
        line = line.strip()
        if not line or line.startswith("#") or "=" not in line:
            continue
        key, value = line.split("=", 1)
        values[key.strip()] = value.strip().strip('"').strip("'")
    return values


def call(url, token, method, params):
    body = json.dumps(
        {"jsonrpc": "2.0", "method": method, "params": params, "id": 1}
    ).encode()
    request = urllib.request.Request(
        f"{url.rstrip('/')}/api_jsonrpc.php",
        data=body,
        headers={
            "Content-Type": "application/json",
            "Authorization": f"Bearer {token}",
        },
        method="POST",
    )

    try:
        with urllib.request.urlopen(request, timeout=30) as response:
            payload = json.load(response)
    except urllib.error.HTTPError as error:
        print(
            f"HTTP {error.code} from {url}: {error.read().decode()[:300]}",
            file=sys.stderr,
        )
        sys.exit(1)
    except urllib.error.URLError as error:
        print(f"Cannot reach {url}: {error.reason}", file=sys.stderr)
        sys.exit(1)
    except json.JSONDecodeError:
        print(f"{url} did not return JSON", file=sys.stderr)
        sys.exit(1)

    if "error" in payload:
        error = payload["error"]
        print(
            f"Zabbix API error {error.get('code')}: {error.get('message')} "
            f"{error.get('data', '')}".strip(),
            file=sys.stderr,
        )
        sys.exit(1)

    return payload["result"]


def catalogue_services(path):
    if not path.exists():
        return set()
    return set(re.findall(r"^\s*-\s*key:\s*([a-z0-9-]+)", path.read_text(), re.MULTILINE))


def tags_of(problem):
    return {tag["tag"]: tag.get("value", "") for tag in problem.get("tags", [])}


def is_in_scope(tags):
    environment = tags.get("env") or tags.get("environment")
    return bool(tags.get("service") and environment and tags.get("failure_class"))


def missing_tags(tags):
    missing = []
    if not tags.get("service"):
        missing.append("service")
    if not (tags.get("env") or tags.get("environment")):
        missing.append("env")
    if not tags.get("failure_class"):
        missing.append("failure_class")
    return missing


def parse_value_map(text):
    values = {}
    for pair in text.split(","):
        if "=" in pair:
            key, value = pair.split("=", 1)
            values[key.strip().lower()] = value.strip()
    return values


def environment_from_host(host):
    name = (host or "").lower()
    for prefix, environment in (
        ("prod", "prod"),
        ("stag", "staging"),
        ("test", "test"),
        ("dev", "dev"),
    ):
        if name.startswith(prefix):
            return environment
    return ""


def apply_fallbacks(
    tags,
    host,
    service_fallback_tag,
    failure_class_fallback_tag,
    failure_class_map,
    environment_from_host_enabled,
    default_environment,
):
    if not tags.get("service") and service_fallback_tag and tags.get(service_fallback_tag):
        tags["service"] = tags[service_fallback_tag]

    if not (tags.get("env") or tags.get("environment")):
        environment = (
            environment_from_host(host) if environment_from_host_enabled else ""
        ) or default_environment
        if environment:
            tags["env"] = environment

    if (
        not tags.get("failure_class")
        and failure_class_fallback_tag
        and tags.get(failure_class_fallback_tag)
    ):
        value = tags[failure_class_fallback_tag]
        tags["failure_class"] = failure_class_map.get(value.lower(), value)

    return tags


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--url")
    parser.add_argument("--token")
    parser.add_argument("--json", action="store_true")
    parser.add_argument("--env-file", default=".env")
    parser.add_argument("--catalogue", default="config/services.yaml")
    parser.add_argument("--limit", type=int, default=1000)
    args = parser.parse_args()

    dotenv = read_dotenv(Path(args.env_file))
    url = args.url or os.environ.get("ZABBIX_URL") or dotenv.get("ZABBIX_URL")
    token = args.token or os.environ.get("ZABBIX_TOKEN") or dotenv.get("ZABBIX_TOKEN")

    if not url:
        print("ZABBIX_URL is not set (environment, .env or --url).", file=sys.stderr)
        sys.exit(2)
    if not token:
        print(
            "ZABBIX_TOKEN is empty. Paste the read-only API token in .env.",
            file=sys.stderr,
        )
        sys.exit(2)

    version = call(url, token, "apiinfo.version", {})
    problems = call(
        url,
        token,
        "problem.get",
        {
            "source": 0,
            "object": 0,
            "selectTags": "extend",
            "sortfield": ["eventid"],
            "sortorder": "ASC",
            "limit": args.limit,
        },
    )

    # problem.get does not return hosts; event.get does.
    event_ids = [problem["eventid"] for problem in problems if problem.get("eventid")]
    hosts_by_event = {}
    if event_ids:
        events = call(
            url,
            token,
            "event.get",
            {
                "eventids": event_ids,
                "selectHosts": ["hostid", "host", "name"],
                "output": ["eventid"],
            },
        )
        for event in events:
            hosts = event.get("hosts") or []
            hosts_by_event[event["eventid"]] = hosts[0].get("host") or hosts[0].get("name") if hosts else ""

    catalogue = catalogue_services(Path(args.catalogue))
    service_fallback_tag = (
        os.environ.get("ZABBIX_SERVICE_FALLBACK_TAG")
        or dotenv.get("ZABBIX_SERVICE_FALLBACK_TAG")
        or ""
    )
    failure_class_fallback_tag = (
        os.environ.get("ZABBIX_FAILURE_CLASS_FALLBACK_TAG")
        or dotenv.get("ZABBIX_FAILURE_CLASS_FALLBACK_TAG")
        or ""
    )
    failure_class_map = parse_value_map(
        os.environ.get("ZABBIX_FAILURE_CLASS_VALUE_MAP")
        or dotenv.get("ZABBIX_FAILURE_CLASS_VALUE_MAP")
        or ""
    )
    environment_from_host_enabled = (
        os.environ.get("ZABBIX_ENVIRONMENT_FROM_HOST")
        or dotenv.get("ZABBIX_ENVIRONMENT_FROM_HOST")
        or "false"
    ).lower() == "true"
    default_environment = (
        os.environ.get("ZABBIX_DEFAULT_ENVIRONMENT")
        or dotenv.get("ZABBIX_DEFAULT_ENVIRONMENT")
        or ""
    )

    rows = []
    for problem in problems:
        tags = tags_of(problem)
        host = hosts_by_event.get(problem.get("eventid"), "")
        apply_fallbacks(
            tags,
            host,
            service_fallback_tag,
            failure_class_fallback_tag,
            failure_class_map,
            environment_from_host_enabled,
            default_environment,
        )
        rows.append(
            {
                "event_id": problem.get("eventid"),
                "name": problem.get("name"),
                "host": host,
                "service": tags.get("service"),
                "environment": tags.get("env") or tags.get("environment"),
                "failure_class": tags.get("failure_class"),
                "tags": tags,
                "in_scope": is_in_scope(tags),
                "known_service": tags.get("service") in catalogue,
                "trigger_key": tags.get("trigger_key"),
            }
        )

    in_scope = [row for row in rows if row["in_scope"]]
    unknown = [row for row in in_scope if not row["known_service"]]
    summary = {
        "url": url,
        "version": version,
        "active_problems": len(rows),
        "in_scope": len(in_scope),
        "out_of_scope": len(rows) - len(in_scope),
        "unknown_services": sorted({row["service"] for row in unknown}),
        "catalogue_services": sorted(catalogue),
        "limit": args.limit,
        "truncated": len(rows) >= args.limit,
    }

    if args.json:
        print(json.dumps({"summary": summary, "problems": rows}, indent=2))
        return

    print(f"Zabbix {version} at {url}")
    print(f"Active trigger problems: {len(rows)}")
    print(f"In scope (service + env/environment + failure_class): {len(in_scope)}")
    print(f"Out of scope (missing a required tag): {len(rows) - len(in_scope)}")
    if (
        service_fallback_tag
        or failure_class_fallback_tag
        or environment_from_host_enabled
        or default_environment
    ):
        print(
            "Fallback mapping: "
            f"service<-{service_fallback_tag or '-'}, "
            f"failure_class<-{failure_class_fallback_tag or '-'}, "
            f"env from host={environment_from_host_enabled}, "
            f"default env={default_environment or '-'}"
        )
    if summary["truncated"]:
        print(f"Warning: the result reached the {args.limit}-problem limit.")
    if unknown:
        print(
            "Warning: unknown service key(s) on in-scope problems: "
            + ", ".join(summary["unknown_services"])
        )

    if not in_scope:
        print(
            "\nNothing is in scope yet. Add service, env and failure_class tags "
            "to the triggers you want Alert Hub to see."
        )
    else:
        print("\nEVENT ID  SERVICE       ENV     CLASS       HOST            NAME")
        for row in in_scope:
            service = row["service"] or "-"
            if not row["known_service"]:
                service += "?"
            print(
                f"{row['event_id']:<9} {service:<13} {row['environment'] or '-':<7} "
                f"{row['failure_class'] or '-':<11} {row['host'][:14]:<15} "
                f"{row['name'][:45]}"
            )
        if unknown:
            print("\n'?' marks a service key that is not in config/services.yaml.")

    out_of_scope = [row for row in rows if not row["in_scope"]]
    if out_of_scope:
        print(f"\nOut of scope (showing up to 10 of {len(out_of_scope)}):")
        for row in out_of_scope[:10]:
            missing = ", ".join(missing_tags(row["tags"]))
            print(
                f"{row['event_id']:>8}  {row['host'][:14]:<15} "
                f"{row['name'][:48]:<50} missing: {missing}"
            )
            if row["tags"]:
                print(f"          tags: {row['tags']}")


if __name__ == "__main__":
    main()
