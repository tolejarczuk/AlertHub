using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AlertHub.Core.Abstractions;
using AlertHub.Infrastructure.Persistence;
using AlertHub.Infrastructure.Persistence.Entities;
using AlertHub.Infrastructure.Serialization;

namespace AlertHub.Infrastructure.Ingest;

public sealed class ZabbixIngestService(
    AlertHubDbContext db,
    SourceEventRepository sourceEvents,
    OutboxRepository outbox,
    IClock clock
)
{
    public async Task<IngestResult> IngestAsync(string rawBody, CancellationToken cancellationToken = default)
    {
        ZabbixEventPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<ZabbixEventPayload>(rawBody, AlertHubJson.Options);
        }
        catch (JsonException exception)
        {
            throw new IngestValidationException($"Invalid JSON: {exception.Message}");
        }

        if (payload is null)
        {
            throw new IngestValidationException("The payload is empty.");
        }

        var now = clock.UtcNow;
        var sourceEvent = ZabbixEventMapper.Map(payload, now);
        var payloadHash = Hash(rawBody);

        var existing = await sourceEvents.FindAsync("zabbix", sourceEvent.SourceEventId, cancellationToken);
        if (existing is not null)
        {
            // The same Zabbix event can arrive through the webhook and the API
            // poller with a different body (tag order, severity text, evidence).
            // Event id, type and trigger identify it; only a genuine mismatch is
            // a conflict.
            var sameEvent =
                string.Equals(
                    existing.EventType,
                    sourceEvent.EventType.ToString().ToLowerInvariant(),
                    StringComparison.Ordinal
                ) && string.Equals(existing.TriggerKey, sourceEvent.TriggerKey, StringComparison.Ordinal);

            return sameEvent ? new IngestResult(existing.EventId, "duplicate") : new IngestResult(null, "conflict");
        }

        await sourceEvents.AddAsync(SourceEventMapper.ToEntity(sourceEvent, rawBody, payloadHash), cancellationToken);

        await outbox.AddAsync(
            new OutboxEntity
            {
                Id = Guid.NewGuid(),
                AggregateType = "source-event",
                AggregateId = sourceEvent.EventId,
                EventType = "source-event.received",
                Payload = JsonSerializer.Serialize(sourceEvent, AlertHubJson.Options),
                Status = OutboxStatus.Pending,
                Attempts = 0,
                CreatedAt = now,
                NextAttemptAt = now,
            },
            cancellationToken
        );

        await db.SaveChangesAsync(cancellationToken);
        return new IngestResult(sourceEvent.EventId, "accepted");
    }

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
}
