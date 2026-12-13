namespace AlertHub.Infrastructure.Persistence.Entities;

public sealed class IncidentEntity
{
    public Guid Id { get; set; }

    public int Number { get; set; }

    public string Fingerprint { get; set; } = "";

    public string ServiceKey { get; set; } = "";

    public string ServiceDisplayName { get; set; } = "";

    public string? Component { get; set; }

    public string Environment { get; set; } = "";

    public string Priority { get; set; } = "";

    public string PriorityReason { get; set; } = "";

    public string MatchedRule { get; set; } = "";

    public string State { get; set; } = "";

    public string Title { get; set; } = "";

    public string Impact { get; set; } = "";

    public string FirstAction { get; set; } = "";

    public string Owner { get; set; } = "";

    public string? BackupOwner { get; set; }

    public string? RunbookUrl { get; set; }

    public string? DashboardUrl { get; set; }

    public string TriggerName { get; set; } = "";

    public string? Host { get; set; }

    public string EvidenceSummary { get; set; } = "";

    public DateTimeOffset FirstSeen { get; set; }

    public DateTimeOffset LastSeen { get; set; }

    public DateTimeOffset OpenedAt { get; set; }

    public DateTimeOffset? NotifiedAt { get; set; }

    public DateTimeOffset? AcknowledgedAt { get; set; }

    public DateTimeOffset? ResolvedAt { get; set; }

    public DateTimeOffset? ClosedAt { get; set; }

    public DateTimeOffset? AssessedAt { get; set; }

    public int OccurrenceCount { get; set; }

    public Guid? ParentIncidentId { get; set; }

    public string? SuppressionReason { get; set; }

    public string PolicyVersion { get; set; } = "";

    public List<Guid> SourceEventIds { get; set; } = [];

    public string TimelineJson { get; set; } = "[]";
}
