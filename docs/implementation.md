# Implementation notes

This document maps the code to the Sprint 2 Technical Design and records every
deviation. It is the implementation half of the Sprint 3 evidence; the design
itself is not rewritten here.

## 1. Mapping to the design

| Design | Implementation |
|---|---|
| §3 containers | `AlertHub.Api`, `AlertHub.Worker`, the `AlertHub.Probes` host with the MQTT flow probe, PostgreSQL, Mosquitto (local test) and the Angular 22 console served by nginx. |
| §5.1 canonical event | `AlertHub.Core.Model.SourceEvent`; `ZabbixEventPayload` + `ZabbixEventMapper`; required fields validated at ingest. |
| §5.2 incident model | Domain `Incident` + `IncidentEntity`; source event IDs stored as `uuid[]`, timeline as JSON. |
| §5.3 lifecycle | Open, Notified, Acknowledged, Resolved, Closed, Reopened, Suppressed, with guard clauses and a transition timeline. |
| §6 priority | `PriorityEngine` + `config/rules.yaml`; R1-R9, first match wins; unknown service capped at P3; severity never overrides. |
| §7 dedupe | SHA-256 fingerprint; active-incident lookup; occurrence counting; reopen within the 24 h close window. |
| §8 enrichment | `config/services.yaml`; missing service gets safe placeholders and P3. |
| §9 notification | `AdaptiveCardBuilder` with the seven fields; file, console and Teams senders; problem, escalation, recovery and reopened cards. |
| §10 API | Ingest (Zabbix webhook, Zabbix API poller and probes), incidents, ack/resolve/feedback, services, probes, audit, evaluation export, health, ready, version and Swagger. |
| §11 persistence | EF Core 10 + Npgsql, snake_case tables, outbox with `FOR UPDATE SKIP LOCKED`, notifications, audit, policy versions. |
| §12 security | HMAC-SHA256 ingest with a 5-minute window for both Zabbix and probes; the poller uses a read-only bearer token; secrets via environment variables. OIDC/Zitadel and OpenBao are deferred. |
| §4.1/§4.2 collection | MQTT flow probe, probe ingest, `fail`/`error` distinction, stale-probe worker and heartbeat; log canary, backup age and Mongo replica pending targets. |
| §13 deployment | Multi-stage Dockerfile, one backend image, Compose with `postgres`, `migrate`, `api`, `worker`, `probes`, Mosquitto and the nginx web; nginx resolves `api` per request through Docker DNS. |
| §14 observability | `/health`, `/ready`, `/version`. Metrics and the dead-man's switch are cut. |
| §15 evaluation | All lifecycle timestamps are stored; CSV/JSON export is implemented; the T7 20-event storm produced one incident with occurrence 20 and one notification. |

## 2. Deviations from the Sprint 2 design

1. **Zabbix 8.0.0 instead of 7.4.6.** The live instance is 8.0.0. Its webhook
   JavaScript has `hmac('sha256', key, data)`, so the HMAC design is feasible.
   The Sprint 3 addendum in the vault records the version change; the Sprint 2
   evidence is not rewritten.
2. **Two Zabbix transports, not one.** The webhook is the push path. The slice
   also has a read-only API poller (`problem.get` for active problems,
   `event.get` for recoveries) that covers a webhook missed while Alert Hub was
   down. Both feed the same canonical event and dedupe on the Zabbix event id;
   the poller is enabled against the live 8.0.0 instance. See
   [zabbix-api-poller.md](zabbix-api-poller.md).
3. **No repeat-until-ack, digests, inhibition/correlation, maintenance windows,
   dead-man's switch, Prometheus `/metrics`, email fallback, broker `$SYS`,
   retention/purge or backup/restore.** These are explicit scope cuts for the
   13-12 vertical slice, accepted in the design session.
4. **Audit UI is in scope.** The read-only `GET /api/v1/audit` endpoint exists;
   the console page comes with the Angular phase. Other admin pages (services,
   rules, maintenance) are cut.
5. **OpenBao and Redis are not used.** Secrets come from environment variables
   or user-secrets. There is no cache. Both are recorded PoC exceptions.
6. **Notification sink.** The Teams sender is implemented but not selected until
   the Workflows webhook exists. The file sink writes the exact Adaptive Card to
   `artifacts/notifications`, which is also the demo fallback.
