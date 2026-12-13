# Alert Hub

Alert Hub is the response layer between Yamabiko's monitoring sources and its engineers. It turns **source events** into **incidents**, and incidents into **actionable notifications**.

This repository is the Sprint 3 proof of concept: a deliberately thin vertical slice of the architecture in the Sprint 2 Technical Design. The domain vocabulary is in [GLOSSARY.md](GLOSSARY.md).

## Status

| Area | State |
|---|---|
| Zabbix webhook ingest (HMAC, idempotency, canonical event) | Working |
| Zabbix API poller (read-only `problem.get`/`event.get`) | Working; enabled against live 8.0.0 (23 active, 16 in scope, 16 incidents) |
| Incident engine (fingerprint, dedupe, P1-P4 rules, catalogue enrichment) | Working |
| PostgreSQL persistence, outbox worker, audit records, evaluation timestamps | Working |
| Adaptive Card rendering with the seven fields | Working (file sink; Teams sender implemented, not wired) |
| Recovery, reopen, escalation, close-after-quiet-period | Working |
| Ack, feedback, resolve API + audit records | Working |
| Evaluation CSV/JSON export | Working |
| Angular console (list, detail, ack, feedback, audit) | Working (dev actor; Zitadel deferred) |
| Probe runner | MQTT flow probe working locally; log canary, backup age and Mongo replica disabled pending targets |
| Zitadel login and API policies | Deferred (Zitadel setup waits) |
| Teams Workflow posting | Deferred (sender implemented) |
| Stale-probe worker + replay CLI | Working (T7 20-event storm) |

Known scope cuts are recorded in [docs/implementation.md](docs/implementation.md) and in the Sprint 3 addendum in the Obsidian vault. They are cuts, not forgotten work.

## Architecture

```text
Zabbix webhook ──HMAC──────────┐
                               ├──> source_event + outbox ──> AlertHub.Worker ──> Teams / file sink
Zabbix API ──read-only poll────┘                              (incident, card, audit, recovery)
```

- `src/AlertHub.Core` - domain model, fingerprint, priority engine, incident lifecycle, notification contract. No infrastructure dependencies.
- `src/AlertHub.Infrastructure` - YAML configuration, EF Core/Npgsql persistence, HMAC, Zabbix payload mapping, Zabbix JSON-RPC client, outbox processing, notification senders.
- `src/AlertHub.Api` - ASP.NET Core MVC ingest and read API, health/ready/version, Swagger.
- `src/AlertHub.Worker` - outbox processor, Zabbix API poller and the close-after-quiet-period loop.
- `src/AlertHub.Probes` - probe runner scaffold; probes are disabled until Phase 2.
- `config/` - `services.yaml`, `rules.yaml`, `probes.yaml`. Configuration is validated at startup; an invalid file stops the process.
- `tests/AlertHub.Tests` - NUnit tests for the domain, configuration, HMAC, mapping and the card contract.

The ingest API stores the raw event and an outbox row in one transaction, then returns `202`. The worker claims rows with `FOR UPDATE SKIP LOCKED`, applies the incident logic, renders the card, records the notification, and marks the row processed. A failed processing attempt is retried with backoff and becomes failed after five attempts.

## Prerequisites

- .NET SDK **10.0.404** (`global.json`)
- Docker and Docker Compose
- Node 24 and pnpm through corepack (for the Angular console)

## Run locally

```bash
dotnet tool restore
```

Start PostgreSQL (or let Compose start it):

```bash
docker run -d --name alerthub-postgres \
  -e POSTGRES_DB=alert_hub \
  -e POSTGRES_USER=alert_hub \
  -e POSTGRES_PASSWORD=alert_hub_dev \
  -p 5432:5432 postgres:16-alpine
```

Apply the schema and start the two processes:

```bash
dotnet ef database update \
  --project src/AlertHub.Infrastructure \
  --startup-project src/AlertHub.Api

ASPNETCORE_URLS=http://localhost:8080 dotnet run --project src/AlertHub.Api --no-launch-profile
dotnet run --project src/AlertHub.Worker --no-launch-profile
```

Send a signed test event:

```bash
python3 scripts/send-test-event.py \
  --service portal \
  --event-name "No MQTT messages received" \
  --trigger-key portal.ingress.mqtt.no_messages \
  --evidence "No MQTT messages for 6 min (threshold 3 min)"
```

