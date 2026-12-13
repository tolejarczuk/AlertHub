namespace AlertHub.Core.Configuration;

public sealed class AlertHubOptions
{
    public const string SectionName = "AlertHub";

    public string ConfigPath { get; set; } = "config";

    public string IncidentBaseUrl { get; set; } = "http://localhost:8081";

    public string ApiBaseUrl { get; set; } = "http://localhost:8080";

    public string ArtifactsPath { get; set; } = "artifacts";

    public HmacOptions Hmac { get; set; } = new();

    public NotificationOptions Notifications { get; set; } = new();

    public ZabbixOptions Zabbix { get; set; } = new();
}

public sealed class HmacOptions
{
    public string Secret { get; set; } = "";

    public string ProbeSecret { get; set; } = "";

    public int ToleranceSeconds { get; set; } = 300;
}

public sealed class NotificationOptions
{
    public string Mode { get; set; } = "File";

    public string? TeamsWebhookUrl { get; set; }

    public string? FilePath { get; set; }
}

/// <summary>
/// Read-only Zabbix API polling. The webhook path is push; this path pulls the
/// same events so a missed webhook or a restart does not lose an incident.
/// </summary>
public sealed class ZabbixOptions
{
    public bool Enabled { get; set; }

    public string Url { get; set; } = "";

    public string Token { get; set; } = "";

    /// <summary>How often active problems and recovery events are pulled.</summary>
    public int PollIntervalSeconds { get; set; } = 60;

    /// <summary>
    /// How far back the first poll looks for recovery events and how much history
    /// is ingested after a restart. Active problems are always read in full.
    /// </summary>
    public int InitialLookbackSeconds { get; set; } = 3600;

    /// <summary>Overlap between two polls so an event on the boundary is not missed.</summary>
    public int OverlapSeconds { get; set; } = 60;

    public int TimeoutSeconds { get; set; } = 30;

    public int MaxEventsPerPoll { get; set; } = 500;

    /// <summary>
    /// Explicit fallbacks for instances whose existing tags do not use the
    /// canonical names. Empty by default: an event without service/env/
    /// failure_class is only in scope when one of these is configured.
    /// </summary>
    public string? ServiceFallbackTag { get; set; }

    public string? FailureClassFallbackTag { get; set; }

    /// <summary>Comma-separated value map, e.g. <c>performance=capacity</c>.</summary>
    public string FailureClassValueMap { get; set; } = "";

    public bool EnvironmentFromHost { get; set; }

    public string? DefaultEnvironment { get; set; }
}

public sealed class ConfigurationException : Exception
{
    public ConfigurationException(string message)
        : base(message) { }

    public ConfigurationException(string message, Exception innerException)
        : base(message, innerException) { }
}