7. **Persistence shape.** `source_event_ids` is a PostgreSQL array and the
   incident timeline is a JSON column. This preserves the design's data in fewer
   tables; the relational `event_incident` join and a separate timeline table are
   not used.
8. **Raw payload storage.** The raw Zabbix body is stored as text, not `jsonb`.
   It is retained for debugging and is not queried.
9. **No `service` table.** The YAML catalogue is the single source of truth, as
   the design says; there is no second copy to keep in sync.
10. **No authentication yet.** The API is open on localhost until the Zitadel
    phase. The endpoints and role model from the design are not yet wired.
11. **Test framework.** NUnit + Moq-compatible assertions, matching the team's
    existing convention, instead of xUnit. The design did not make xUnit an ADR.
12. **Angular version.** Angular 22 standalone when the console starts, not the
    portal's Angular 16 NgModule. The design explicitly says "current Angular
    standalone".
13. **Office hours.** 08:00-18:00 Europe/Amsterdam, Monday-Friday. P1 ignores
    office hours; P2/P3 use them for routing. No after-hours 24/7 claim.
14. **Probe scope.** Only the MQTT flow probe is implemented. The log canary,
    backup age and Mongo replica probes are configured but disabled until their
    targets and credentials exist. The local Mosquitto broker is anonymous and
    test-only. Probe errors map to the synthetic `alert-hub-probes` service at
    P3, keeping "the probe cannot run" distinct from "the target is down". The
    stale-probe worker and the replay CLI are platform utilities, not new probe
    types.
15. **Zabbix tag fallbacks.** The canonical contract requires `service`, `env`
    and `failure_class`; the live 8.0.0 triggers use `target`, `scope` and
    `class`. The poller supports opt-in fallbacks (`ServiceFallbackTag`,
    `FailureClassFallbackTag`, `FailureClassValueMap`, `EnvironmentFromHost`,
    `DefaultEnvironment`) so an existing instance can be mapped without editing
    every trigger. The fallbacks are empty/off by default and are configuration,
    not hidden inference. With `target`/host/`scope` the live poll put 16 MSSQL
    problems in scope and reported the other 7 as untagged. The `mssql`, `vpn`
    and `iot` catalogue entries are placeholders. See
    [zabbix-api-poller.md](zabbix-api-poller.md) and the Sprint 3 addendum.

## 3. Behaviour decisions

- P1/P2 incidents notify immediately; P3/P4 stay in the console. There is no
  digest yet, so P3/P4 are deliberately silent rather than noisy.
- A duplicate event increments `occurrence_count` and does not notify. An
  escalation to a higher priority notifies; a de-escalation only updates the
  record.
- Recovery of a notified incident resolves it and sends a resolution card.
  Recovery of a never-notified incident resolves it silently.
- A new event for a resolved incident within the close window reopens the same
  incident and notifies once.
- Unknown services are capped at P3 and flagged in the priority reason; the card
  uses safe placeholder impact/first action/owner text.
- The close loop closes resolved incidents after 24 h of quiet.
- Probe status: `ok` is a heartbeat (it only creates a recovery event when the previous status was `fail` or `error`); `fail` creates a target incident; `error` creates a P3 probe incident under the synthetic `alert-hub-probes` service. A recovery event uses the same probe fingerprint and resolves the open incident.
- A fail after a resolved incident within the 24 h close window reopens the same incident; a second recovery is a new notification (the recovery key includes the resolution time).
- The stale-probe worker runs every minute; an enabled probe silent for 2x its interval becomes a P3 probe error under `alert-hub-probes`. The next real result recovers it.
- The replay CLI posts recorded fixtures through the real ingest path. `--repeat 20 --vary-id` is the T7 duplicate storm: the first event creates the incident, the other 19 increment the occurrence and do not notify.

## 4. Open implementation items

- Zitadel OIDC PKCE + API JWT policies; the console currently uses the dev actor header.
- Teams Workflow selection and the real test channel.
- Log canary, backup age and Mongo replica probes; the real probe targets and credentials.
- A human usability pass on the console (the API actions are tested; clicking through them is pending).
- Test-results table filled from the real integration runs.
- The real service catalogue values (owners, runbook and dashboard URLs).
