using AlertHub.Core.Model;

namespace AlertHub.Core.Notifications;

public sealed record ActionableNotification
{
    public required string IncidentId { get; init; }

    public required Priority Priority { get; init; }

    public required string Title { get; init; }

    public required string Service { get; init; }

    public required string Impact { get; init; }

    public required DateTimeOffset Since { get; init; }

    public TimeSpan Age { get; init; }

    public required string Evidence { get; init; }

    public required string FirstAction { get; init; }

    public required string Owner { get; init; }

    public string? BackupOwner { get; init; }

    public string? RunbookUrl { get; init; }

    public required string IncidentUrl { get; init; }

    public required NotificationKind Kind { get; init; }

    public string? Note { get; init; }

    public TimeSpan? Duration { get; init; }

    public int OccurrenceCount { get; init; } = 1;

    public string? PolicyVersion { get; init; }
}

public sealed record NotificationSendResult(bool Succeeded, string? Error = null, string? ProviderResponse = null);

public interface INotificationSender
{
    string Channel { get; }

    Task<NotificationSendResult> SendAsync(
        ActionableNotification notification,
        CancellationToken cancellationToken = default
    );
}
