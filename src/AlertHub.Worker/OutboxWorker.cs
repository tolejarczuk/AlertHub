using AlertHub.Core.Abstractions;
using AlertHub.Infrastructure.Persistence;
using AlertHub.Infrastructure.Processing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AlertHub.Worker;

public sealed class OutboxWorker(IServiceScopeFactory scopeFactory, IClock clock, ILogger<OutboxWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RecoverStuckAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                IReadOnlyList<Guid> messageIds;
                using (var scope = scopeFactory.CreateScope())
                {
                    var outbox = scope.ServiceProvider.GetRequiredService<OutboxRepository>();
                    messageIds = await outbox.ClaimBatchAsync(20, clock.UtcNow, stoppingToken);
                }

                if (messageIds.Count == 0)
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                    continue;
                }

                foreach (var messageId in messageIds)
                {
                    await ProcessOneAsync(messageId, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "The outbox loop failed; retrying in 5 seconds.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task ProcessOneAsync(Guid messageId, CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var outbox = scope.ServiceProvider.GetRequiredService<OutboxRepository>();
            var message = await outbox.GetAsync(messageId, cancellationToken);
            if (message is null)
            {
                return;
            }

            var processor = scope.ServiceProvider.GetRequiredService<SourceEventProcessor>();
            await processor.ProcessAsync(message, cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Failed to process outbox message {MessageId}.", messageId);

            using var scope = scopeFactory.CreateScope();
            var outbox = scope.ServiceProvider.GetRequiredService<OutboxRepository>();
            await outbox.MarkFailedAsync(messageId, exception.Message, clock.UtcNow, cancellationToken);
        }
    }

    private async Task RecoverStuckAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var outbox = scope.ServiceProvider.GetRequiredService<OutboxRepository>();
        await outbox.RecoverStuckAsync(clock.UtcNow, TimeSpan.FromMinutes(5), cancellationToken);
    }
}
