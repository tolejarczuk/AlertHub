# Zabbix 8.0 webhook setup

The live Zabbix is **8.0.0**, not the 7.4.6 assumed by the Sprint 2 design. Zabbix 8.0 webhook JavaScript provides `hmac('sha256', key, data)`, so the media type can sign the exact body it sends.

## Media type parameters

| Parameter | Value |
|---|---|
| `url` | `http://<alert-hub-host>:8080/api/v1/ingest/zabbix` |
| `secret` | The `AlertHub:Hmac:Secret` value (use a secret user macro) |
| `event_id` | `{EVENT.ID}` - confirm the recovery macro during the spike |
| `event_name` | `{EVENT.NAME}` |
| `event_value` | `{EVENT.VALUE}` (1 = problem, 0 = recovery) |
| `host` | `{HOST.HOST}` |
| `severity` | `{EVENT.SEVERITY}` |
| `clock` | `{EVENT.CLOCK}` |
| `tags_json` | `{EVENT.TAGSJSON}` |
| `trigger_key` | `{EVENT.OBJECTID}`, or a `trigger_key` tag when the trigger name can change |
| `evidence_summary` | `{EVENT.NAME}`, or an operational-data field |
| `zabbix_url` | `{$ZABBIX.URL}/tr_events.php?eventid={EVENT.ID}` |

The event tags must include `service`, `env` and `failure_class`. `component` is optional. The catalogue uses the service key; the environment must be `prod`, `staging`, `test` or `dev`.

## Webhook script

```js
var params = JSON.parse(value);

var rawTags = JSON.parse(params.tags_json || '[]');
var tags = {};
for (var i = 0; i < rawTags.length; i++) {
    tags[rawTags[i].tag] = rawTags[i].value;
}

var eventType = String(params.event_value) === '1' ? 'problem' : 'recovery';

var body = JSON.stringify({
    event_id: params.event_id,
    event_type: eventType,
    event_name: params.event_name,
    host: params.host,
    severity: params.severity,
    clock: Number(params.clock),
    tags: tags,
    trigger_key: params.trigger_key,
    evidence_summary: params.evidence_summary,
    zabbix_url: params.zabbix_url
});

var timestamp = new Date().toISOString();
var signature = hmac('sha256', params.secret, timestamp + '\n' + body);

var request = new CurlHttpRequest();
request.AddHeader('Content-Type: application/json');
request.AddHeader('X-AlertHub-Timestamp: ' + timestamp);
request.AddHeader('X-AlertHub-Signature: sha256=' + signature);
var response = request.Post(params.url, body);

if (request.Status !== 200 && request.Status !== 202) {
    throw 'Alert Hub returned ' + request.Status + ': ' + response;
}

return 'OK';
```

## Test item and trigger

Use a harmless test item, not a production trigger:

1. Create a trapper item `alerthub.test` on a test host.
2. Create a trigger `last(/<host>/alerthub.test)=1`, tagged with
   `service=portal`, `env=prod`, `component=ingress`, `failure_class=data_flow`,
   and `trigger_key=alerthub.test`.
3. Create an action that sends to the test user and the webhook media type for
   problem and recovery.
4. Send `1` with `zabbix_sender`; expect `202`, a P1 incident and a card.
5. Send `0`; expect the same incident to resolve and a recovery card.
6. Disable or delete the test item after the sprint.

## If HMAC cannot be computed

The Zabbix 8.0 path above should work. If a future Zabbix version drops `hmac`,
the documented fallback is a scoped bearer token over TLS plus a source-IP
allowlist. That is weaker than HMAC and must be recorded as a reduced-assurance
deviation, not silently adopted.
