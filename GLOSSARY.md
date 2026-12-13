# Alert Hub

Alert Hub is the response layer between Yamabiko's monitoring sources and its engineers: it turns monitoring signals into incidents, and incidents into actionable notifications.

## Language

### Signals and ownership

**Source event**:
A raw signal received from a monitoring source, either Zabbix or a probe.
_Avoid_: alert, message, trigger

**Incident**:
The unit of response, created from one or more source events; it carries priority, state, owner and timeline.
_Avoid_: alert, ticket, problem, case

**Notification**:
A delivery of an incident to a channel such as Teams or email. The Teams card is the rendering of a notification.
_Avoid_: alert, message

**Alert**:
Not a domain term. Use *source event*, *incident* or *notification*. Kept only in proper names (Alert Hub, #alerts).

**Check**:
An abstract verification of a system, owned by exactly one collector.
_Avoid_: monitor, test

**Probe**:
A check implemented and scheduled by AlertHub.Probes. Zabbix trigger checks are not probes.
_Avoid_: monitor, sensor

**Probe result**:
The outcome of a probe: *ok*, *fail* (the target failed the check) or *error* (the probe itself could not run). An error is never reported as a target failure.
_Avoid_: status, alarm

**Canary**:
A synthetic log line emitted through a pipeline solely to prove that the pipeline delivers logs end to end.
_Avoid_: test log, heartbeat

**Collector**:
The single owner of a check: Zabbix or the probe runner.
_Avoid_: source (a source is the origin of a source event)

**Service**:
An entry in the service catalogue that groups checks, ownership and response context for something engineers operate.
_Avoid_: system, app, application

**Service catalogue**:
The versioned source of ownership and response context: owner, backup owner, impact, first action, runbook.
_Avoid_: CMDB, inventory

### Incidents

**Fingerprint**:
The stable identity of a condition, used to group source events into one incident.
_Avoid_: hash, dedupe key

**Deduplication**:
Grouping source events with the same fingerprint into the open incident instead of creating a new one.
_Avoid_: suppression, throttling

**Suppression**:
A deliberate decision not to notify about an incident, always with a recorded reason.
_Avoid_: silence, mute

**Inhibition**:
Suppression of a child incident's notifications while a parent incident is active; the child remains visible.
_Avoid_: suppression (when inhibition is meant)

**Maintenance window**:
A planned period during which matching incidents are suppressed.
_Avoid_: downtime, silence

**Snooze**:
A time-boxed suppression requested by a responder for a specific incident.
_Avoid_: mute, silence

**Recovery**:
A source event indicating that the condition behind an incident has ended.
_Avoid_: resolve, close

**Resolve**:
The incident state in which the condition is no longer active, reached automatically from recovery or manually with a reason.
_Avoid_: close, fix

**Close**:
The terminal, immutable state reached after the quiet period following resolution.
_Avoid_: resolve, archive

**Reopen**:
Returning a resolved incident to the active state when a new matching source event arrives before it closes.

**Replay**:
Re-sending recorded source events through the ingest path to reproduce a decision without contacting the original source.
_Avoid_: resend, retry

**Audit record**:
An immutable record of a state-changing action, with actor, timestamp, object and before/after values.
_Avoid_: log, history

**Flapping**:
A condition whose state changes repeatedly in a short window.
_Avoid_: noisy, unstable

### Priority and response

**Priority**:
The P1–P4 classification of an incident, computed by rules from impact, tier, environment and failure class, with the matched rule and reason recorded.
_Avoid_: severity, urgency, level

**Severity**:
The raw severity reported by Zabbix. An input to priority, never a substitute for it.
_Avoid_: priority

**Failure class**:
The kind of failure an incident represents: data flow, availability, capacity, security, backup, certificate, delivery or info.
_Avoid_: category, type

**Tier**:
The criticality of a service in the catalogue (1–3).
_Avoid_: priority, level

**Actionable**:
An incident that tells a responder what is affected, why it matters and what to do first. Established by responder feedback, not asserted.
_Avoid_: useful, relevant

### Evaluation

**Detected at**:
The moment the first source event indicates the failure.

**Notified at**:
The moment the first notification was successfully delivered.

**Acknowledged at**:
The moment a responder acknowledged the incident.

**Assessed at**:
The moment a responder recorded an assessment, if one was recorded.

**Actionable ratio**:
The share of assessed incidents that responders marked actionable.

**Coverage**:
The share of in-scope failure scenarios that produced an incident in controlled tests.
