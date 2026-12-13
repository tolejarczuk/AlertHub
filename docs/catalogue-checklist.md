# Catalogue and integration checklist

The new code is in place; the following values are still placeholders or need a
real target. Fill them before the demo/pilot and record who confirmed them.

## Service catalogue (`config/services.yaml`)

For each of `portal`, `log-pipeline`, `backup-chain`, `mongodb-prod`, `mssql`,
`vpn`, `iot` and `alert-hub-probes`, replace:

| Field | Current state | Needed |
|---|---|---|
| `owner` | `t.olejarczuk` | Confirm the accountable owner |
| `backup_owner` | `infra-backup` | A real backup owner |
| `impact` | Generic but accurate | Confirm the customer/internal impact |
| `first_action` | Generic | The first action a responder should actually take |
| `runbook_url` | `https://runbooks.example/...` | Real runbook URL |
| `dashboard_url` | `https://dashboards.example/...` | Real dashboard URL |
| `tier` | 1, 1, 1, 1, 1, 2, 1, 3 | Confirm with the manager |
| `customer_impact` | portal/mongo true | Confirm |
| `data_loss_risk` | backup/mongo true | Confirm |

The `alert-hub-probes` service is the synthetic service used for probe errors;
it should stay tier 3 with no customer impact.

## Probe targets (`config/probes.yaml`)

The MQTT flow probe is enabled locally against Mosquitto. The other three are
disabled until these exist:

| Probe | Needed |
|---|---|
| `portal-mqtt-flow` (real) | Broker URL, subscribe-only credentials, the topic, TLS/CA |
| `log-pipeline-freshness` | SigNoz URL + read API token; how a canary log line can enter the real pipeline; the canary source name |
| `backup-chain-age` | Manifest host/path; read-only SSH key or a mounted copy; the RPO threshold |
| `mongodb-prod-replica` | Read-only Mongo connection URI; TLS/CA; the replica-set name |

The local Mosquitto is anonymous and test-only. Do not point a real probe at an
anonymous broker.

## Zitadel

Create the project `AlertHub`, the SPA app `AlertHub-SPA` (User Agent, PKCE,
redirect `http://localhost:4200/auth/callback`), the API app `AlertHub-API`, and
the roles `viewer`, `responder`, `admin`, `auditor`. Enable project-role
assertion and assign the roles to the demo users. Then set the authority, SPA
client ID and API audience in the console/API configuration.

Until then the console uses the `X-AlertHub-Actor` dev header. That is not
authentication.

## Teams

Create a test channel and a Workflows webhook. Set:

```text
AlertHub__Notifications__Mode=teams
AlertHub__Notifications__TeamsWebhookUrl=<webhook>
```

Validate the card on desktop and mobile. Keep the file sink running as the
fallback until the Teams path is proven.

## Zabbix

Create the harmless `alerthub.test` trapper item and trigger with the tags
`service=portal`, `env=prod`, `component=ingress`, `failure_class=data_flow` and
`trigger_key=alerthub.test`. Configure the webhook media type from
`docs/zabbix-webhook.md`. Disable/remove the test item after the sprint.

The API poller is already live with a read-only token. Confirm:

- [ ] The token's role can call `problem.get` and `event.get` and see all hosts.
- [ ] The fallback map (`target` -> service, host prefix -> env, `scope` ->
      failure_class, `performance` -> `capacity`) matches the team's intent.
- [ ] The 7 currently untagged triggers are either tagged (`vpn` and `aws-iot`
      need a failure class; the Hangfire job needs a service and failure class)
      or intentionally left out.
- [ ] `mssql`, `vpn` and `iot` have real owner, runbook and dashboard values.

## Demo readiness

- [ ] `docker compose down -v` and a clean `up -d --build`
- [ ] Publisher running (`mqtt-test` profile)
- [ ] Real catalogue values in place
- [ ] Zabbix test item and media type enabled
- [ ] Teams test channel, or the file sink acknowledged as the fallback
- [ ] Actor name set in the console dev bar
- [ ] Evaluation export checked for secrets under real service data