Read the result:

```bash
curl -s http://localhost:8080/api/v1/incidents | python3 -m json.tool
curl -s http://localhost:8080/api/v1/incidents/AH-1000 | python3 -m json.tool
ls artifacts/notifications
```

## Run with Compose

```bash
cp .env.example .env
docker compose up --build
```

The API listens on `http://localhost:8080`; `migrate` applies the schema once and exits; `api` and `worker` start after it. Notification files are written to the `artifacts` volume:

```bash
docker compose exec -T worker ls -1 /app/artifacts/notifications
```

## Console

Development server:

```bash
cd frontend/AlertHub
corepack pnpm install
corepack pnpm start
```

The dev server runs on `http://localhost:4200` and proxies `/api` to
`http://localhost:8080`. In Compose the console is served by nginx at
`http://localhost:8081`. There is no Zitadel login yet; the actor field in the
toolbar is a development placeholder that is sent as `X-AlertHub-Actor` and
recorded in the audit trail.

The API client is generated from the Swagger document and committed. Regenerate
it after an API change:

```bash
scripts/generate-api-client.sh
```

## Probes

The probe runner runs as a Compose service. The local Mosquitto probe is enabled
in `config/probes.yaml`; the real probes are disabled. Start the local publisher:

```bash
docker compose --profile mqtt-test up -d mqtt-publisher
```

The probe subscribes to `robots/+/status` and reports `ok`/`fail`/`error` to
`/api/v1/ingest/probe`. Stop the publisher to see the P1 fail card after the
20-second silence threshold; start it again to see the recovery. `GET
/api/v1/probes` shows the heartbeat (`last_status`, `last_success_at`).

The worker checks enabled probes every minute; a probe silent for twice its
interval produces a P3 probe error. The replay CLI posts recorded fixtures
through the real ingest path:

```bash
python3 scripts/replay.py --file fixtures/duplicate-storm.json --repeat 20 --vary-id --interval 0.05
```

That is the T7 duplicate storm: twenty distinct source events, one incident,
`occurrence_count = 20`, one card. The demo fallback uses the portal problem and
recovery fixtures.

The local Mosquitto allows anonymous connections and is test-only. Replace it
with authenticated TLS before pointing a probe at a real broker. Stopping the
broker produces a P3 `alert-hub-probes` error, not a portal outage; this is the
`fail`/`error` distinction from the collection design.

## Zabbix API poller

The webhook is push; the worker also pulls the same events from the Zabbix API,
so an event is not lost when the webhook was never configured or was missed while
Alert Hub was down. The poller uses a read-only token and only calls
`problem.get` (active problems) and `event.get` (recoveries).

```dotenv
# .env
ZABBIX_POLL_ENABLED=true
ZABBIX_URL=https://status.yamabikorobots.net
ZABBIX_TOKEN=<read-only API token>
# Optional: map an existing tag scheme instead of editing every trigger.
ZABBIX_SERVICE_FALLBACK_TAG=target
ZABBIX_FAILURE_CLASS_FALLBACK_TAG=scope
ZABBIX_FAILURE_CLASS_VALUE_MAP=performance=capacity
ZABBIX_ENVIRONMENT_FROM_HOST=true
```

```bash
docker compose up -d api worker
```

`python3 scripts/check-zabbix-api.py` validates the token and shows how many
active problems are in scope, before and after the fallback map.

Only events with `service`, `env` and `failure_class` (directly or through the
configured fallbacks) are ingested; the rest are counted as `untagged` and
skipped, not guessed. The worker logs a summary per poll. Both transports dedupe
on the Zabbix event id, so running the webhook and the poller together does not
create duplicate incidents. The live 8.0.0 run read 23 active problems, put 16
MSSQL problems in scope and created 16 incidents; 7 triggers stayed untagged.
Token permissions, mapping and limitations are in
[docs/zabbix-api-poller.md](docs/zabbix-api-poller.md).

## Tests

```bash
dotnet test
dotnet csharpier check .

cd frontend/AlertHub
corepack pnpm exec ng test --watch=false
corepack pnpm run format:check
```

The suite covers fingerprint stability, the full R1-R9 rule set and the Sprint 1 worked examples, dedupe and occurrence counting, escalation, recovery, reopen, suppression, configuration validation, HMAC validation, Zabbix payload mapping, and the seven-field Adaptive Card contract.

