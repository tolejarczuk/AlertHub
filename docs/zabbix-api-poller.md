# Zabbix API poller

The webhook is push: Zabbix calls Alert Hub when a trigger changes. This poller is
pull: Alert Hub asks Zabbix for the same events. It covers the case the Sprint 2
design called out as FR-01/FR-02 - an event that happened while Alert Hub was
down, or a webhook that was never configured - and it is the path that uses a
read-only Zabbix API token.

Both transports feed the same canonical ingest path, so they share one incident,
one fingerprint and one card.

## What it reads

Every poll (default 60 s) the worker:

1. Calls `event.get` for trigger **recovery** events created since the previous
   poll (minus a 60 s overlap). Recoveries are processed first so a recovery can
   never overtake its problem in the outbox.
2. Calls `problem.get` for all **unresolved trigger problems**. On the first poll
   this includes problems that started before Alert Hub was running; afterwards
   only new problem event ids are ingested.

Both calls use `selectTags: extend`. `problem.get` in Zabbix 8.0 does not
return hosts, so the poller makes one additional `event.get` call for the active
problem ids with `selectHosts: [hostid, host, name]`; the host is part of the
fingerprint. Only read methods are used. The token does not need write access.

On the first poll the worker reads every unresolved tagged problem, so it can
create a burst of incidents and cards for problems that were already open. That
is deliberate reconciliation, not a replay bug; after the first poll only new
problem ids are ingested. Run `scripts/check-zabbix-api.py` first to see the
size of that burst.

## Required tags

Only events that end up with all three tags are ingested (directly or through the
fallback map below):

| Tag | Meaning |
|---|---|
| `service` | A key from `config/services.yaml`, e.g. `portal` |
| `env` (or `environment`) | `prod`, `staging`, `test` or `dev` |
| `failure_class` | `data_flow`, `availability`, `capacity`, `security`, `backup`, `certificate`, `delivery` or `info` |

Everything else is counted as `untagged` and skipped. The poller deliberately does
not guess a service from a host name: a wrong owner or first action is worse than
no incident. Add the tags to the trigger (or to a template) to bring it in scope.

Zabbix-suppressed problems (maintenance or manual suppression) are skipped. If
the suppression is lifted while the problem is still active, the next poll
ingests it.

`trigger_key` is optional. Without it the poller uses the trigger id
(`objectid`), which is stable across the problem and recovery events. The webhook
should use `{EVENT.OBJECTID}` for the same reason when the trigger has no
`trigger_key` tag.

## Mapping an existing tag scheme

Rewriting every Zabbix trigger is not always realistic. The poller can derive
the three canonical tags from existing tags when you configure an explicit
fallback. The fallback is empty/off by default: without it, only the canonical
tags are accepted.

```dotenv
ZABBIX_SERVICE_FALLBACK_TAG=target
ZABBIX_FAILURE_CLASS_FALLBACK_TAG=scope
ZABBIX_FAILURE_CLASS_VALUE_MAP=performance=capacity
ZABBIX_ENVIRONMENT_FROM_HOST=true
# ZABBIX_DEFAULT_ENVIRONMENT=prod
```

| Fallback | Effect |
|---|---|
| `SERVICE_FALLBACK_TAG` | If `service` is absent, copy the named tag's value to `service` |
| `FAILURE_CLASS_FALLBACK_TAG` | If `failure_class` is absent, map the named tag's value |
| `FAILURE_CLASS_VALUE_MAP` | `from=to` pairs, comma-separated; unmapped values pass through and fail validation with a clear warning |
| `ENVIRONMENT_FROM_HOST` | `prod*`, `staging*`/`stag*`, `test*`, `dev*` map to the environment |
| `DEFAULT_ENVIRONMENT` | Used when the host has no recognised prefix |

This is an explicit configuration, not a hidden guess. It is recorded as a
deviation from the "trigger carries the three tags" contract in
`docs/implementation.md`; the live instance needed it because its triggers use
`target`/`scope`/`class`.

## Configuration

