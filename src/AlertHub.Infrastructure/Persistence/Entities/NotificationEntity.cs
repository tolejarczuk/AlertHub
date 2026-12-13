namespace AlertHub.Infrastructure.Persistence.Entities;

public sealed class NotificationEntity
{
    public Guid Id { get; set; }

    public Guid IncidentId { get; set; }

    public string Channel { get; set; } = "";

    public string Kind { get; set; } = "";

    public string Status { get; set; } = "";

    public string IdempotencyKey { get; set; } = "";

    public string Payload { get; set; } = "";

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? SentAt { get; set; }

    public string? Error { get; set; }

    public string? ProviderResponse { get; set; }
}

public static class NotificationStatus
{
    public const string Sent = "sent";
    public const string Failed = "failed";
}
