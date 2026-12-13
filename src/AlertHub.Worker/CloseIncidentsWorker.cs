using AlertHub.Core.Abstractions;
using AlertHub.Core.Model;
using AlertHub.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AlertHub.Worker;

public sealed class CloseIncidentsWorker(
    IServiceScopeFactory scopeFactory,
    IClock clock,
    PriorityRuleSet ruleSet,
    ILogger<CloseIncidentsWorker> logger
) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var incidents = scope.ServiceProvider.GetRequiredService<IncidentRepository>();
                var cutoff = clock.UtcNow - TimeSpan.FromHours(ruleSet.CloseWindowHours);
                var resolved = await incidents.ListResolvedBeforeAsync(cutoff, stoppingToken);

                foreach (var incident in resolved)
                {
                    incident.Close(clock.UtcNow);
                    await incidents.SaveAsync(incident, stoppingToken);
                    logger.LogInformation("Closed incident {Incident}.", incident.PublicId);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "The close loop failed; retrying in 5 minutes.");
            }

            await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
        }
    }
}