```dotenv
ZABBIX_POLL_ENABLED=true
ZABBIX_URL=https://status.yamabikorobots.net
ZABBIX_TOKEN=<read-only API token>
ZABBIX_POLL_INTERVAL_SECONDS=60
ZABBIX_INITIAL_LOOKBACK_SECONDS=3600
ZABBIX_SERVICE_FALLBACK_TAG=          # optional, e.g. target
ZABBIX_FAILURE_CLASS_FALLBACK_TAG=    # optional, e.g. scope
ZABBIX_FAILURE_CLASS_VALUE_MAP=       # optional, e.g. performance=capacity
ZABBIX_ENVIRONMENT_FROM_HOST=false
ZABBIX_DEFAULT_ENVIRONMENT=
```

`docker-compose.yml` maps these to `AlertHub__Zabbix__*` for the backend
services. Apply them with:

```bash
docker compose up -d api worker
```

If polling is enabled with an empty URL or token, startup fails with a
configuration error instead of running a poller that silently does nothing.
`ZABBIX_TOKEN` belongs in `.env` (gitignored), never in `appsettings.json`.

Before enabling the poller, check the token and the tag coverage:

```bash
python3 scripts/check-zabbix-api.py
```

It reads `ZABBIX_URL` and `ZABBIX_TOKEN` from the environment or `.env`, calls
`apiinfo.version` and `problem.get`, and prints the active problems split into
in-scope and untagged, with unknown service keys marked. `--json` gives the same
data for a script. It never prints the token.

Optional settings in `AlertHub:Zabbix`:

| Setting | Default | Meaning |
|---|---|---|
| `PollIntervalSeconds` | 60 | Seconds between polls; minimum 10 |
| `InitialLookbackSeconds` | 3600 | Recovery history read on the first poll and after a restart |
| `OverlapSeconds` | 60 | Overlap between two recovery windows |
| `TimeoutSeconds` | 30 | HTTP timeout per API call |
| `MaxEventsPerPoll` | 500 | API result cap; a full page logs a warning |

## Creating the token

1. Create a dedicated Zabbix user (for example `alerthub-api`) with a read-only
   role. The role needs read access to monitoring/problems and API access to
   `problem.get` and `event.get`.
2. In **Users -> API tokens**, create a token for that user and set an expiry.
   Copy it once; Zabbix does not show it again.
3. Put it in `.env` as `ZABBIX_TOKEN` and restart the worker.

The token inherits the user's host-group permissions. If it cannot see a host,
its problems will not be returned - the same visibility rule as the web UI.

## Logs and verification

The worker logs one summary per poll when something changed:

```text
Zabbix poll: 3 active problems, 1 recoveries; 1 accepted, 3 duplicate, 0 conflict, 2 untagged, 0 invalid.
```

- `accepted` - a new source event was stored.
- `duplicate` - the event (or its twin from the webhook) was already known.
- `untagged` - no `service`/`env`/`failure_class`, skipped.
- `invalid` - a required tag had an unusable value; the warning names the event.
- `conflict` - the same Zabbix event id arrived with a different type or
  trigger. The first copy is kept.

To see the ingested incidents:

```bash
curl -s http://localhost:8080/api/v1/incidents | jq
```

## Live 8.0 result (13-12-2026)

`scripts/check-zabbix-api.py` read **23 active problems** and 2 recoveries from
`status.yamabikorobots.net`. The triggers use `target`/`scope`/`class`, so with
the fallback map 16 MSSQL problems were in scope; 7 had no service or failure
class. The first poll created **16 incidents**: 6 P2 notified, 10 P4 open. The
7 untagged triggers were counted, not guessed. See E2E-19/T14 in
`docs/test-plan.md`.

## Limitations

- A recovery that happens while Alert Hub is down for longer than
  `InitialLookbackSeconds` is not replayed. The incident stays open; use the
  console's resolve action. The next poll does not invent a recovery.
- Events without the three tags (or a configured fallback) are invisible by
  design.
- `problem.get` is capped at `MaxEventsPerPoll`; a full page logs a warning so a
  larger estate can raise the cap or shorten the interval.
- The poller reads trigger problems only. Discovery, autoregistration and
  internal events are out of scope.
- Zabbix 8.0 is the verified version. The bearer-token header and both methods
  exist since Zabbix 5.4, but that is not tested here.
