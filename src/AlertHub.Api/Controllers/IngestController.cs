using System.Text;
using AlertHub.Api.Contracts;
using AlertHub.Core.Configuration;
using AlertHub.Infrastructure.Ingest;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace AlertHub.Api.Controllers;

[ApiController]
[Route("api/v1/ingest")]
public sealed class IngestController(HmacValidator hmac, ZabbixIngestService ingest, IOptions<AlertHubOptions> options)
    : ControllerBase
{
    [HttpPost("zabbix")]
    [AllowAnonymous]
    [RequestSizeLimit(1_048_576)]
    [ProducesResponseType(typeof(IngestResponseDto), StatusCodes.Status202Accepted)]
    public async Task<IActionResult> IngestZabbix(CancellationToken cancellationToken)
    {
        Request.EnableBuffering();

        using var reader = new StreamReader(
            Request.Body,
            Encoding.UTF8,
            detectEncodingFromByteOrderMarks: false,
            leaveOpen: true
        );
        var body = await reader.ReadToEndAsync(cancellationToken);
        Request.Body.Position = 0;

        var signature = Request.Headers["X-AlertHub-Signature"].ToString();
        var timestamp = Request.Headers["X-AlertHub-Timestamp"].ToString();

        if (!hmac.TryValidate(body, signature, timestamp, options.Value.Hmac.Secret, out var error))
        {
            return Unauthorized(
                new ProblemDetails
                {
                    Title = "Invalid signature",
                    Detail = error,
                    Status = StatusCodes.Status401Unauthorized,
                }
            );
        }

        try
        {
            var result = await ingest.IngestAsync(body, cancellationToken);
            return result.Status switch
            {
                "conflict" => Conflict(
                    new ProblemDetails
                    {
                        Title = "Duplicate source event with a different payload",
                        Status = StatusCodes.Status409Conflict,
                    }
                ),
                _ => Accepted(new IngestResponseDto(result.EventId, result.Status)),
            };
        }
        catch (IngestValidationException exception)
        {
            return BadRequest(
                new ProblemDetails
                {
                    Title = "Invalid Zabbix payload",
                    Detail = exception.Message,
                    Status = StatusCodes.Status400BadRequest,
                }
            );
        }
    }
}
