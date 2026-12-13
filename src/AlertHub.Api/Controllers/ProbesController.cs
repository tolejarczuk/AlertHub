using AlertHub.Api.Contracts;
using AlertHub.Core.Model;
using AlertHub.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AlertHub.Api.Controllers;

[ApiController]
[Route("api/v1/probes")]
public sealed class ProbesController(AlertHubDbContext db, ProbeCatalogue catalogue) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IEnumerable<ProbeStatusDto>>> List(CancellationToken cancellationToken)
    {
        var entities = await db.Probes.AsNoTracking().ToDictionaryAsync(probe => probe.ProbeId, cancellationToken);

        return Ok(
            catalogue
                .Probes.OrderBy(probe => probe.Id)
                .Select(probe =>
                {
                    entities.TryGetValue(probe.Id, out var entity);

                    return new ProbeStatusDto(
                        probe.Id,
                        probe.DisplayName,
                        probe.Service,
                        probe.Component,
                        probe.Type,
                        probe.Environment,
                        entity?.Target ?? "",
                        probe.Interval,
                        probe.Enabled,
                        entity?.LastStatus,
                        entity?.LastSuccessAt,
                        entity?.LastResult
                    );
                })
        );
    }
}
