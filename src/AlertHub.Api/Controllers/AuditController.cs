using AlertHub.Api.Contracts;
using AlertHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;

namespace AlertHub.Api.Controllers;

[ApiController]
[Route("api/v1/audit")]
public sealed class AuditController(AuditRepository audit) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IEnumerable<AuditEntryDto>>> List(
        [FromQuery] int limit = 50,
        CancellationToken cancellationToken = default
    )
    {
        var entries = await audit.ListAsync(limit, cancellationToken);
        return Ok(
            entries.Select(entry => new AuditEntryDto(
                entry.Id,
                entry.Actor,
                entry.Action,
                entry.ObjectType,
                entry.ObjectId,
                entry.Before,
                entry.After,
                entry.CreatedAt
            ))
        );
    }
}