## API

| Method | Path | Purpose |
|---|---|---|
| `POST` | `/api/v1/ingest/zabbix` | HMAC-authenticated Zabbix problem/recovery event |
| `GET` | `/api/v1/incidents` | Filter by `state`, `priority`, `service`, `environment`, `limit` |
| `GET` | `/api/v1/incidents/{id}` | Detail, timeline, source events, notifications |
| `GET` | `/api/v1/services` | Service catalogue |
| `POST` | `/api/v1/incidents/{id}/ack` | Acknowledge, with optional note |
| `POST` | `/api/v1/incidents/{id}/resolve` | Manual resolve with a reason |
| `POST` | `/api/v1/incidents/{id}/feedback` | `actionable`, `not_actionable` or `false_positive` |
| `GET` | `/api/v1/audit` | Recent audit records |
| `GET` | `/api/v1/probes` | Probe catalogue and heartbeat state |
| `GET` | `/api/v1/evaluation/export` | CSV/JSON export for Sprint 4 |
| `GET` | `/health`, `/ready`, `/version` | Operational endpoints |
| `GET` | `/swagger` | OpenAPI UI and `/swagger/v1/swagger.json` |

### HMAC contract

```text
X-AlertHub-Timestamp: 2026-12-01T12:00:00Z
X-AlertHub-Signature: sha256=<hex>
canonical string = timestamp + "\n" + raw body
HMAC-SHA256(secret, canonical string)
```

Zabbix 8.0 webhook JavaScript has `hmac('sha256', key, data)`, so the media type can sign the body directly. See [docs/zabbix-webhook.md](docs/zabbix-webhook.md).

## Configuration

- `config/services.yaml` is the source of truth for ownership and response context. Required fields: `owner`, `backup_owner`, `impact`, `first_action`, `runbook_url`.
- `config/rules.yaml` holds the priority rules, the dedupe/close windows and office hours. Conditions use `all`, `any` or `default`; values are lists; the default rule must be last.
- `config/probes.yaml` holds probe definitions. The local MQTT flow probe is enabled; the real probes are disabled pending targets.
- Secrets are environment variables or user-secrets, never committed. `AlertHub:Notifications:Mode` is `file`, `console` or `teams`.
- Zabbix polling is configured with `ZABBIX_POLL_ENABLED`, `ZABBIX_URL` and `ZABBIX_TOKEN` in `.env`. See [docs/zabbix-api-poller.md](docs/zabbix-api-poller.md).

## Documents

- [GLOSSARY.md](GLOSSARY.md) - the canonical terms.
- [docs/implementation.md](docs/implementation.md) - design mapping and deviations.
- [docs/runbook.md](docs/runbook.md) - operations and troubleshooting.
- [docs/test-plan.md](docs/test-plan.md) - tests and current results.
- [docs/zabbix-webhook.md](docs/zabbix-webhook.md) - Zabbix 8.0 media type.
- [docs/zabbix-api-poller.md](docs/zabbix-api-poller.md) - read-only Zabbix API polling.
- [docs/demo-script.md](docs/demo-script.md) - the 10-12 minute demo.
- [docs/catalogue-checklist.md](docs/catalogue-checklist.md) - the values still to fill.

## Known gaps

- The API has no authentication yet. It is intended for localhost only until the Zitadel phase; the ack/feedback endpoints use the `X-AlertHub-Actor` header as a development placeholder.
- The console has no Zitadel login yet. Its actor field is a development placeholder, not authentication.
- The MQTT flow probe works locally; the log canary, backup age and Mongo replica probes are disabled pending targets. The stale-probe worker runs in the worker service and `/api/v1/probes` exposes the heartbeat.
- The Teams sender is implemented but not selected; the file sink is the current notification path.
- There is no repeat-until-ack, digest, inhibition, dead-man's switch, Prometheus `/metrics` or backup/restore. These are documented cuts for the 13-12 vertical slice.
- The Zabbix poller sees only events that end up with `service`, `env` and `failure_class` (directly or through a configured fallback); 7 live triggers are still untagged. A recovery older than `InitialLookbackSeconds` is not replayed after downtime.
- The service catalogue uses placeholder runbook URLs and owner names; replace them before the demo.
