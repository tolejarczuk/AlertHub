using AlertHub.Core.Abstractions;
using AlertHub.Core.Model;

namespace AlertHub.Core.Incidents;

public sealed class IncidentProcessor
{
    private readonly PriorityEngine _priorityEngine;
    private readonly ServiceCatalogue _catalogue;
    private readonly IClock _clock;

    public IncidentProcessor(PriorityEngine priorityEngine, ServiceCatalogue catalogue, IClock clock)
    {
        _priorityEngine = priorityEngine;
        _catalogue = catalogue;
        _clock = clock;
    }

    public IncidentOutcome Process(
        SourceEvent sourceEvent,
        Incident? activeIncident,
        Incident? resolvedWithinCloseWindow
    )
    {
        var now = _clock.UtcNow;

        if (sourceEvent.EventType == SourceEventType.Recovery)
        {
            return ProcessRecovery(activeIncident, now);
        }

        var service = _catalogue.Find(sourceEvent.Service);
        var decision = _priorityEngine.Evaluate(PriorityContext.From(sourceEvent, service));
        var fingerprint = FingerprintCalculator.Compute(sourceEvent);

        if (activeIncident is not null)
        {
            activeIncident.RecordOccurrence(sourceEvent, now);
            activeIncident.ApplyEnrichment(service);
            var change = activeIncident.ApplyPriority(decision, now);
            var shouldNotify = change is PriorityChange.Escalated && activeIncident.CanNotify(activeIncident.Priority);

            return new IncidentOutcome(
                activeIncident,
                shouldNotify,
                shouldNotify ? NotificationKind.Escalation : null,
                change is PriorityChange.Escalated ? "escalated" : "occurrence"
            );
        }

        if (resolvedWithinCloseWindow is not null)
        {
            resolvedWithinCloseWindow.Reopen(now, "new source event within the close window");
            resolvedWithinCloseWindow.RecordOccurrence(sourceEvent, now);
            resolvedWithinCloseWindow.ApplyEnrichment(service);
            resolvedWithinCloseWindow.ApplyPriority(decision, now);

            var shouldNotify = resolvedWithinCloseWindow.CanNotify(resolvedWithinCloseWindow.Priority);
            return new IncidentOutcome(
                resolvedWithinCloseWindow,
                shouldNotify,
                shouldNotify ? NotificationKind.Reopened : null,
                "reopened"
            );
        }

        var incident = Incident.Open(sourceEvent, fingerprint, decision, service, now);
        var notify = incident.CanNotify(incident.Priority);
        return new IncidentOutcome(incident, notify, notify ? NotificationKind.Problem : null, "created");
    }

    private static IncidentOutcome ProcessRecovery(Incident? activeIncident, DateTimeOffset now)
    {
        if (activeIncident is null)
        {
            return new IncidentOutcome(null, false, null, "recovery for unknown incident");
        }

        var wasNotified = activeIncident.NotifiedAt is not null;
        var notify = wasNotified && activeIncident.Priority is Priority.P1 or Priority.P2;
        var resolved = activeIncident.Resolve("zabbix", now, "recovery event");

        return new IncidentOutcome(
            activeIncident,
            resolved && notify,
            resolved && notify ? NotificationKind.Recovery : null,
            resolved ? "recovered" : "already resolved"
        );
    }
}
