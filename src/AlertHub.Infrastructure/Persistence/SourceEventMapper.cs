using System.Text.Json;
using AlertHub.Core.Model;
using AlertHub.Infrastructure.Persistence.Entities;
using AlertHub.Infrastructure.Serialization;

namespace AlertHub.Infrastructure.Persistence;

public static class SourceEventMapper
{
    public static SourceEventEntity ToEntity(SourceEvent sourceEvent, string rawPayload, string payloadHash) =>
        new()
        {
            EventId = sourceEvent.EventId,
            SchemaVersion = sourceEvent.SchemaVersion,
            Source = sourceEvent.Source,
            SourceEventId = sourceEvent.SourceEventId,
            EventType = sourceEvent.EventType.ToString().ToLowerInvariant(),
            SourceTimestamp = sourceEvent.SourceTimestamp,
            ReceivedAt = sourceEvent.ReceivedAt,
            Service = sourceEvent.Service,
            Component = sourceEvent.Component,
            Environment = sourceEvent.Environment.ToWire(),
            Host = sourceEvent.Host,
            TriggerKey = sourceEvent.TriggerKey,
            TriggerName = sourceEvent.TriggerName,
            FailureClass = sourceEvent.FailureClass.ToWire(),
            SeverityRaw = sourceEvent.SeverityRaw,
            TagsJson = JsonSerializer.Serialize(sourceEvent.Tags, AlertHubJson.Options),
            EvidenceSummary = sourceEvent.Evidence.Summary,
            EvidenceDetailsJson = sourceEvent.Evidence.Details is null
                ? null
                : JsonSerializer.Serialize(sourceEvent.Evidence.Details, AlertHubJson.Options),
            ZabbixEventUrl = sourceEvent.Links?.ZabbixEvent,
            RunbookUrl = sourceEvent.Links?.Runbook,
            PayloadHash = payloadHash,
            RawPayload = rawPayload,
        };

    public static SourceEvent ToDomain(SourceEventEntity entity) =>
        new()
        {
            EventId = entity.EventId,
            SchemaVersion = entity.SchemaVersion,
            Source = entity.Source,
            SourceEventId = entity.SourceEventId,
            EventType = entity.EventType.Equals("recovery", StringComparison.OrdinalIgnoreCase)
                ? SourceEventType.Recovery
                : SourceEventType.Problem,
            SourceTimestamp = entity.SourceTimestamp,
            ReceivedAt = entity.ReceivedAt,
            Service = entity.Service,
            Component = entity.Component,
            Environment = AlertEnumText.TryParseEnvironment(entity.Environment, out var environment)
                ? environment
                : throw new InvalidOperationException($"Unknown environment '{entity.Environment}'."),
            Host = entity.Host,
            TriggerKey = entity.TriggerKey,
            TriggerName = entity.TriggerName,
            FailureClass = AlertEnumText.TryParseFailureClass(entity.FailureClass, out var failureClass)
                ? failureClass
                : throw new InvalidOperationException($"Unknown failure class '{entity.FailureClass}'."),
            SeverityRaw = entity.SeverityRaw,
            Tags = JsonSerializer.Deserialize<Dictionary<string, string>>(entity.TagsJson, AlertHubJson.Options)
                ?? new Dictionary<string, string>(),
            Evidence = new Evidence(
                entity.EvidenceSummary,
                string.IsNullOrWhiteSpace(entity.EvidenceDetailsJson)
                    ? null
                    : JsonSerializer.Deserialize<Dictionary<string, string>>(
                        entity.EvidenceDetailsJson,
                        AlertHubJson.Options
                    )
            ),
            Links = new SourceLinks(entity.ZabbixEventUrl, entity.RunbookUrl),
            PayloadHash = entity.PayloadHash,
        };
}
