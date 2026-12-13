# Demo script

Target length: 10-12 minutes. The demo runs from Docker Compose and uses the
real ingest path throughout. The file notification sink is the visible card
until the Teams channel is wired; the card JSON is the exact Adaptive Card that
will be posted.

## Before the demo

```bash
cd /repos/AlertHub
docker compose down -v          # clean database and artifacts
docker compose up -d --build
docker compose --profile mqtt-test up -d mqtt-publisher
curl -s http://localhost:8080/health
```

Open `http://localhost:8081/incidents`. The demo actor is the name in the yellow
dev bar; use a recognisable one so the audit trail shows who acted.

If the Zabbix test item has been created, open its trigger page. If not, say so
and use `scripts/send-test-event.py`, which exercises the same HMAC ingest path.

## 1. The response loop

1. Show the empty/active incident list and the filters. Point out that P1/P2 are
   notified and P3/P4 stay in the console until the digest work lands.
2. Send a portal data-flow event:

   ```bash
   python3 scripts/send-test-event.py \
     --event-name "No MQTT messages received" \
     --trigger-key demo.portal.mqtt \
     --evidence "No MQTT messages for 6 min (threshold 3 min)"
   ```

   Or fire the Zabbix test trigger and show the real webhook path.
3. Open the new incident. Show the seven fields: service, impact, since,
   evidence, first action, owner, runbook. Show the priority reason, the matched
   rule and the policy version.
4. Open the card from `artifacts/notifications` (or Teams) and compare it with
   the console.
5. Acknowledge with a note; show the state change and the timeline. Add feedback
   (`actionable` or `not_actionable` with a reason). Resolve it.

## 2. The silent-failure story

1. Show the probe heartbeat: `curl -s http://localhost:8080/api/v1/probes`.
2. Stop the publisher:

   ```bash
   docker compose stop mqtt-publisher
   ```

3. Wait about 30 seconds. The probe reports `fail`; a P1 "No MQTT messages..."
   incident appears and a card is written (or posted to Teams). Show the
   evidence: last message age, topic, rate.
4. Start the publisher again:

   ```bash
   docker compose --profile mqtt-test up -d mqtt-publisher
   ```

5. Wait for the next probe run; the incident resolves and a recovery card is
   sent. Show `resolved_at` and the duration.
6. Stop the publisher again within the 24 h close window; the same incident
   reopens with a reopened card. Start it again; show the second recovery.

This is Incident A from the Sprint 1 analysis: the component is up, but the data
flow is silent.

## 3. The probe-error distinction

1. Stop the broker:

   ```bash
   docker compose stop mosquitto
   ```

2. Wait for the next probe run. The probe cannot run, so Alert Hub raises a
   **P3 probe error** under "Alert Hub probes", not a portal outage.
3. Start the broker:

   ```bash
   docker compose start mosquitto
   ```

4. The probe reports `ok` and the P3 resolves. Say explicitly: `fail` means the
   target failed the check; `error` means the probe could not run.

## 4. Stale probe (optional, about 75 seconds)

1. Stop the probe runner:

   ```bash
   docker compose stop probes
   ```

2. Wait until the staleness worker notices (about a minute). A P3 "Probe
   local-mqtt-flow cannot run" appears with "has not reported for..." evidence.
3. Start it again:

   ```bash
   docker compose start probes
   ```

4. The probe reports `ok` and the P3 resolves.

## 5. Duplicate storm

```bash
python3 scripts/replay.py \
  --file fixtures/duplicate-storm.json \
  --repeat 20 --vary-id --interval 0.05
```

Show that twenty distinct source events produce **one** incident with
`occurrence_count = 20` and **one** problem card. This is the dedupe/dedupe
notification evidence for T7.

## 6. Evaluation and audit

```bash
curl -s "http://localhost:8080/api/v1/evaluation/export?format=csv" | head
```

Show the lifecycle timestamps: first seen, opened, notified, acknowledged,
assessed, resolved, closed. Open the Audit page and show the actor, action and
object.

## 7. Honest close

State the gaps:

- Zitadel login is not wired; the dev actor header is a placeholder.
- Teams is not wired; the file sink renders the exact Adaptive Card.
- The log canary, backup age and Mongo replica probes are disabled until their
  targets are available.
- The Zabbix API poller is live against 8.0.0: 23 active problems, 16 MSSQL
  incidents, 7 triggers still untagged because they have no service or failure
  class. The `mssql`/`vpn`/`iot` catalogue values are placeholders.
- There is no repeat-until-ack, digests, inhibition or dead-man's switch in this
  vertical slice.

## Fallback

If Zabbix, the broker or the network misbehaves, replay the recorded fixtures
through the real ingest path:

```bash
python3 scripts/replay.py --file fixtures/portal-mqtt-problem.json
python3 scripts/replay.py --file fixtures/portal-mqtt-recovery.json
```

The fallback still creates real source events, incidents, card files and audit
records. Do not claim the live integration passed if only the fallback ran.
