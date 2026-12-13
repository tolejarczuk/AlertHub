using AlertHub.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace AlertHub.Infrastructure.Persistence;

public sealed class AuditRepository(AlertHubDbContext db)
{
    public async Task AddAsync(
        string actor,
        string action,
        string objectType,
        Guid objectId,
        string? before,
        string? after,
        DateTimeOffset now,
        CancellationToken cancellationToken = default
    ) =>
        await db.AuditLog.AddAsync(
            new AuditLogEntity
            {
                Id = Guid.NewGuid(),
                Actor = actor,
                Action = action,
                ObjectType = objectType,
                ObjectId = objectId,
                Before = before,
                After = after,
                CreatedAt = now,
            },
            cancellationToken
        );

    public async Task<IReadOnlyList<AuditLogEntity>> ListAsync(
        int limit,
        CancellationToken cancellationToken = default
    ) =>
        await db
            .AuditLog.OrderByDescending(entry => entry.CreatedAt)
            .Take(Math.Clamp(limit, 1, 200))
            .ToListAsync(cancellationToken);
}
