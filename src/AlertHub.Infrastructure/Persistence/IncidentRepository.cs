using AlertHub.Core.Incidents;
using AlertHub.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace AlertHub.Infrastructure.Persistence;

public sealed class IncidentRepository(AlertHubDbContext db)
{
    private static readonly string[] ActiveStates = ["open", "notified", "acknowledged", "reopened", "suppressed"];

    public async Task<Incident?> FindActiveByFingerprintAsync(
        string fingerprint,
        CancellationToken cancellationToken = default
    )
    {
        var entity = await db
            .Incidents.Where(incident => incident.Fingerprint == fingerprint && ActiveStates.Contains(incident.State))
            .OrderByDescending(incident => incident.OpenedAt)
            .FirstOrDefaultAsync(cancellationToken);

        return entity is null ? null : IncidentMapper.ToDomain(entity);
    }

    public async Task<Incident?> FindResolvedWithinAsync(
        string fingerprint,
        DateTimeOffset since,
        CancellationToken cancellationToken = default
    )
    {
        var entity = await db
            .Incidents.Where(incident =>
                incident.Fingerprint == fingerprint && incident.State == "resolved" && incident.ResolvedAt >= since
            )
            .OrderByDescending(incident => incident.ResolvedAt)
            .FirstOrDefaultAsync(cancellationToken);

        return entity is null ? null : IncidentMapper.ToDomain(entity);
    }

    public async Task<Incident?> GetByPublicIdAsync(string publicId, CancellationToken cancellationToken = default)
    {
        var trimmed = publicId.Trim();
        if (trimmed.StartsWith("AH-", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[3..];
        }

        if (int.TryParse(trimmed, out var number))
        {
            var byNumber = await db.Incidents.FirstOrDefaultAsync(
                incident => incident.Number == number,
                cancellationToken
            );
            return byNumber is null ? null : IncidentMapper.ToDomain(byNumber);
        }

        return Guid.TryParse(trimmed, out var id) ? await GetAsync(id, cancellationToken) : null;
    }

    public async Task<Incident?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var entity = await db.Incidents.FirstOrDefaultAsync(incident => incident.Id == id, cancellationToken);
        return entity is null ? null : IncidentMapper.ToDomain(entity);
    }

    public async Task<Incident> SaveAsync(Incident incident, CancellationToken cancellationToken = default)
    {
        var entity = await db.Incidents.FindAsync([incident.Id], cancellationToken);
        if (entity is null)
        {
            entity = new IncidentEntity { Id = incident.Id };
            db.Incidents.Add(entity);
        }

        IncidentMapper.Apply(incident, entity);
        await db.SaveChangesAsync(cancellationToken);
        incident.Number = entity.Number;
        return incident;
    }

    public async Task<IReadOnlyList<Incident>> ListResolvedBeforeAsync(
        DateTimeOffset cutoff,
        CancellationToken cancellationToken = default
    )
    {
        var entities = await db
            .Incidents.Where(incident => incident.State == "resolved" && incident.ResolvedAt < cutoff)
            .ToListAsync(cancellationToken);

        return entities.Select(IncidentMapper.ToDomain).ToList();
    }
}
