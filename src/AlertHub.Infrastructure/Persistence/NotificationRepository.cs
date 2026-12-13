using AlertHub.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace AlertHub.Infrastructure.Persistence;

public sealed class NotificationRepository(AlertHubDbContext db)
{
    public async Task<bool> HasSentAsync(string idempotencyKey, CancellationToken cancellationToken = default) =>
        await db.Notifications.AnyAsync(
            notification =>
                notification.IdempotencyKey == idempotencyKey && notification.Status == NotificationStatus.Sent,
            cancellationToken
        );

    public async Task<NotificationEntity> UpsertAsync(
        NotificationEntity notification,
        CancellationToken cancellationToken = default
    )
    {
        var existing = await db.Notifications.FirstOrDefaultAsync(
            candidate => candidate.IdempotencyKey == notification.IdempotencyKey,
            cancellationToken
        );

        if (existing is null)
        {
            await db.Notifications.AddAsync(notification, cancellationToken);
            return notification;
        }

        existing.Status = notification.Status;
        existing.SentAt = notification.SentAt;
        existing.Error = notification.Error;
        existing.ProviderResponse = notification.ProviderResponse;
        existing.Payload = notification.Payload;
        existing.CreatedAt = notification.CreatedAt;
        return existing;
    }

    public async Task<IReadOnlyList<NotificationEntity>> ListByIncidentAsync(
        Guid incidentId,
        CancellationToken cancellationToken = default
    ) =>
        await db
            .Notifications.Where(notification => notification.IncidentId == incidentId)
            .OrderBy(notification => notification.CreatedAt)
            .ToListAsync(cancellationToken);
}
