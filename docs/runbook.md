# Runbook

Operational notes for the Sprint 3 PoC. The full production runbook is a Sprint 4
deliverable; this is the minimum needed to run, demonstrate and recover the slice.

## Start and stop

```bash
cp .env.example .env        # first time; change the secrets
docker compose up --build -d
docker compose ps
curl -s http://localhost:8080/health
docker compose logs -f api worker
```

Stop without deleting data:

```bash
docker compose down
```

Stop and delete the database and artifacts volumes (destructive):

```bash
docker compose down -v
```

## Database

- The `migrate` service applies EF Core migrations once and exits. `api` and
  `worker` wait for it to complete.
- `/ready` returns 503 while migrations are pending or the database is
  unreachable.
- Local development:

```bash
dotnet ef database update \
  --project src/AlertHub.Infrastructure \
  --startup-project src/AlertHub.Api
```

## Configuration

- `config/services.yaml`: ownership and response context. Every service needs
  `owner`, `backup_owner`, `impact`, `first_action` and `runbook_url`.
- `config/rules.yaml`: priority rules, dedupe window, close window and office
  hours. The default rule must be last.
- `config/probes.yaml`: probe definitions; currently disabled.
- Invalid configuration stops the process at startup with a specific error. There
  is no live reload yet.
- The active policy version is stored on every incident and in the
  `policy_version` table.

## Zabbix API poller

The worker can pull active problems and recovery events from Zabbix instead of
waiting for the webhook:

```dotenv
# .env
ZABBIX_POLL_ENABLED=true
ZABBIX_URL=https://status.yamabikorobots.net
ZABBIX_TOKEN=<read-only API token>
ZABBIX_POLL_INTERVAL_SECONDS=60
ZABBIX_INITIAL_LOOKBACK_SECONDS=3600
# Optional: map an existing tag scheme instead of editing every trigger.
ZABBIX_SERVICE_FALLBACK_TAG=target
ZABBIX_FAILURE_CLASS_FALLBACK_TAG=scope
ZABBIX_FAILURE_CLASS_VALUE_MAP=performance=capacity
ZABBIX_ENVIRONMENT_FROM_HOST=true
```

```bash
docker compose up -d api worker
docker compose logs -f worker | grep "Zabbix poll"
python3 scripts/check-zabbix-api.py
```

The token needs read access to the hosts and permission to call `problem.get`
and `event.get`; it does not need write access. Only triggers tagged `service`,
`env` and `failure_class` are in scope. Full setup is in
[zabbix-api-poller.md](zabbix-api-poller.md).

## Secrets

| Secret | Where | Rotation |
|---|---|---|
| `PG_PASSWORD` | `.env` / Compose secret | Change in `.env`, recreate the database or alter the role |
| `ALERTHUB_HMAC_SECRET` | `.env` and the Zabbix media type | Change both sides, restart `api` |
| `ALERTHUB_PROBE_SECRET` | `.env` (probe phase) | Change both sides |
| `ZABBIX_TOKEN` | `.env` only; read-only Zabbix API token | Rotate in Zabbix, update `.env`, restart `worker` |
| Teams Workflow URL | `.env` when `Mode=teams` | Recreate the workflow, update both sides |

Never commit `.env`. The repository only contains `.env.example`.

## Notification sink

- `AlertHub__Notifications__Mode=file` writes the rendered Adaptive Card to
  `/app/artifacts/notifications` (or `artifacts/notifications` locally). This is
  the demo and test path.
- `Mode=console` logs the card.
- `Mode=teams` requires `AlertHub__Notifications__TeamsWebhookUrl` and posts the
  same card to a Teams Workflows webhook.

## Console

Development:

```bash
cd frontend/AlertHub
corepack pnpm install
corepack pnpm start
```

Open `http://localhost:4200`; the dev server proxies `/api` to
`http://localhost:8080`.

Compose: `http://localhost:8081`, served by nginx, with `/api` proxied to the
`api` service.

There is no Zitadel login yet. The toolbar actor is stored in `localStorage` and
sent as `X-AlertHub-Actor`; the API records it in the audit trail. This is not
authentication and must be replaced before any pilot.

The card's `Open incident` link uses `AlertHub:IncidentBaseUrl`:
`http://localhost:4200` for the local API and `http://localhost:8081` in Compose.
If the link points to the wrong place, check that setting and the environment
override.

## Probes

The `probes` service runs the enabled probes from `config/probes.yaml` and posts
each result to `/api/v1/ingest/probe` with the probe HMAC secret.

Local MQTT flow probe:

```bash
docker compose --profile mqtt-test up -d mqtt-publisher   # start the flow
docker compose stop mqtt-publisher                        # stop it
docker compose --profile mqtt-test up -d mqtt-publisher   # restart it
```

