using AlertHub.Api.Contracts;
using AlertHub.Core.Model;
using Microsoft.AspNetCore.Mvc;

namespace AlertHub.Api.Controllers;

[ApiController]
[Route("api/v1/services")]
public sealed class ServicesController(ServiceCatalogue catalogue) : ControllerBase
{
    [HttpGet]
    public ActionResult<IEnumerable<ServiceDto>> List() =>
        Ok(
            catalogue
                .Services.OrderBy(service => service.Tier)
                .ThenBy(service => service.Key)
                .Select(service => new ServiceDto(
                    service.Key,
                    service.DisplayName,
                    service.Tier,
                    service.Environment,
                    service.Owner,
                    service.BackupOwner,
                    service.Impact,
                    service.FirstAction,
                    service.RunbookUrl,
                    service.DashboardUrl,
                    service.Dependencies,
                    service.Tags,
                    service.CustomerImpact,
                    service.DataLossRisk
                ))
        );
}
