using System.Text.Json;
using AlertHub.Core.Abstractions;
using AlertHub.Core.Configuration;
using AlertHub.Core.Incidents;
using AlertHub.Core.Model;
using AlertHub.Core.Notifications;
using AlertHub.Infrastructure.Persistence;
using AlertHub.Infrastructure.Persistence.Entities;
using AlertHub.Infrastructure.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AlertHub.Infrastructure.Processing;

public sealed class SourceEventProcessor(
    IncidentRepository incidents,
    NotificationRepository notifications,
    AuditRepository audit,
    OutboxRepository outbox,
    IncidentProcessor processor,
    PriorityRuleSet ruleSet,
    INotificationSender notifier,
    IOptions<AlertHubOptions> options,
    IClock clock,
    ILogger<SourceEventProcessor> logger
)
{
    public async Task ProcessAsync(OutboxEntity message, CancellationToken cancellationToken = default)
    {
        var sourceEvent = Deserialize(message);
        var now = clock.UtcNow;

        var fingerprint = FingerprintCalculator.Compute(sourceEvent);
        var active = await incidents.FindActiveByFingerprintAsync(fingerprint, cancellationToken);
        var resolved = active is null
            ? await incidents.FindResolvedWithinAsync(
                fingerprint,
                now - TimeSpan.FromHours(ruleSet.CloseWindowHours),
                cancellationToken
            )
            : null;

        var outcome = processor.Process(sourceEvent, active, resolved);

        if (outcome.Incident is null)
        {
            logger.LogInformation(
                "Source event {SourceEventId} produced no incident: {Reason}",
                sourceEvent.SourceEventId,
                outcome.Reason
            );

            await audit.AddAsync(
                "system",
                "source_event.ignored",
                "source_event",
                sourceEvent.EventId,
                null,
                outcome.Reason,
                now,
                cancellationToken
            );
            await outbox.MarkProcessedAsync(message.Id, now, cancellationToken);
            return;
        }

        var incident = await incidents.SaveAsync(outcome.Incident, cancellationToken);

        if (outcome.ShouldNotify && outcome.Kind is { } kind)
        {
            await NotifyAsync(incident, kind, cancellationToken);
        }

        await audit.AddAsync(
            "system",
            $"incident.{outcome.Reason}",
            "incident",
            incident.Id,
            null,
            JsonSerializer.Serialize(
                new
                {
                    public_id = incident.PublicId,
                    state = incident.State.ToWire(),
                    priority = incident.Priority.ToWire(),
                },
                AlertHubJson.Options
            ),
            now,
            cancellationToken
        );

        await outbox.MarkProcessedAsync(message.Id, now, cancellationToken);
    }

    private static SourceEvent Deserialize(OutboxEntity message)
    {
        SourceEvent? sourceEvent;
        try
        {
            sourceEvent = JsonSerializer.Deserialize<SourceEvent>(message.Payload, AlertHubJson.Options);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException($"Outbox message {message.Id} has an invalid payload.", exception);
        }

        return sourceEvent ?? throw new InvalidOperationException($"Outbox message {message.Id} has an empty payload.");
    }

    private async Task NotifyAsync(Incident incident, NotificationKind kind, CancellationToken cancellationToken)
    {
        var notifiedAt = clock.UtcNow;
        var idempotencyKey = kind switch
        {
            NotificationKind.Recovery => $"{incident.Id:N}:{notifier.Channel}:recovery:{incident.ResolvedAt:O}",
            NotificationKind.Reopened => $"{incident.Id:N}:{notifier.Channel}:reopened:{incident.LastSeen:O}",
            NotificationKind.Escalation =>
                $"{incident.Id:N}:{notifier.Channel}:escalation:{incident.Priority.ToWire()}",
            _ => $"{incident.Id:N}:{notifier.Channel}:problem",
        };
        if (await notifications.HasSentAsync(idempotencyKey, cancellationToken))
        {
            logger.LogInformation(
                "Notification {Kind} for {Incident} was already sent; skipping.",
                kind,
                incident.PublicId
            );
            return;
        }

        var notification = ActionableNotificationBuilder.Build(
            incident,
            kind,
            notifiedAt,
            options.Value.IncidentBaseUrl
        );
        var result = await notifier.SendAsync(notification, cancellationToken);

        await notifications.UpsertAsync(
            new NotificationEntity
            {
                Id = Guid.NewGuid(),
                IncidentId = incident.Id,
                Channel = notifier.Channel,
                Kind = kind.ToString().ToLowerInvariant(),
                Status = result.Succeeded ? NotificationStatus.Sent : NotificationStatus.Failed,
                IdempotencyKey = idempotencyKey,
                Payload = JsonSerializer.Serialize(notification, AlertHubJson.Options),
                CreatedAt = notifiedAt,
                SentAt = result.Succeeded ? notifiedAt : null,
                Error = result.Error,
                ProviderResponse = result.ProviderResponse,
            },
            cancellationToken
        );

        if (!result.Succeeded)
        {
            logger.LogWarning(
                "Notification {Kind} for {Incident} failed: {Error}",
                kind,
                incident.PublicId,
                result.Error
            );
            return;
        }

        if (kind != NotificationKind.Recovery)
        {
            incident.MarkNotified(notifiedAt);
        }

        await incidents.SaveAsync(incident, cancellationToken);
    }
}
