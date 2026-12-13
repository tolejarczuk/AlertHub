using AlertHub.Core.Abstractions;
using AlertHub.Core.Model;
using AlertHub.Infrastructure.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AlertHub.Probes;

public sealed class ProbeScheduler(
    ProbeCatalogue catalogue,
    IEnumerable<IProbe> probes,
    ProbeResultSender sender,
    IClock clock,
    ILogger<ProbeScheduler> logger
) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var enabled = catalogue.Probes.Where(probe => probe.Enabled).ToList();
        if (enabled.Count == 0)
        {
            logger.LogWarning("No probes are enabled; the probe runner is idle.");
            return;
        }

        logger.LogInformation("Starting {Count} probe(s).", enabled.Count);
        await Task.WhenAll(enabled.Select(probe => RunProbeAsync(probe, stoppingToken)));
    }

    private async Task RunProbeAsync(ProbeDefinition definition, CancellationToken cancellationToken)
    {
        var probe = probes.FirstOrDefault(candidate =>
            candidate.Type.Equals(definition.Type, StringComparison.OrdinalIgnoreCase)
        );
        if (probe is null)
        {
            logger.LogError("No probe implementation for type {Type} ({ProbeId}).", definition.Type, definition.Id);
            return;
        }

        var interval = DurationParser.TryParse(definition.Interval, out var parsed) ? parsed : TimeSpan.FromSeconds(60);
        logger.LogInformation(
            "Probe {ProbeId} ({Type}) runs every {Interval}.",
            definition.Id,
            definition.Type,
            interval
        );

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var result = await probe.RunAsync(definition, cancellationToken);
                await sender.SendAsync(result, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Probe {ProbeId} failed unexpectedly.", definition.Id);
                var error = ProbeResultFactory.Error(
                    definition,
                    ProbeSettings.Get(definition, "target") ?? "",
                    clock.UtcNow,
                    $"Probe threw: {exception.Message}",
                    new Dictionary<string, string>(),
                    new Dictionary<string, string> { ["exception"] = exception.GetType().Name }
                );

                try
                {
                    await sender.SendAsync(error, cancellationToken);
                }
                catch (Exception sendException)
                {
                    logger.LogError(sendException, "Could not report the probe error for {ProbeId}.", definition.Id);
                }
            }

            try
            {
                await Task.Delay(interval, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