- Stop the publisher: after `max_silence_seconds` (20 s locally) the probe
  reports `fail`; the portal incident is P1 and a card is sent.
- Restart: the probe reports `ok`; the incident resolves and a recovery card is
  sent.
- Stop again within the 24 h close window: the same incident reopens with a
  reopened card.
- Stop the broker: the probe cannot run, so Alert Hub raises a **P3 probe error**
  under the synthetic `alert-hub-probes` service, not a portal outage. Starting
  the broker resolves it.
- `GET /api/v1/probes` shows `last_status`, `last_success_at` and the last result.

The worker checks enabled probes every minute. A probe silent for twice its
interval produces a P3 `alert-hub-probes` error; the next real result resolves
it. This is the probe heartbeat, not the Zabbix dead-man's switch.

The replay fallback posts recorded fixtures through the real ingest path:

```bash
python3 scripts/replay.py --file fixtures/portal-mqtt-problem.json
```

`--repeat 20 --vary-id` is the T7 duplicate storm. The full demo is in
`docs/demo-script.md`.

The local Mosquitto allows anonymous connections and is **test-only**. The real
probe entries are disabled until their brokers, manifests, database URIs and
credentials are available.

## Demo sequence

1. Show the service catalogue: `GET /api/v1/services`.
2. Send a portal data-flow event with `scripts/send-test-event.py`; show the P1
   card, the seven fields and the incident link.
3. Send a second event with a new event ID but the same identity; show the
   occurrence count increase and no second card.
4. Send a recovery event; show the resolved incident and the recovery card.
5. Send a P4 informational event; show that no card is written.
6. Open the card's incident link in the console; show the timeline, priority
   reason and the ack/feedback/resolve actions. Acknowledge it as the actor.
7. Show `/api/v1/audit` and the audit page.
8. Stop the MQTT publisher; wait for the P1 probe incident and card; restart the
   publisher; show the recovery and the probe heartbeat.

## Troubleshooting

| Symptom | Check |
|---|---|
| `/health` fails | `docker compose logs postgres`; the connection string |
| `/ready` 503 | pending migrations; run the `migrate` service |
| Ingest returns 401 | timestamp within 5 minutes; canonical string `timestamp + "\n" + body`; secret matches |
| Ingest returns 400 | required tags `service`, `env`, `failure_class`; valid environment/failure class |
| Ingest returns 409 | the same `event_id` arrived with a different type or trigger; the first copy is kept |
| Poller logs a Zabbix API error | `ZABBIX_URL` reachable from the worker; token valid and not expired; the role can call `problem.get` and `event.get` |
| Poller ingests nothing | `ZABBIX_POLL_ENABLED=true`; `service`, `env` and `failure_class` tags on the trigger, or the fallback variables; check the `untagged` count in the poll summary |
| Poller maps the wrong service | the fallback tag values must match keys in `config/services.yaml`; run `python3 scripts/check-zabbix-api.py` to see the mapping |
| Poller sees stale problems | `ZABBIX_INITIAL_LOOKBACK_SECONDS`; `problem.get` is capped by `MaxEventsPerPoll`; the warning names a full page |
| No incident after 202 | `docker compose logs worker`; outbox depth/status; invalid YAML at startup |
| No card | priority P3/P4 do not notify; check `artifacts/notifications`; check the sink mode |
| Web `/api` returns 502 after an API recreation | nginx cached the old API container IP. The Compose nginx resolves `api` per request through Docker DNS (127.0.0.11); rebuild the web after a config change (`docker compose up -d --build web`). Check with `docker compose exec web getent hosts api`. |
| Probe says error | `docker compose logs probes`; API base URL; probe secret; broker reachability |
| Probe stays ok with no messages | threshold lookup; `GET /api/v1/probes`; the publisher |
| Incident stuck open | the worker is down or the outbox row failed; inspect `outbox` |

## Known limitations

- No authentication on the API yet; keep it on localhost/internal only.
- The Zabbix API poller is enabled against the live 8.0.0 instance. Only events
  with `service`, `env` and `failure_class` after the optional fallbacks are
  ingested; 7 live triggers remain untagged. A recovery older than
  `InitialLookbackSeconds` is not replayed after downtime.
- No repeat-until-ack, digests, inhibition, dead-man's switch, retention or
  backup/restore in this slice.
- Only the MQTT flow probe is implemented; the log canary, backup age and Mongo
  replica probes are disabled pending targets. The local Mosquitto is
  anonymous and test-only. The stale-probe worker is built and runs in the
  worker service; the heartbeat is also visible in `/api/v1/probes`.
- Runbook URLs and owner names in `services.yaml` are placeholders.
