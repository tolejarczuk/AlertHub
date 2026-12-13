using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AlertHub.Api.Contracts;
using AlertHub.Core.Configuration;
using AlertHub.Core.Probes;
using AlertHub.Infrastructure.Ingest;
using AlertHub.Infrastructure.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace AlertHub.Api.Controllers;

[ApiController]
[Route("api/v1/ingest")]
public sealed class ProbeIngestController(
    HmacValidator hmac,
    ProbeIngestService ingest,
    IOptions<AlertHubOptions> options
) : ControllerBase
{
    [HttpPost("probe")]
    [AllowAnonymous]
    [RequestSizeLimit(1_048_576)]
    [ProducesResponseType(typeof(IngestResponseDto), StatusCodes.Status202Accepted)]
    public async Task<IActionResult> IngestProbe(CancellationToken cancellationToken)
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

        if (!hmac.TryValidate(body, signature, timestamp, options.Value.Hmac.ProbeSecret, out var error))
        {
            return Unauthorized(
                new ProblemDetails
                {
                    Title = "Invalid probe signature",
                    Detail = error,
                    Status = StatusCodes.Status401Unauthorized,
                }
            );
        }

        try
        {
            var payload = JsonSerializer.Deserialize<ProbeResultPayload>(body, AlertHubJson.Options)
                ?? throw new ArgumentException("The probe payload is empty.");
            var result = payload.ToDomain();
            var outcome = await ingest.IngestAsync(result, body, Hash(body), cancellationToken);

            return outcome.Status switch
            {
                "accepted" => Accepted(new IngestResponseDto(outcome.EventIds.FirstOrDefault(), outcome.Status)),
                "duplicate" => Accepted(new IngestResponseDto(null, "duplicate")),
                _ => Ok(new { status = "ok" }),
            };
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            return BadRequest(
                new ProblemDetails
                {
                    Title = "Invalid probe payload",
                    Detail = exception.Message,
                    Status = StatusCodes.Status400BadRequest,
                }
            );
        }
    }

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
}
