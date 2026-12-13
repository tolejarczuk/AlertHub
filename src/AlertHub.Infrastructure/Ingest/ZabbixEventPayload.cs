using System.Text.Json.Serialization;

namespace AlertHub.Infrastructure.Ingest;

public sealed class ZabbixEventPayload
{
    [JsonPropertyName("event_id")]
    public string EventId { get; set; } = "";

    [JsonPropertyName("event_type")]
    public string? EventType { get; set; }

    [JsonPropertyName("event_name")]
    public string EventName { get; set; } = "";

    [JsonPropertyName("host")]
    public string Host { get; set; } = "";

    [JsonPropertyName("severity")]
    public string? Severity { get; set; }

    [JsonPropertyName("clock")]
    public long? Clock { get; set; }

    [JsonPropertyName("tags")]
    public SortedDictionary<string, string> Tags { get; set; } = new(StringComparer.Ordinal);

    [JsonPropertyName("trigger_key")]
    public string? TriggerKey { get; set; }

    [JsonPropertyName("evidence_summary")]
    public string? EvidenceSummary { get; set; }

    [JsonPropertyName("zabbix_url")]
    public string? ZabbixUrl { get; set; }
}

public sealed class IngestValidationException(string message) : Exception(message);

public sealed record IngestResult(Guid? EventId, string Status);
