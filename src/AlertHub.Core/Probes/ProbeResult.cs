using System.Text.Json.Serialization;
using AlertHub.Core.Model;

namespace AlertHub.Core.Probes;

public sealed record ProbeResult(
    string ProbeId,
    string DisplayName,
    string Service,
    string? Component,
    string Target,
    AlertEnvironment Environment,
    FailureClass FailureClass,
    ProbeStatus Status,
    DateTimeOffset ObservedAt,
    long? LatencyMs,
    IReadOnlyDictionary<string, string> Metrics,
    Evidence Evidence
);

public sealed record ProbeEvidencePayload
{
    [JsonPropertyName("summary")]
    public string Summary { get; init; } = "";

    [JsonPropertyName("details")]
    public Dictionary<string, string>? Details { get; init; }
}

public sealed record ProbeResultPayload
{
    [JsonPropertyName("probe_id")]
    public string ProbeId { get; init; } = "";

    [JsonPropertyName("display_name")]
    public string DisplayName { get; init; } = "";

    [JsonPropertyName("service")]
    public string Service { get; init; } = "";

    [JsonPropertyName("component")]
    public string? Component { get; init; }

    [JsonPropertyName("target")]
    public string Target { get; init; } = "";

    [JsonPropertyName("environment")]
    public string Environment { get; init; } = "";

    [JsonPropertyName("failure_class")]
    public string FailureClass { get; init; } = "";

    [JsonPropertyName("status")]
    public string Status { get; init; } = "";

    [JsonPropertyName("observed_at")]
    public DateTimeOffset ObservedAt { get; init; }

    [JsonPropertyName("latency_ms")]
    public long? LatencyMs { get; init; }

    [JsonPropertyName("metrics")]
    public Dictionary<string, string> Metrics { get; init; } = [];

    [JsonPropertyName("evidence")]
    public ProbeEvidencePayload Evidence { get; init; } = new();

    public ProbeResult ToDomain()
    {
        var probeId = Require(ProbeId, "probe_id");
        var service = Require(Service, "service");
        var target = Require(Target, "target");
        var displayName = string.IsNullOrWhiteSpace(DisplayName) ? probeId : DisplayName.Trim();

        if (!AlertEnumText.TryParseEnvironment(Environment, out var environment))
        {
            throw new ArgumentException($"Invalid probe environment '{Environment}'.");
        }

        if (!AlertEnumText.TryParseFailureClass(FailureClass, out var failureClass))
        {
            throw new ArgumentException($"Invalid probe failure_class '{FailureClass}'.");
        }

        var status = Status?.Trim().ToLowerInvariant() switch
        {
            "ok" => ProbeStatus.Ok,
            "fail" => ProbeStatus.Fail,
            "error" => ProbeStatus.Error,
            _ => throw new ArgumentException($"Invalid probe status '{Status}'; expected ok, fail or error."),
        };

        if (ObservedAt == default)
        {
            throw new ArgumentException("probe observed_at is required.");
        }

        return new ProbeResult(
            probeId,
            displayName,
            service,
            string.IsNullOrWhiteSpace(Component) ? null : Component.Trim(),
            target,
            environment,
            failureClass,
            status,
            ObservedAt,
            LatencyMs,
            Metrics is null ? new Dictionary<string, string>() : new Dictionary<string, string>(Metrics),
            new Evidence(
                string.IsNullOrWhiteSpace(Evidence?.Summary) ? $"{probeId} reported {status}" : Evidence.Summary,
                Evidence?.Details is null ? null : new Dictionary<string, string>(Evidence.Details)
            )
        );
    }

    public static ProbeResultPayload From(ProbeResult result) =>
        new()
        {
            ProbeId = result.ProbeId,
            DisplayName = result.DisplayName,
            Service = result.Service,
            Component = result.Component,
            Target = result.Target,
            Environment = result.Environment.ToWire(),
            FailureClass = result.FailureClass.ToWire(),
            Status = result.Status switch
            {
                ProbeStatus.Ok => "ok",
                ProbeStatus.Fail => "fail",
                ProbeStatus.Error => "error",
                _ => throw new ArgumentOutOfRangeException(nameof(result), result.Status, null),
            },
            ObservedAt = result.ObservedAt,
            LatencyMs = result.LatencyMs,
            Metrics = new Dictionary<string, string>(result.Metrics),
            Evidence = new ProbeEvidencePayload
            {
                Summary = result.Evidence.Summary,
                Details = result.Evidence.Details is null
                    ? null
                    : new Dictionary<string, string>(result.Evidence.Details),
            },
        };

    private static string Require(string? value, string field) =>
        string.IsNullOrWhiteSpace(value)
            ? throw new ArgumentException($"Missing probe field '{field}'.")
            : value.Trim();
}
