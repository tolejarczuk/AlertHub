namespace AlertHub.Core.Model;

public sealed record SourceEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();

    public required string SchemaVersion { get; init; }

    public required string Source { get; init; }

    public required string SourceEventId { get; init; }

    public required SourceEventType EventType { get; init; }

    public required DateTimeOffset SourceTimestamp { get; init; }

    public required DateTimeOffset ReceivedAt { get; init; }

    public required string Service { get; init; }

    public string? Component { get; init; }

    public required AlertEnvironment Environment { get; init; }

    public string? Host { get; init; }

    public required string TriggerKey { get; init; }

    public required string TriggerName { get; init; }

    public required FailureClass FailureClass { get; init; }

    public string? SeverityRaw { get; init; }

    public IReadOnlyDictionary<string, string> Tags { get; init; } = new Dictionary<string, string>();

    public required Evidence Evidence { get; init; }

    public SourceLinks? Links { get; init; }

    public string? RawPayloadRef { get; init; }

    public string? PayloadHash { get; init; }

    public string? Tag(string key) => Tags.TryGetValue(key, out var value) ? value : null;
}

public sealed record Evidence(string Summary, IReadOnlyDictionary<string, string>? Details = null);

public sealed record SourceLinks(string? ZabbixEvent = null, string? Runbook = null);
