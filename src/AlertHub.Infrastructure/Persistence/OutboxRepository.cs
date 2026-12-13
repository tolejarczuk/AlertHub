using AlertHub.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace AlertHub.Infrastructure.Persistence;

public sealed class OutboxRepository(AlertHubDbContext db)
{
    public const int MaxAttempts = 5;

    public async Task AddAsync(OutboxEntity message, CancellationToken cancellationToken = default) =>
        await db.Outbox.AddAsync(message, cancellationToken);

    public async Task<OutboxEntity?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        await db.Outbox.FindAsync([id], cancellationToken);

    public async Task<IReadOnlyList<Guid>> ClaimBatchAsync(
        int batchSize,
        DateTimeOffset now,
        CancellationToken cancellationToken = default
    )
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var messages = await db
            .Outbox.FromSql(
                $"""
                SELECT * FROM outbox
                WHERE status = {OutboxStatus.Pending}
                  AND next_attempt_at <= {now}
                ORDER BY created_at
                LIMIT {batchSize}
                FOR UPDATE SKIP LOCKED
                """
            )
            .ToListAsync(cancellationToken);

        foreach (var message in messages)
        {
            message.Status = OutboxStatus.Processing;
            message.ProcessingStartedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return messages.Select(message => message.Id).ToList();
    }

    public async Task RecoverStuckAsync(
        DateTimeOffset now,
        TimeSpan staleAfter,
        CancellationToken cancellationToken = default
    )
    {
        var cutoff = now - staleAfter;
        var stuck = await db
            .Outbox.Where(message => message.Status == OutboxStatus.Processing && message.ProcessingStartedAt < cutoff)
            .ToListAsync(cancellationToken);

        foreach (var message in stuck)
        {
            message.Status = OutboxStatus.Pending;
            message.NextAttemptAt = now;
        }

        if (stuck.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task MarkProcessedAsync(Guid id, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var message = await db.Outbox.FindAsync([id], cancellationToken);
        if (message is null)
        {
            return;
        }

        message.Status = OutboxStatus.Processed;
        message.ProcessedAt = now;
        message.LastError = null;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task MarkFailedAsync(
        Guid id,
        string error,
        DateTimeOffset now,
        CancellationToken cancellationToken = default
    )
    {
        var message = await db.Outbox.FindAsync([id], cancellationToken);
        if (message is null)
        {
            return;
        }

        message.Attempts++;
        message.LastError = error;

        if (message.Attempts >= MaxAttempts)
        {
            message.Status = OutboxStatus.Failed;
            message.ProcessedAt = now;
        }
        else
        {
            message.Status = OutboxStatus.Pending;
            message.NextAttemptAt = now + Backoff(message.Attempts);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static TimeSpan Backoff(int attempts) =>
        attempts switch
        {
            1 => TimeSpan.FromSeconds(5),
            2 => TimeSpan.FromSeconds(15),
            3 => TimeSpan.FromMinutes(1),
            4 => TimeSpan.FromMinutes(5),
            _ => TimeSpan.FromMinutes(15),
        };
}
