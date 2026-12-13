using AlertHub.Api.Contracts;
using AlertHub.Core.Abstractions;
using AlertHub.Core.Incidents;
using AlertHub.Core.Model;
using AlertHub.Infrastructure.Persistence;
using AlertHub.Infrastructure.Persistence.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AlertHub.Api.Controllers;

[ApiController]
[Route("api/v1/incidents")]
public sealed class IncidentsController(
    AlertHubDbContext db,
    IncidentRepository incidents,
    SourceEventRepository sourceEvents,
    NotificationRepository notifications,
    InteractionRepository interactions,
    AuditRepository audit,
    IClock clock
) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IEnumerable<IncidentSummaryDto>>> List(
        [FromQuery] string? state,
        [FromQuery] string? priority,
        [FromQuery] string? service,
        [FromQuery] string? environment,
        [FromQuery] int limit = 50,
        CancellationToken cancellationToken = default
    )
    {
        var query = db.Incidents.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(state))
        {
            var states = Split(state).Select(value => value.ToLowerInvariant()).ToArray();
            query = query.Where(incident => states.Contains(incident.State));
        }

        if (!string.IsNullOrWhiteSpace(priority))
        {
            var priorities = Split(priority).Select(value => value.ToUpperInvariant()).ToArray();
            query = query.Where(incident => priorities.Contains(incident.Priority));
        }

        if (!string.IsNullOrWhiteSpace(service))
        {
            var serviceKey = service.Trim();
            query = query.Where(incident => incident.ServiceKey == serviceKey);
        }

        if (!string.IsNullOrWhiteSpace(environment))
        {
            var environmentKey = environment.Trim().ToLowerInvariant();
            query = query.Where(incident => incident.Environment == environmentKey);
        }

        var items = await query
            .OrderByDescending(incident => incident.OpenedAt)
            .Take(Math.Clamp(limit, 1, 200))
            .ToListAsync(cancellationToken);

        return Ok(items.Select(ToSummary));
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<IncidentDetailDto>> Get(string id, CancellationToken cancellationToken)
    {
        var incident = await incidents.GetByPublicIdAsync(id, cancellationToken);
        if (incident is null)
        {
            return NotFound();
        }

        var events = await sourceEvents.ListAsync(incident.SourceEventIds, cancellationToken);
        var notificationEntities = await notifications.ListByIncidentAsync(incident.Id, cancellationToken);

        return Ok(ToDetail(incident, events, notificationEntities));
    }

    [HttpPost("{id}/ack")]
    public async Task<ActionResult<AckResponseDto>> Acknowledge(
        string id,
        [FromBody] AckRequest request,
        CancellationToken cancellationToken
    )
    {
        var incident = await incidents.GetByPublicIdAsync(id, cancellationToken);
        if (incident is null)
        {
            return NotFound();
        }

        var actor = Actor();
        var now = clock.UtcNow;

        try
        {
            incident.Acknowledge(actor, now, request.Note);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(Problem("Cannot acknowledge the incident", exception.Message));
        }

        await incidents.SaveAsync(incident, cancellationToken);
        await interactions.AddAcknowledgementAsync(
            incident.Id,
            actor,
            "acknowledge",
            request.Note,
            now,
            cancellationToken
        );
        await audit.AddAsync(
            actor,
            "incident.acknowledged",
            "incident",
            incident.Id,
            null,
            request.Note,
            now,
            cancellationToken
        );
        await interactions.SaveChangesAsync(cancellationToken);

        return Ok(new AckResponseDto(incident.PublicId, incident.State.ToWire(), actor, incident.AcknowledgedAt));
    }

    [HttpPost("{id}/resolve")]
    public async Task<ActionResult<ResolveResponseDto>> Resolve(
        string id,
        [FromBody] ResolveRequest request,
        CancellationToken cancellationToken
    )
    {
        var incident = await incidents.GetByPublicIdAsync(id, cancellationToken);
        if (incident is null)
        {
            return NotFound();
        }

        var actor = Actor();
        var now = clock.UtcNow;
        var reason = string.IsNullOrWhiteSpace(request.Reason) ? "manual resolve" : request.Reason;

        if (!incident.Resolve(actor, now, reason))
        {
            return Conflict(Problem("Cannot resolve the incident", $"Incident is already {incident.State.ToWire()}."));
        }

        await incidents.SaveAsync(incident, cancellationToken);
        await interactions.AddAcknowledgementAsync(incident.Id, actor, "resolve", reason, now, cancellationToken);
        await audit.AddAsync(actor, "incident.resolved", "incident", incident.Id, null, reason, now, cancellationToken);
        await interactions.SaveChangesAsync(cancellationToken);

        return Ok(new ResolveResponseDto(incident.PublicId, incident.State.ToWire(), incident.ResolvedAt));
    }

    [HttpPost("{id}/feedback")]
    public async Task<ActionResult<FeedbackResponseDto>> Feedback(
        string id,
        [FromBody] FeedbackRequest request,
        CancellationToken cancellationToken
    )
    {
        var verdict = request.Verdict.Trim().ToLowerInvariant();
        if (verdict is not ("actionable" or "not_actionable" or "false_positive"))
        {
            return BadRequest(
                new ProblemDetails
                {
                    Title = "Invalid verdict",
                    Detail = "Use actionable, not_actionable or false_positive.",
                    Status = StatusCodes.Status400BadRequest,
                }
            );
        }

        var incident = await incidents.GetByPublicIdAsync(id, cancellationToken);
        if (incident is null)
        {
            return NotFound();
        }

        var actor = Actor();
        var now = clock.UtcNow;

        incident.RecordAssessment(actor, now, verdict);
        await incidents.SaveAsync(incident, cancellationToken);
        await interactions.AddFeedbackAsync(incident.Id, actor, verdict, request.Reason, now, cancellationToken);
        await audit.AddAsync(
            actor,
            "incident.feedback",
            "incident",
            incident.Id,
            null,
            $"{verdict}: {request.Reason}",
            now,
            cancellationToken
        );
        await interactions.SaveChangesAsync(cancellationToken);

        return Ok(new FeedbackResponseDto(incident.PublicId, verdict, incident.AssessedAt));
    }

    private string Actor()
    {
        var header = Request.Headers["X-AlertHub-Actor"].ToString();
        return string.IsNullOrWhiteSpace(header) ? "dev" : header.Trim();
    }

    private static ProblemDetails Problem(string title, string detail) =>
        new()
        {
            Title = title,
            Detail = detail,
            Status = StatusCodes.Status409Conflict,
        };

    private static string[] Split(string value) =>
        value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static IncidentSummaryDto ToSummary(IncidentEntity incident) =>
        new(
            Id: $"AH-{incident.Number}",
            Title: incident.Title,
            Service: incident.ServiceKey,
            ServiceDisplayName: incident.ServiceDisplayName,
            Component: incident.Component,
            Environment: incident.Environment,
            Priority: incident.Priority,
            State: incident.State,
            Impact: incident.Impact,
            FirstAction: incident.FirstAction,
            BackupOwner: incident.BackupOwner,
            RunbookUrl: incident.RunbookUrl,
            EvidenceSummary: incident.EvidenceSummary,
            Owner: incident.Owner,
            FirstSeen: incident.FirstSeen,
            LastSeen: incident.LastSeen,
            NotifiedAt: incident.NotifiedAt,
            AcknowledgedAt: incident.AcknowledgedAt,
            ResolvedAt: incident.ResolvedAt,
            OccurrenceCount: incident.OccurrenceCount
        );

    private static IncidentDetailDto ToDetail(
        Incident incident,
        IReadOnlyList<SourceEventEntity> events,
        IReadOnlyList<NotificationEntity> notificationEntities
    ) =>
        new(
            Id: incident.PublicId,
            Title: incident.Title,
            Service: incident.ServiceKey,
            ServiceDisplayName: incident.ServiceDisplayName,
            Component: incident.Component,
            Environment: incident.Environment.ToWire(),
            Priority: incident.Priority.ToWire(),
            PriorityReason: incident.PriorityReason,
            MatchedRule: incident.MatchedRule,
            State: incident.State.ToWire(),
            Impact: incident.Impact,
            FirstAction: incident.FirstAction,
            Owner: incident.Owner,
            BackupOwner: incident.BackupOwner,
            RunbookUrl: incident.RunbookUrl,
            DashboardUrl: incident.DashboardUrl,
            TriggerName: incident.TriggerName,
            Host: incident.Host,
            EvidenceSummary: incident.EvidenceSummary,
            FirstSeen: incident.FirstSeen,
            LastSeen: incident.LastSeen,
            OpenedAt: incident.OpenedAt,
            NotifiedAt: incident.NotifiedAt,
            AcknowledgedAt: incident.AcknowledgedAt,
            ResolvedAt: incident.ResolvedAt,
            ClosedAt: incident.ClosedAt,
            AssessedAt: incident.AssessedAt,
            OccurrenceCount: incident.OccurrenceCount,
            PolicyVersion: incident.PolicyVersion,
            Timeline: incident.Timeline,
            SourceEvents: events.Select(ToDto).ToList(),
            Notifications: notificationEntities.Select(ToDto).ToList()
        );

    private static SourceEventDto ToDto(SourceEventEntity sourceEvent) =>
        new(
            EventId: sourceEvent.EventId,
            Source: sourceEvent.Source,
            SourceEventId: sourceEvent.SourceEventId,
            EventType: sourceEvent.EventType,
            SourceTimestamp: sourceEvent.SourceTimestamp,
            ReceivedAt: sourceEvent.ReceivedAt,
            Service: sourceEvent.Service,
            Component: sourceEvent.Component,
            Environment: sourceEvent.Environment,
            Host: sourceEvent.Host,
            TriggerKey: sourceEvent.TriggerKey,
            TriggerName: sourceEvent.TriggerName,
            FailureClass: sourceEvent.FailureClass,
            SeverityRaw: sourceEvent.SeverityRaw,
            EvidenceSummary: sourceEvent.EvidenceSummary
        );

    private static NotificationDto ToDto(NotificationEntity notification) =>
        new(
            Id: notification.Id,
            Channel: notification.Channel,
            Kind: notification.Kind,
            Status: notification.Status,
            CreatedAt: notification.CreatedAt,
            SentAt: notification.SentAt,
            Error: notification.Error
        );
}
