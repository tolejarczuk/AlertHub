using AlertHub.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace AlertHub.Infrastructure.Persistence;

public sealed class SourceEventRepository(AlertHubDbContext db)
{
    public async Task<SourceEventEntity?> FindAsync(
        string source,
        string sourceEventId,
        CancellationToken cancellationToken = default
    ) =>
        await db.SourceEvents.FirstOrDefaultAsync(
            sourceEvent => sourceEvent.Source == source && sourceEvent.SourceEventId == sourceEventId,
            cancellationToken
        );

    public async Task AddAsync(SourceEventEntity sourceEvent, CancellationToken cancellationToken = default) =>
        await db.SourceEvents.AddAsync(sourceEvent, cancellationToken);

    public async Task<IReadOnlyList<SourceEventEntity>> ListAsync(
        IEnumerable<Guid> eventIds,
        CancellationToken cancellationToken = default
    )
    {
        var ids = eventIds.ToArray();
        return await db
            .SourceEvents.Where(sourceEvent => ids.Contains(sourceEvent.EventId))
            .ToListAsync(cancellationToken);
    }
}
