using System.Text.Json;
using AlertHub.Core.Abstractions;
using AlertHub.Core.Model;
using AlertHub.Core.Probes;
using AlertHub.Infrastructure.Persistence;
using AlertHub.Infrastructure.Persistence.Entities;
using AlertHub.Infrastructure.Serialization;
using Microsoft.EntityFrameworkCore;

namespace AlertHub.Infrastructure.Ingest;

public sealed record ProbeIngestOutcome(IReadOnlyList<Guid> EventIds, string Status);

public sealed class ProbeIngestService(
    AlertHubDbContext db,
    SourceEventRepository sourceEvents,
    OutboxRepository outbox,
    IClock clock
)
{
    private const string ProbeServiceKey = "alert-hub-probes";

    public async Task<ProbeIngestOutcome> IngestAsync(
        ProbeResult result,
        string rawBody,
        string payloadHash,
        CancellationToken cancellationToken = default
    )
    {
        var now = clock.UtcNow;
        var probe = await db.Probes.FirstOrDefaultAsync(
            candidate => candidate.ProbeId == result.ProbeId,
            cancellationToken
        );

        var wasFailing = probe?.LastStatus is "fail" or "error";
        var wasError = probe?.LastStatus == "error";
        var events = BuildEvents(result, wasFailing, wasError);

        var eventIds = new List<Guid>();
        var duplicates = 0;

        foreach (var probeEvent in events)
        {
            var sourceEventId = $"{result.ProbeId}:{result.ObservedAt:O}:{probeEvent.Kind}";
            var existing = await sourceEvents.FindAsync("probe", sourceEventId, cancellationToken);
            if (existing is not null)
            {
                duplicates++;
                continue;
            }

            var sourceEvent = new SourceEvent
            {
                SchemaVersion = "1.0",
                Source = "probe",
                SourceEventId = sourceEventId,
                EventType = probeEvent.EventType,
                SourceTimestamp = result.ObservedAt,
                ReceivedAt = now,
                Service = probeEvent.Service,
                Component = result.Component,
                Environment = result.Environment,
                Host = result.Target,
                TriggerKey = result.ProbeId,
                TriggerName = probeEvent.TriggerName,
                FailureClass = probeEvent.FailureClass,
                SeverityRaw = null,
                Tags = BuildTags(result, probeEvent),
                Evidence = probeEvent.Evidence,
                Links = null,
                PayloadHash = payloadHash,
            };

            await sourceEvents.AddAsync(
                SourceEventMapper.ToEntity(sourceEvent, rawBody, payloadHash),
                cancellationToken
            );
            await outbox.AddAsync(
                new OutboxEntity
                {
                    Id = Guid.NewGuid(),
                    AggregateType = "source-event",
                    AggregateId = sourceEvent.EventId,
                    EventType = "source-event.received",
                    Payload = JsonSerializer.Serialize(sourceEvent, AlertHubJson.Options),
                    Status = OutboxStatus.Pending,
                    CreatedAt = now,
                    NextAttemptAt = now,
                },
                cancellationToken
            );
            eventIds.Add(sourceEvent.EventId);
        }

        if (probe is null)
        {
            probe = new ProbeEntity { ProbeId = result.ProbeId };
            db.Probes.Add(probe);
        }

        probe.Target = result.Target;
        probe.ServiceKey = result.Service;
        probe.LastStatus = result.Status switch
        {
            ProbeStatus.Ok => "ok",
            ProbeStatus.Fail => "fail",
            ProbeStatus.Error => "error",
            _ => "unknown",
        };
        if (result.Status == ProbeStatus.Ok)
        {
            probe.LastSuccessAt = result.ObservedAt;
        }

        probe.LastResult = JsonSerializer.Serialize(ProbeResultPayload.From(result), AlertHubJson.Options);

        await db.SaveChangesAsync(cancellationToken);

        return new ProbeIngestOutcome(
            eventIds,
            eventIds.Count > 0 ? "accepted"
                : duplicates > 0 ? "duplicate"
                : "ok"
        );
    }

    private static List<ProbeEvent> BuildEvents(ProbeResult result, bool wasFailing, bool wasError)
    {
        var events = new List<ProbeEvent>();

        if (wasFailing && result.Status == ProbeStatus.Ok)
        {
            events.Add(TargetRecovery(result));
        }

        if (wasError && result.Status != ProbeStatus.Error)
        {
            events.Add(ProbeErrorRecovery(result));
        }

        switch (result.Status)
        {
            case ProbeStatus.Ok:
                break;

            case ProbeStatus.Fail:
                events.Add(TargetFailure(result));
                break;

            case ProbeStatus.Error:
                events.Add(ProbeError(result));
                break;
        }

        return events;
    }

    private static ProbeEvent TargetFailure(ProbeResult result) =>
        new(
            "target-failure",
            SourceEventType.Problem,
            result.Service,
            result.FailureClass,
            result.DisplayName,
            result.Evidence
        );

    private static ProbeEvent TargetRecovery(ProbeResult result) =>
        new(
            "target-recovery",
            SourceEventType.Recovery,
            result.Service,
            result.FailureClass,
            result.DisplayName,
            new Evidence($"Probe recovered: {result.Evidence.Summary}", result.Evidence.Details)
        );

    private static ProbeEvent ProbeError(ProbeResult result) =>
        new(
            "probe-error",
            SourceEventType.Problem,
            ProbeServiceKey,
            FailureClass.Availability,
            $"Probe {result.ProbeId} cannot run",
            new Evidence($"Probe error: {result.Evidence.Summary}", result.Evidence.Details)
        );

    private static ProbeEvent ProbeErrorRecovery(ProbeResult result) =>
        new(
            "probe-error-recovery",
            SourceEventType.Recovery,
            ProbeServiceKey,
            FailureClass.Availability,
            $"Probe {result.ProbeId} cannot run",
            new Evidence($"Probe can run again; target result: {result.Status}.", result.Evidence.Details)
        );

    private static Dictionary<string, string> BuildTags(ProbeResult result, ProbeEvent probeEvent)
    {
        var tags = new Dictionary<string, string>
        {
            ["service"] = probeEvent.Service,
            ["env"] = result.Environment.ToWire(),
            ["failure_class"] = probeEvent.FailureClass.ToWire(),
            ["probe_id"] = result.ProbeId,
            ["probe_status"] = result.Status.ToString().ToLowerInvariant(),
            ["target"] = result.Target,
        };

        if (!string.IsNullOrWhiteSpace(result.Component))
        {
            tags["component"] = result.Component;
        }

        return tags;
    }

    private sealed record ProbeEvent(
        string Kind,
        SourceEventType EventType,
        string Service,
        FailureClass FailureClass,
        string TriggerName,
        Evidence Evidence
    );
}
