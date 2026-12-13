using AlertHub.Core.Model;

namespace AlertHub.Api.Contracts;

public sealed record IncidentSummaryDto(
    string Id,
    string Title,
    string Service,
    string ServiceDisplayName,
    string? Component,
    string Environment,
    string Priority,
    string State,
    string Impact,
    string FirstAction,
    string? BackupOwner,
    string? RunbookUrl,
    string EvidenceSummary,
    string Owner,
    DateTimeOffset FirstSeen,
    DateTimeOffset LastSeen,
    DateTimeOffset? NotifiedAt,
    DateTimeOffset? AcknowledgedAt,
    DateTimeOffset? ResolvedAt,
    int OccurrenceCount
);

public sealed record IncidentDetailDto(
    string Id,
    string Title,
    string Service,
    string ServiceDisplayName,
    string? Component,
    string Environment,
    string Priority,
    string PriorityReason,
    string MatchedRule,
    string State,
    string Impact,
    string FirstAction,
    string Owner,
    string? BackupOwner,
    string? RunbookUrl,
    string? DashboardUrl,
    string TriggerName,
    string? Host,
    string EvidenceSummary,
    DateTimeOffset FirstSeen,
    DateTimeOffset LastSeen,
    DateTimeOffset OpenedAt,
    DateTimeOffset? NotifiedAt,
    DateTimeOffset? AcknowledgedAt,
    DateTimeOffset? ResolvedAt,
    DateTimeOffset? ClosedAt,
    DateTimeOffset? AssessedAt,
    int OccurrenceCount,
    string PolicyVersion,
    IReadOnlyList<IncidentTransition> Timeline,
    IReadOnlyList<SourceEventDto> SourceEvents,
    IReadOnlyList<NotificationDto> Notifications
);

public sealed record SourceEventDto(
    Guid EventId,
    string Source,
    string SourceEventId,
    string EventType,
    DateTimeOffset SourceTimestamp,
    DateTimeOffset ReceivedAt,
    string Service,
    string? Component,
    string Environment,
    string? Host,
    string TriggerKey,
    string TriggerName,
    string FailureClass,
    string? SeverityRaw,
    string EvidenceSummary
);

public sealed record NotificationDto(
    Guid Id,
    string Channel,
    string Kind,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? SentAt,
    string? Error
);

public sealed record AckRequest(string? Note);

public sealed record ResolveRequest(string? Reason);

public sealed record FeedbackRequest(string Verdict, string? Reason);

public sealed record AckResponseDto(
    string IncidentId,
    string State,
    string AcknowledgedBy,
    DateTimeOffset? AcknowledgedAt
);

public sealed record ResolveResponseDto(string IncidentId, string State, DateTimeOffset? ResolvedAt);

public sealed record FeedbackResponseDto(string IncidentId, string Verdict, DateTimeOffset? AssessedAt);

public sealed record AuditEntryDto(
    Guid Id,
    string Actor,
    string Action,
    string ObjectType,
    Guid ObjectId,
    string? Before,
    string? After,
    DateTimeOffset CreatedAt
);

public sealed record IngestResponseDto(Guid? EventId, string Status);

public sealed record ServiceDto(
    string Key,
    string DisplayName,
    int Tier,
    string Environment,
    string Owner,
    string BackupOwner,
    string Impact,
    string FirstAction,
    string RunbookUrl,
    string DashboardUrl,
    IReadOnlyList<string> Dependencies,
    IReadOnlyList<string> Tags,
    bool CustomerImpact,
    bool DataLossRisk
);

public sealed record ProbeStatusDto(
    string ProbeId,
    string DisplayName,
    string Service,
    string? Component,
    string Type,
    string Environment,
    string Target,
    string Interval,
    bool Enabled,
    string? LastStatus,
    DateTimeOffset? LastSuccessAt,
    string? LastResult
);
