using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AlertHub.Core.Abstractions;
using AlertHub.Core.Model;
using AlertHub.Core.Probes;
using AlertHub.Infrastructure.Configuration;
using AlertHub.Infrastructure.Ingest;
using AlertHub.Infrastructure.Persistence;
using AlertHub.Infrastructure.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AlertHub.Worker;

public sealed class ProbeStalenessWorker(
    IServiceScopeFactory scopeFactory,
    ProbeCatalogue catalogue,
    ILogger<ProbeStalenessWorker> logger
) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CheckAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "The probe staleness check failed.");
            }

            try
            {
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task CheckAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlertHubDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        var ingest = scope.ServiceProvider.GetRequiredService<ProbeIngestService>();

        var entities = await db.Probes.AsNoTracking().ToDictionaryAsync(probe => probe.ProbeId, cancellationToken);
        var now = clock.UtcNow;

        foreach (var definition in catalogue.Probes.Where(probe => probe.Enabled))
        {
            if (!entities.TryGetValue(definition.Id, out var entity) || entity.LastSuccessAt is null)
            {
                continue;
            }

            if (string.Equals(entity.LastStatus, "error", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!DurationParser.TryParse(definition.Interval, out var interval))
            {
                continue;
            }

            var staleAfter = interval * 2;
            var age = now - entity.LastSuccessAt.Value;
            if (age < staleAfter)
            {
                continue;
            }

            if (!AlertEnumText.TryParseEnvironment(definition.Environment, out var environment))
            {
                continue;
            }

            if (!AlertEnumText.TryParseFailureClass(definition.FailureClass, out var failureClass))
            {
                continue;
            }

            var result = new ProbeResult(
                definition.Id,
                definition.DisplayName,
                definition.Service,
                definition.Component,
                entity.Target,
                environment,
                failureClass,
                ProbeStatus.Error,
                now,
                null,
                new Dictionary<string, string>(),
                new Evidence(
                    $"Probe has not reported for {FormatAge(age)} (interval {definition.Interval}; threshold {FormatAge(staleAfter)}).",
                    new Dictionary<string, string>
                    {
                        ["last_success_at"] = entity.LastSuccessAt.Value.ToString("O"),
                        ["interval"] = definition.Interval,
                        ["stale_after"] = staleAfter.ToString(),
                    }
                )
            );

            var body = JsonSerializer.Serialize(ProbeResultPayload.From(result), AlertHubJson.Options);
            await ingest.IngestAsync(result, body, Hash(body), cancellationToken);

            logger.LogWarning(
                "Probe {ProbeId} is stale after {Age}; reported a P3 probe error.",
                definition.Id,
                FormatAge(age)
            );
        }
    }

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static string FormatAge(TimeSpan age) =>
        age.TotalSeconds < 60 ? $"{(int)age.TotalSeconds} s"
        : age.TotalMinutes < 60 ? $"{(int)age.TotalMinutes} min"
        : $"{(int)age.TotalHours} h";
}
