using AlertHub.Core.Model;

namespace AlertHub.Infrastructure.Ingest;

public static class ZabbixEventMapper
{
    public static SourceEvent Map(ZabbixEventPayload payload, DateTimeOffset receivedAt)
    {
        var sourceEventId = Require(payload.EventId, "event_id");
        var eventName = Require(payload.EventName, "event_name");
        var host = Require(payload.Host, "host");

        var service = Require(Tag(payload, "service"), "tag 'service'");
        var environmentText = Tag(payload, "env") ?? Tag(payload, "environment");
        if (!AlertEnumText.TryParseEnvironment(environmentText, out var environment))
        {
            throw new IngestValidationException(
                $"Tag 'env' must be one of prod, staging, test or dev (got '{environmentText ?? "null"}')."
            );
        }

        var failureClassText = Require(Tag(payload, "failure_class"), "tag 'failure_class'");
        if (!AlertEnumText.TryParseFailureClass(failureClassText, out var failureClass))
        {
            throw new IngestValidationException($"Unknown failure_class '{failureClassText}'.");
        }

        var eventType = payload.EventType?.Trim().ToLowerInvariant() switch
        {
            "recovery" => SourceEventType.Recovery,
            null or "" or "problem" => SourceEventType.Problem,
            _ => throw new IngestValidationException(
                $"Unknown event_type '{payload.EventType}'; expected problem or recovery."
            ),
        };

        var triggerKey = payload.TriggerKey ?? Tag(payload, "trigger_key") ?? eventName;
        var sourceTimestamp = payload.Clock is null
            ? receivedAt
            : DateTimeOffset.FromUnixTimeSeconds(payload.Clock.Value);

        return new SourceEvent
        {
            SchemaVersion = "1.0",
            Source = "zabbix",
            SourceEventId = sourceEventId,
            EventType = eventType,
            SourceTimestamp = sourceTimestamp,
            ReceivedAt = receivedAt,
            Service = service,
            Component = Tag(payload, "component"),
            Environment = environment,
            Host = host,
            TriggerKey = triggerKey,
            TriggerName = eventName,
            FailureClass = failureClass,
            SeverityRaw = payload.Severity,
            Tags = payload.Tags,
            Evidence = new Evidence(payload.EvidenceSummary ?? eventName),
            Links = new SourceLinks(payload.ZabbixUrl, Tag(payload, "runbook")),
        };
    }

    private static string? Tag(ZabbixEventPayload payload, string key) =>
        payload.Tags.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    private static string Require(string? value, string field) =>
        string.IsNullOrWhiteSpace(value)
            ? throw new IngestValidationException($"Missing required field {field}.")
            : value.Trim();
}
