# Test plan and results

Status: complete for the 13-12 slice, 2026-12-13. This is the living Sprint 3 test
record; it is updated when the console, probes or integrations land.

## 1. Environment and safety

- Local: .NET SDK 10.0.404, PostgreSQL 16 in Docker, `alerthub-backend:dev`
  Compose image.
- All events are synthetic. No production-impacting tests are run.
- The Zabbix read-only token and test item are the next live interaction; the
  poller test used a fake API in an isolated database. The item is disabled or
  removed after the sprint.
- Teams notifications go to a test channel only.

## 2. Automated tests

`dotnet test` - **82 tests, all passing** on 2026-12-13. The Angular console has **2 Vitest tests**, also passing.

The count grew from 68 to 82 when the Zabbix API poller landed: ten mapper
tests and four client tests.

| Area | What is covered |
|---|---|
| Fingerprint | Stability, recovery equality, host separation, probe identity |
| Priority | R1-R9, the Sprint 1 worked examples, unknown-service cap, severity non-override |
| Incident lifecycle | Open, notify, acknowledge, resolve, close, reopen, suppress, escalation/de-escalation |
| Processor | New P1/P4, duplicate, escalation, recovery, reopen, unknown service |
| Configuration | Real files load; missing owner, duplicate rule, bad field, missing default, unknown probe service all rejected |
| HMAC | Valid, wrong signature, expired timestamp, missing timestamp, determinism |
| Zabbix mapping | Problem/recovery, tag validation, trigger-key fallback, clock fallback |
| Zabbix API poller | Problem/recovery mapping, required tags, trigger-id fallback, deterministic body, bearer header, JSON-RPC request shape, host enrichment, API error |
| Zabbix tag fallbacks | `target` -> service, host prefix -> env, `scope` -> failure_class with value map, default env, off by default |
| Probe payload | Round-trip, invalid status/failure class, missing probe ID, display-name fallback |
| Card | Seven facts, incident link, after-hours note, missing runbook, colours, Teams payload |

## 3. Manual end-to-end results

| ID | Test | Expected | Result | Evidence |
|---|---|---|---|---|
| E2E-1 | Signed portal `data_flow` event | 202; P1 incident; card with seven fields | **Pass** | local AH-1000; `artifacts/notifications/20261201T201055Z-AH-1000-problem.json` |
| E2E-2 | Same body sent twice | second `202 duplicate`; one incident, one card | **Pass** | event `alerthub-test-0010`; same event ID returned |
| E2E-3 | Same event ID, same type/trigger, different body | duplicate; one incident, first copy kept | **Pass (rule widened 13-12)** | E2E-18 replay; see the note below the table |
| E2E-4 | New event ID, same identity | occurrence count increases; no second card | **Pass** | AH-1000 `occurrences=3`, one problem card |
| E2E-5 | Recovery event | resolved; recovery card; duration | **Pass** | AH-1000 and AH-1004; `...-recovery.json` |
| E2E-6 | Unknown service | P3; no card; catalogue warning in the reason | **Pass** | AH-1002 |
| E2E-7 | P4 informational event | P4; no card | **Pass** | AH-1003 |
| E2E-8 | Docker Compose | migrate, api, worker, DB, card | **Pass** | Compose AH-1000 backup event; artifact in the `artifacts` volume |
| E2E-9 | Local MQTT flow, publisher stopped | fail after the 20 s threshold; P1 AH-1003; card | **Pass** | probe `Fail - No MQTT messages for 31 s`; AH-1003 problem card |
| E2E-10 | Publisher running | ok; recovery card; resolved | **Pass** | AH-1003 recovery card; probe `last_status=ok` |
| E2E-11 | Publisher stopped after recovery | same incident reopened | **Pass** | AH-1003 reopened card |
| E2E-12 | Publisher restarted | recovery card; resolved | **Pass** | second AH-1003 recovery card; `resolved_at` set |
| E2E-13 | Mosquitto stopped | P3 probe error under Alert Hub probes, not a portal outage | **Pass** | AH-1004 P3 open; probe `last_status=error` |
| E2E-14 | Mosquitto restarted | probe error recovers; P3 resolved | **Pass** | AH-1004 resolved; probe `last_status=ok` |
| E2E-15 | Probe runner stopped for >2x interval | P3 stale probe error; probe `error` | **Pass** | AH-1004 reopened P3 with "has not reported" evidence |
| E2E-16 | Probe runner restarted | probe `ok`; P3 resolved | **Pass** | AH-1004 resolved |
| E2E-17 | 20-event duplicate storm | one incident, occurrence 20, one card | **Pass** | AH-1005 P1 notified, occurrence 20, one problem notification |
| E2E-18 | Zabbix API poller against a fake 8.0 API | problem 1001 -> P1; recovery 1002 -> resolved; both cards; restart -> duplicates only | **Pass** | Isolated DB: AH-1000 P1 resolved; 2 source events; 2 notifications; restart `0 accepted, 2 duplicate`, still 1 incident |
| E2E-19 | Zabbix API poller against the live 8.0.0 instance | active problems read; mapped events become incidents; untagged events counted, not guessed | **Pass** | 23 active + 2 recoveries; `target`/host/`scope` fallback; 16 MSSQL incidents (6 P2 notified, 10 P4 open); 7 untagged |

E2E-3 was originally a `409` check on a changed body. On 13-12 the dedupe rule
was widened for the API poller: the same Zabbix event id, type and trigger is the
same event even when the webhook and poller serialise it differently. A conflict
is now only reported when the id carries a different type or trigger.

## 4. API interaction results

