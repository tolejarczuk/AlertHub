using AlertHub.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace AlertHub.Infrastructure.Persistence;

public sealed class InteractionRepository(AlertHubDbContext db)
{
    public async Task AddAcknowledgementAsync(
        Guid incidentId,
        string actor,
        string action,
        string? note,
        DateTimeOffset now,
        CancellationToken cancellationToken = default
    ) =>
        await db.Acknowledgements.AddAsync(
            new AcknowledgementEntity
            {
                Id = Guid.NewGuid(),
                IncidentId = incidentId,
                Actor = actor,
                Action = action,
                Note = note,
                CreatedAt = now,
            },
            cancellationToken
        );

    public async Task AddFeedbackAsync(
        Guid incidentId,
        string actor,
        string verdict,
        string? reason,
        DateTimeOffset now,
        CancellationToken cancellationToken = default
    ) =>
        await db.Feedback.AddAsync(
            new FeedbackEntity
            {
                Id = Guid.NewGuid(),
                IncidentId = incidentId,
                Actor = actor,
                Verdict = verdict,
                Reason = reason,
                CreatedAt = now,
            },
            cancellationToken
        );

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        await db.SaveChangesAsync(cancellationToken);
}
