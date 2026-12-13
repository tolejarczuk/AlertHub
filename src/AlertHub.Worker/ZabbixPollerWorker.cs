using System.Text.Json;
using AlertHub.Core.Abstractions;
using AlertHub.Core.Configuration;
using AlertHub.Infrastructure.Ingest;
using AlertHub.Infrastructure.Serialization;
using AlertHub.Infrastructure.Zabbix;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AlertHub.Worker;

/// <summary>
/// Pulls active trigger problems and recent recovery events from the Zabbix API
/// and feeds them through the same canonical ingest path as the webhook. This is
/// the path that makes Alert Hub work when the webhook is not configured or was
/// missed while Alert Hub was down.
/// </summary>
public sealed class ZabbixPollerWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<AlertHubOptions> options,
    ILogger<ZabbixPollerWorker> logger
) : BackgroundService
{
    private readonly HashSet<string> _knownProblemEventIds = new(StringComparer.Ordinal);
    private DateTimeOffset? _lastRecoveryPoll;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value.Zabbix;
        if (!settings.Enabled)
        {
            logger.LogInformation("Zabbix API polling is disabled (AlertHub:Zabbix:Enabled=false).");
            return;
        }

        logger.LogInformation(
            "Zabbix API polling enabled for {Url} every {Interval} s; initial lookback {Lookback} s.",
            settings.Url,
            settings.PollIntervalSeconds,
            settings.InitialLookbackSeconds
        );

        var interval = TimeSpan.FromSeconds(settings.PollIntervalSeconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            var stats = new PollStats();

            try
            {
                await PollAsync(settings, stats, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(
                    exception,
                    "The Zabbix poll failed; retrying in {Interval} s.",
                    settings.PollIntervalSeconds
                );
            }

            LogStats(stats);

            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task PollAsync(ZabbixOptions settings, PollStats stats, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var api = scope.ServiceProvider.GetRequiredService<ZabbixApiClient>();
        var ingest = scope.ServiceProvider.GetRequiredService<ZabbixIngestService>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();
        var now = clock.UtcNow;

        var recoveryFrom = _lastRecoveryPoll is { } last
            ? last - TimeSpan.FromSeconds(Math.Max(0, settings.OverlapSeconds))
            : now - TimeSpan.FromSeconds(Math.Max(0, settings.InitialLookbackSeconds));

        // Recoveries first. A problem that recovered before this poll is no longer
        // returned by problem.get, and a recovery must not overtake its problem in
        // the outbox.
        try
        {
            var recoveries = await api.GetRecoveryEventsAsync(
                recoveryFrom,
                now,
                settings.MaxEventsPerPoll,
                cancellationToken
            );
            stats.Recoveries = recoveries.Count;

            if (recoveries.Count >= settings.MaxEventsPerPoll)
            {
                logger.LogWarning(
                    "The Zabbix recovery query reached the {Limit}-event cap; some recoveries in {From:O}..{To:O} may be missing. Increase AlertHub:Zabbix:MaxEventsPerPoll or lower the poll interval.",
                    settings.MaxEventsPerPoll,
                    recoveryFrom,
                    now
                );
            }

            foreach (var recovery in recoveries)
            {
                stats.Add(
                    await IngestAsync(recovery, ZabbixApiEventKind.Recovery, settings, ingest, now, cancellationToken)
                );
            }

            _lastRecoveryPoll = now;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Fetching Zabbix recovery events failed; the next poll retries from {From:O}.",
                recoveryFrom
            );
        }

        try
        {
            var problems = await api.GetActiveProblemsAsync(settings.MaxEventsPerPoll, cancellationToken);
            stats.Problems = problems.Count;

            if (problems.Count >= settings.MaxEventsPerPoll)
            {
                logger.LogWarning(
                    "The Zabbix problem query reached the {Limit}-event cap; some active problems were not read.",
                    settings.MaxEventsPerPoll
                );
            }

            var activeIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var problem in problems)
            {
                if (string.IsNullOrWhiteSpace(problem.EventId))
                {
                    continue;
                }

                activeIds.Add(problem.EventId);
                if (_knownProblemEventIds.Contains(problem.EventId))
                {
                    continue;
                }

                if (problem.Suppressed == "1")
                {
                    logger.LogDebug("Skipped suppressed Zabbix problem {EventId}.", problem.EventId);
                    continue;
                }

                var outcome = await IngestAsync(
                    problem,
                    ZabbixApiEventKind.Problem,
                    settings,
                    ingest,
                    now,
                    cancellationToken
                );
                stats.Add(outcome);

                if (outcome != IngestOutcome.Failed)
                {
                    _knownProblemEventIds.Add(problem.EventId);
                }
            }

            _knownProblemEventIds.IntersectWith(activeIds);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Fetching active Zabbix problems failed; the next poll retries in full.");
        }
    }

    private async Task<IngestOutcome> IngestAsync(
        ZabbixApiEvent apiEvent,
        ZabbixApiEventKind kind,
        ZabbixOptions settings,
        ZabbixIngestService ingest,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var payload = ZabbixApiEventMapper.TryMap(apiEvent, kind, settings, now);
        if (payload is null)
        {
            logger.LogDebug(
                "Skipped Zabbix event {EventId}; it does not carry the service, env and failure_class tags.",
                apiEvent.EventId
            );
            return IngestOutcome.Skipped;
        }

        var body = JsonSerializer.Serialize(payload, AlertHubJson.Options);

        try
        {
            var result = await ingest.IngestAsync(body, cancellationToken);

            if (result.Status == "conflict")
            {
                logger.LogWarning(
                    "Zabbix event {EventId} already exists with different content; the first version is kept.",
                    apiEvent.EventId
                );
            }

            return result.Status switch
            {
                "accepted" => IngestOutcome.Accepted,
                "duplicate" => IngestOutcome.Duplicate,
                "conflict" => IngestOutcome.Conflict,
                _ => IngestOutcome.Accepted,
            };
        }
        catch (IngestValidationException exception)
        {
            logger.LogWarning("Zabbix event {EventId} was rejected: {Reason}", apiEvent.EventId, exception.Message);
            return IngestOutcome.Invalid;
        }
    }

    private void LogStats(PollStats stats)
    {
        if (stats.Total == 0)
        {
            logger.LogDebug(
                "Zabbix poll: {Problems} active problems, {Recoveries} recoveries; all already known.",
                stats.Problems,
                stats.Recoveries
            );
            return;
        }

        logger.LogInformation(
            "Zabbix poll: {Problems} active problems, {Recoveries} recoveries; {Accepted} accepted, {Duplicate} duplicate, {Conflict} conflict, {Skipped} untagged, {Invalid} invalid.",
            stats.Problems,
            stats.Recoveries,
            stats.Accepted,
            stats.Duplicate,
            stats.Conflict,
            stats.Skipped,
            stats.Invalid
        );
    }

    private enum IngestOutcome
    {
        Accepted,
        Duplicate,
        Conflict,
        Skipped,
        Invalid,
        Failed,
    }

    private sealed class PollStats
    {
        public int Problems { get; set; }

        public int Recoveries { get; set; }

        public int Accepted { get; private set; }

        public int Duplicate { get; private set; }

        public int Conflict { get; private set; }

        public int Skipped { get; private set; }

        public int Invalid { get; private set; }

        public int Total => Accepted + Duplicate + Conflict + Skipped + Invalid;

        public void Add(IngestOutcome outcome)
        {
            switch (outcome)
            {
                case IngestOutcome.Accepted:
                    Accepted++;
                    break;
                case IngestOutcome.Duplicate:
                    Duplicate++;
                    break;
                case IngestOutcome.Conflict:
                    Conflict++;
                    break;
                case IngestOutcome.Skipped:
                    Skipped++;
                    break;
                case IngestOutcome.Invalid:
                    Invalid++;
                    break;
            }
        }
    }
}