| ID | Test | Expected | Result | Evidence |
|---|---|---|---|---|
| API-1 | `POST /incidents/AH-1002/ack` as `alice` | 200; acknowledged; actor/time | **Pass** | `acknowledged_at` 20:19:24 |
| API-2 | `POST /incidents/AH-1002/feedback` | 200; assessed_at | **Pass** | `assessed_at` 20:19:24 |
| API-3 | `POST /incidents/AH-1002/resolve` | 200; resolved | **Pass** | `resolved_at` 20:19:24 |
| API-4 | `GET /evaluation/export?format=csv` | CSV with lifecycle timestamps | **Pass** | header + five rows |
| API-5 | `GET /audit?limit=4` | actor/action/object | **Pass** | alice: resolved/feedback/acknowledged |
| API-6 | Timestamp ordering | `notified_at >= opened_at` | **Pass** | AH-1005 opened 20:20:02.466, notified 20:20:02.671 |

API-6 caught a real defect: the notification used a second clock read that could
precede the incident's `opened_at`. The processor now records the notification
time after the incident save.

## 5. UI and deployment results

| ID | Test | Expected | Result | Evidence |
|---|---|---|---|---|
| UI-1 | Console list via nginx (`http://localhost:8081/incidents`) | Incidents render from the API | **Pass** | Headless DOM shows Portal, Backup chain and the new Web card check incident |
| UI-2 | Incident detail via nginx (`/incidents/AH-1002`) | Seven fields, priority reason, timeline, actions | **Pass** | Headless DOM shows Web card check, Response contract, Why this priority, Timeline, Acknowledge |
| UI-3 | nginx `/api` proxy | JSON from `/api/v1/incidents` | **Pass** | HTTP 200 `application/json` |
| UI-4 | Ack/feedback/resolve from the console | State changes without a reload error | **Built; human click pending** | API-1..API-3 pass; the buttons call the same endpoints |
| UI-5 | Angular production build + image | `pnpm build`, nginx image | **Pass** | `dist/alert-hub/browser`; `alerthub-web` built |
| UI-6 | Web proxy after an API recreation | `/api/v1/audit` and `/api/v1/incidents` return 200 | **Pass** | nginx re-resolves `api` via Docker DNS; audit page renders |
| UI-7 | Card prototype visual style | Priority cards, seven-field facts, actions and the AI follow-up affordance | **Pass** | List, detail and audit match `Sprint 2/Card Prototype.html`; screenshot checked |

## 6. Design test matrix

| Test | Scope | Status |
|---|---|---|
| T1 MQTT heartbeat stop | Probe runner | **Pass (local Mosquitto)** - E2E-9..14 |
| T2 Log freshness | Log canary probe | Not run - disabled pending SigNoz target |
| T3 Backup age | Backup probe | Not run - disabled pending the backup manifest target |
| T4 MongoDB replica degradation | Mongo probe | Not run - disabled pending the Mongo target |
| T5 Certificate expiry | Certificate probe | Not run |
| T6 GitLab runner offline | GitLab probe | Not run |
| T7 Duplicate storm | Ingest + worker | **Pass** - 20 events, one incident, occurrence 20, one notification (E2E-17) |
| T8 Recovery | Ingest + worker | **Pass** - E2E-5 |
| T9 Alert Hub down | Dead-man's switch | Not run - cut |
| T10 Teams failure | Teams sender | Not run - Teams deferred |
| T11 Zitadel auth | Console/API | Not run - Zitadel deferred |
| T12 MQTT broker metrics | Broker probe | Not run |
| T13 DB load probe | Probe runner | Not run |
| T14 Zabbix API reconcile | Poller + ingest + worker | **Pass (fake 8.0 API + live 8.0)** - E2E-18 fake; E2E-19 live (23 active, 16 in scope, 16 incidents); 7 untagged |

## 7. Acceptance criteria touched

| AC | Status |
|---|---|
| FR-02 missed events | Poller verified against a fake 8.0 API and the live 8.0 instance (E2E-18/19); 16 problems ingested, 7 untagged |
| FR-03 silent failures | T1 pass locally; T2-T4 pending targets |
| AC-06 dedupe | Partial (manual E2E-2/E2E-4; automated occurrence test) |
| AC-07 priority | Covered by unit tests |
| AC-08 seven fields | Covered by card test and E2E-1 |
| AC-09 card contract | Card test; Teams rendering not yet tested |
| AC-11 ack/suppression | Domain covered; API/console not yet |
| AC-12 recovery | Covered by processor test and E2E-5 |
| AC-13 filters | API + console filters exist; not performance-tested |
| AC-14 feedback | API + console action; human click pending |
| AC-15 config validation | Covered by configuration tests |
| AC-17 evaluation export | Export works; content reviewed |
| AC-21 latency | Not measured |
| AC-29 HMAC | Covered by unit tests and E2E-1/E2E-3 |
| AC-30 Zitadel roles | Not yet |
| AC-44 catalogue names | Placeholder catalogue; real values pending |

## 8. Next tests

1. Log canary, backup age and Mongo replica probes (T2-T4) with the real targets.
2. Tag the 7 remaining live triggers (`vpn`, `aws-iot`, the Hangfire job) or
   extend the fallback map, then re-run T14.
3. Zitadel role enforcement (T11) and the Teams card rendering (T10).
4. API ack/feedback and the console flow (T11 once Zitadel is ready).
5. Teams card rendering on desktop and mobile (T10).
6. p95 ingest-to-notification latency with 100 synthetic events (AC-21).
7. Evaluation export content and the absence of secrets (AC-17).
