using AlertHub.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace AlertHub.Infrastructure.Persistence;

public sealed class PolicyVersionRepository(AlertHubDbContext db)
{
    public async Task EnsureActiveAsync(
        string version,
        DateTimeOffset now,
        CancellationToken cancellationToken = default
    )
    {
        var versions = await db.PolicyVersions.ToListAsync(cancellationToken);

        foreach (var candidate in versions)
        {
            candidate.Active = candidate.VersionHash == version;
        }

        var existing = versions.FirstOrDefault(candidate => candidate.VersionHash == version);
        if (existing is null)
        {
            db.PolicyVersions.Add(
                new PolicyVersionEntity
                {
                    VersionHash = version,
                    LoadedAt = now,
                    Active = true,
                }
            );
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
