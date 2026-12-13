namespace AlertHub.Infrastructure.Persistence.Entities;

public sealed class OutboxEntity
{
    public Guid Id { get; set; }

    public string AggregateType { get; set; } = "source-event";

    public Guid AggregateId { get; set; }

    public string EventType { get; set; } = "source-event.received";

    public string Payload { get; set; } = "";

    public string Status { get; set; } = "pending";

    public int Attempts { get; set; }

    public DateTimeOffset NextAttemptAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? ProcessingStartedAt { get; set; }

    public DateTimeOffset? ProcessedAt { get; set; }

    public string? LastError { get; set; }
}

public static class OutboxStatus
{
    public const string Pending = "pending";
    public const string Processing = "processing";
    public const string Processed = "processed";
    public const string Failed = "failed";
}
