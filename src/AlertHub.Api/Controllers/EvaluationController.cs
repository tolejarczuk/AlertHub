using System.Text;
using AlertHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AlertHub.Api.Controllers;

[ApiController]
[Route("api/v1/evaluation")]
public sealed class EvaluationController(AlertHubDbContext db) : ControllerBase
{
    private static readonly string[] Headers =
    [
        "incident_id",
        "service",
        "environment",
        "priority",
        "state",
        "first_seen",
        "opened_at",
        "notified_at",
        "acknowledged_at",
        "assessed_at",
        "resolved_at",
        "closed_at",
        "occurrence_count",
        "policy_version",
    ];

    [HttpGet("export")]
    public async Task<IActionResult> Export(
        [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to,
        [FromQuery] string format = "csv",
        CancellationToken cancellationToken = default
    )
    {
        var query = db.Incidents.AsNoTracking().AsQueryable();

        if (from is not null)
        {
            query = query.Where(incident => incident.OpenedAt >= from);
        }

        if (to is not null)
        {
            query = query.Where(incident => incident.OpenedAt <= to);
        }

        var incidents = await query.OrderBy(incident => incident.OpenedAt).ToListAsync(cancellationToken);

        if (format.Equals("json", StringComparison.OrdinalIgnoreCase))
        {
            return Ok(
                incidents.Select(incident => new
                {
                    incident_id = $"AH-{incident.Number}",
                    service = incident.ServiceKey,
                    environment = incident.Environment,
                    priority = incident.Priority,
                    state = incident.State,
                    first_seen = incident.FirstSeen,
                    opened_at = incident.OpenedAt,
                    notified_at = incident.NotifiedAt,
                    acknowledged_at = incident.AcknowledgedAt,
                    assessed_at = incident.AssessedAt,
                    resolved_at = incident.ResolvedAt,
                    closed_at = incident.ClosedAt,
                    occurrence_count = incident.OccurrenceCount,
                    policy_version = incident.PolicyVersion,
                })
            );
        }

        if (!format.Equals("csv", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(
                new ProblemDetails
                {
                    Title = "Unsupported export format",
                    Detail = "Use format=csv or format=json.",
                    Status = StatusCodes.Status400BadRequest,
                }
            );
        }

        var csv = new StringBuilder();
        csv.AppendLine(string.Join(',', Headers));

        foreach (var incident in incidents)
        {
            csv.AppendLine(
                string.Join(
                    ',',
                    Csv($"AH-{incident.Number}"),
                    Csv(incident.ServiceKey),
                    Csv(incident.Environment),
                    Csv(incident.Priority),
                    Csv(incident.State),
                    Csv(incident.FirstSeen),
                    Csv(incident.OpenedAt),
                    Csv(incident.NotifiedAt),
                    Csv(incident.AcknowledgedAt),
                    Csv(incident.AssessedAt),
                    Csv(incident.ResolvedAt),
                    Csv(incident.ClosedAt),
                    Csv(incident.OccurrenceCount),
                    Csv(incident.PolicyVersion)
                )
            );
        }

        return File(Encoding.UTF8.GetBytes(csv.ToString()), "text/csv", "alerthub-evaluation.csv");
    }

    private static string Csv(object? value)
    {
        var text = value switch
        {
            null => "",
            DateTimeOffset instant => instant.ToString("O"),
            _ => value.ToString() ?? "",
        };

        return text.Contains(',') || text.Contains('"') || text.Contains('\n')
            ? $"\"{text.Replace("\"", "\"\"")}\""
            : text;
    }
}
