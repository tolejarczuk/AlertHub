using AlertHub.Core.Configuration;
using AlertHub.Infrastructure.Ingest;

namespace AlertHub.Infrastructure.Zabbix;

public enum ZabbixApiEventKind
{
    Problem,
    Recovery,
}

/// <summary>
/// Maps a Zabbix API event into the same canonical payload the webhook sends, so
/// both transports share one ingest path, one fingerprint and one incident.
/// Events without the service, env and failure_class tags are not in scope and
/// are skipped instead of guessed. The only exception is an explicitly
/// configured fallback (for example target -> service); without that
/// configuration the event stays out of scope.
/// </summary>
public static class ZabbixApiEventMapper
{
    public static ZabbixEventPayload? TryMap(
        ZabbixApiEvent apiEvent,
        ZabbixApiEventKind kind,
        ZabbixOptions options,
        DateTimeOffset now
    )
    {
        if (string.IsNullOrWhiteSpace(apiEvent.EventId))
        {
            return null;
        }

        var tags = BuildTags(apiEvent);
        var host = apiEvent.Hosts.FirstOrDefault()?.Host ?? apiEvent.Hosts.FirstOrDefault()?.Name;
        ApplyFallbacks(tags, host, options);

        if (!HasRequiredTags(tags))
        {
            return null;
        }

        var clock = long.TryParse(apiEvent.Clock, out var parsedClock) ? parsedClock : now.ToUnixTimeSeconds();
        var triggerKey = tags.GetValueOrDefault("trigger_key") ?? apiEvent.ObjectId ?? apiEvent.Name;

        return new ZabbixEventPayload
        {
            EventId = apiEvent.EventId.Trim(),
            EventType = kind == ZabbixApiEventKind.Recovery ? "recovery" : "problem",
            EventName = apiEvent.Name,
            Host = host ?? "",
            Severity = SeverityName(apiEvent.Severity),
            Clock = clock,
            Tags = tags,
            TriggerKey = triggerKey,
            EvidenceSummary = string.IsNullOrWhiteSpace(apiEvent.OpData) ? apiEvent.Name : apiEvent.OpData,
            ZabbixUrl =
                $"{options.Url.TrimEnd('/')}/tr_events.php?eventid={Uri.EscapeDataString(apiEvent.EventId.Trim())}",
        };
    }

    private static bool HasRequiredTags(IReadOnlyDictionary<string, string> tags)
    {
        var environment = tags.GetValueOrDefault("env") ?? tags.GetValueOrDefault("environment");

        return !string.IsNullOrWhiteSpace(tags.GetValueOrDefault("service"))
            && !string.IsNullOrWhiteSpace(environment)
            && !string.IsNullOrWhiteSpace(tags.GetValueOrDefault("failure_class"));
    }

    private static void ApplyFallbacks(SortedDictionary<string, string> tags, string? host, ZabbixOptions options)
    {
        if (
            !tags.ContainsKey("service")
            && !string.IsNullOrWhiteSpace(options.ServiceFallbackTag)
            && tags.TryGetValue(options.ServiceFallbackTag, out var service)
            && !string.IsNullOrWhiteSpace(service)
        )
        {
            tags["service"] = service;
        }

        if (!tags.ContainsKey("env") && !tags.ContainsKey("environment"))
        {
            var environment = options.EnvironmentFromHost ? EnvironmentFromHostName(host) : null;
            if (string.IsNullOrWhiteSpace(environment) && !string.IsNullOrWhiteSpace(options.DefaultEnvironment))
            {
                environment = options.DefaultEnvironment;
            }

            if (!string.IsNullOrWhiteSpace(environment))
            {
                tags["env"] = environment;
            }
        }

        if (
            !tags.ContainsKey("failure_class")
            && !string.IsNullOrWhiteSpace(options.FailureClassFallbackTag)
            && tags.TryGetValue(options.FailureClassFallbackTag, out var failureClass)
            && !string.IsNullOrWhiteSpace(failureClass)
        )
        {
            tags["failure_class"] = MapFailureClass(failureClass, options.FailureClassValueMap);
        }
    }

    private static string? EnvironmentFromHostName(string? host)
    {
        var name = host?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        if (name.StartsWith("prod", StringComparison.Ordinal))
        {
            return "prod";
        }

        if (name.StartsWith("stag", StringComparison.Ordinal))
        {
            return "staging";
        }

        if (name.StartsWith("test", StringComparison.Ordinal))
        {
            return "test";
        }

        return name.StartsWith("dev", StringComparison.Ordinal) ? "dev" : null;
    }

    private static string MapFailureClass(string value, string valueMap)
    {
        foreach (
            var pair in valueMap.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        )
        {
            var separator = pair.IndexOf('=');
            if (separator <= 0)
            {
                continue;
            }

            var from = pair[..separator].Trim();
            var to = pair[(separator + 1)..].Trim();
            if (string.Equals(from, value, StringComparison.OrdinalIgnoreCase))
            {
                return to;
            }
        }

        return value;
    }

    private static SortedDictionary<string, string> BuildTags(ZabbixApiEvent apiEvent)
    {
        var tags = new SortedDictionary<string, string>(StringComparer.Ordinal);

        foreach (var tag in apiEvent.Tags)
        {
            if (string.IsNullOrWhiteSpace(tag.Tag))
            {
                continue;
            }

            tags[tag.Tag.Trim()] = tag.Value?.Trim() ?? "";
        }

        return tags;
    }

    private static string? SeverityName(string? severity) =>
        severity?.Trim() switch
        {
            "0" => "Not classified",
            "1" => "Information",
            "2" => "Warning",
            "3" => "Average",
            "4" => "High",
            "5" => "Disaster",
            null or "" => null,
            _ => severity.Trim(),
        };
}
