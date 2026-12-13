using System.Text;
using System.Text.Json;
using AlertHub.Core.Abstractions;
using AlertHub.Core.Configuration;
using AlertHub.Core.Probes;
using AlertHub.Infrastructure.Ingest;
using AlertHub.Infrastructure.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AlertHub.Probes;

public sealed class ProbeResultSender(
    HttpClient httpClient,
    IOptions<AlertHubOptions> options,
    IClock clock,
    ILogger<ProbeResultSender> logger
)
{
    public async Task SendAsync(ProbeResult result, CancellationToken cancellationToken)
    {
        var body = JsonSerializer.Serialize(ProbeResultPayload.From(result), AlertHubJson.Options);
        var timestamp = clock.UtcNow.ToString("O");
        var signature = HmacValidator.Compute(options.Value.Hmac.ProbeSecret, timestamp, body);

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"{options.Value.ApiBaseUrl.TrimEnd('/')}/api/v1/ingest/probe"
        )
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("X-AlertHub-Timestamp", timestamp);
        request.Headers.Add("X-AlertHub-Signature", $"sha256={signature}");

        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            logger.LogWarning(
                "Probe {ProbeId} result rejected with {Status}: {Body}",
                result.ProbeId,
                (int)response.StatusCode,
                responseBody
            );
            return;
        }

        logger.LogInformation(
            "Probe {ProbeId}: {Status} - {Summary}",
            result.ProbeId,
            result.Status,
            result.Evidence.Summary
        );
    }
}
