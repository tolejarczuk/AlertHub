namespace AlertHub.Infrastructure.Persistence.Entities;

public sealed class SourceEventEntity
{
    public Guid EventId { get; set; }

    public string SchemaVersion { get; set; } = "";

    public string Source { get; set; } = "";

    public string SourceEventId { get; set; } = "";

    public string EventType { get; set; } = "";

    public DateTimeOffset SourceTimestamp { get; set; }

    public DateTimeOffset ReceivedAt { get; set; }

    public string Service { get; set; } = "";

    public string? Component { get; set; }

    public string Environment { get; set; } = "";

    public string? Host { get; set; }

    public string TriggerKey { get; set; } = "";

    public string TriggerName { get; set; } = "";

    public string FailureClass { get; set; } = "";

    public string? SeverityRaw { get; set; }

    public string TagsJson { get; set; } = "{}";

    public string EvidenceSummary { get; set; } = "";

    public string? EvidenceDetailsJson { get; set; }

    public string? ZabbixEventUrl { get; set; }

    public string? RunbookUrl { get; set; }

    public string? PayloadHash { get; set; }

    public string? RawPayload { get; set; }
}
