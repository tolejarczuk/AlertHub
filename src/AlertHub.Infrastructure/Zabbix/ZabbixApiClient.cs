using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AlertHub.Core.Configuration;
using Microsoft.Extensions.Options;

namespace AlertHub.Infrastructure.Zabbix;

/// <summary>
/// Read-only JSON-RPC client for the Zabbix 8.0 API. It only asks for trigger
/// problems and trigger recovery events; the token should be a read-only API token.
/// </summary>
public sealed class ZabbixApiClient(HttpClient http, IOptions<AlertHubOptions> options)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private int _requestId;

    public async Task<IReadOnlyList<ZabbixApiEvent>> GetActiveProblemsAsync(
        int limit,
        CancellationToken cancellationToken = default
    )
    {
        var problems = await CallAsync(
            "problem.get",
            new Dictionary<string, object?>
            {
                ["source"] = 0,
                ["object"] = 0,
                ["selectTags"] = "extend",
                ["sortfield"] = new[] { "eventid" },
                ["sortorder"] = "ASC",
                ["limit"] = limit,
            },
            cancellationToken
        );

        if (problems.Count == 0)
        {
            return problems;
        }

        // problem.get does not expose hosts. event.get does, so fetch the host
        // for each problem event in one extra call; the fingerprint needs it.
        var eventIds = problems
            .Select(problem => problem.EventId)
            .Where(eventId => !string.IsNullOrWhiteSpace(eventId))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (eventIds.Length == 0)
        {
            return problems;
        }

        var events = await CallAsync(
            "event.get",
            new Dictionary<string, object?>
            {
                ["eventids"] = eventIds,
                ["selectHosts"] = new[] { "hostid", "host", "name" },
                ["output"] = new[] { "eventid" },
            },
            cancellationToken
        );

        var hostsByEvent = new Dictionary<string, List<ZabbixApiHost>>(StringComparer.Ordinal);
        foreach (var apiEvent in events)
        {
            if (!string.IsNullOrWhiteSpace(apiEvent.EventId))
            {
                hostsByEvent[apiEvent.EventId] = apiEvent.Hosts;
            }
        }

        foreach (var problem in problems)
        {
            if (hostsByEvent.TryGetValue(problem.EventId, out var hosts))
            {
                problem.Hosts = hosts;
            }
        }

        return problems;
    }

    public Task<IReadOnlyList<ZabbixApiEvent>> GetRecoveryEventsAsync(
        DateTimeOffset from,
        DateTimeOffset till,
        int limit,
        CancellationToken cancellationToken = default
    ) =>
        CallAsync(
            "event.get",
            new Dictionary<string, object?>
            {
                ["source"] = 0,
                ["object"] = 0,
                ["value"] = new[] { 0 },
                ["time_from"] = from.ToUnixTimeSeconds(),
                ["time_till"] = till.ToUnixTimeSeconds(),
                ["selectHosts"] = new[] { "hostid", "host", "name" },
                ["selectTags"] = "extend",
                ["sortfield"] = new[] { "clock", "eventid" },
                ["sortorder"] = "ASC",
                ["limit"] = limit,
            },
            cancellationToken
        );

    private async Task<IReadOnlyList<ZabbixApiEvent>> CallAsync(
        string method,
        IReadOnlyDictionary<string, object?> parameters,
        CancellationToken cancellationToken
    )
    {
        var zabbix = options.Value.Zabbix;

        using var request = new HttpRequestMessage(HttpMethod.Post, "api_jsonrpc.php")
        {
            Content = JsonContent.Create(
                new ZabbixRequest
                {
                    Method = method,
                    Params = parameters,
                    Id = Interlocked.Increment(ref _requestId),
                },
                options: Json
            ),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", zabbix.Token.Trim());

        using var response = await http.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new ZabbixApiException(
                $"Zabbix API returned HTTP {(int)response.StatusCode} for {method}: {Truncate(body)}"
            );
        }

        ZabbixResponse? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<ZabbixResponse>(body, Json);
        }
        catch (JsonException exception)
        {
            throw new ZabbixApiException($"Zabbix API returned invalid JSON for {method}.", exception);
        }

        if (envelope?.Error is { } error)
        {
            throw new ZabbixApiException(
                $"Zabbix API error {error.Code} for {method}: {error.Message} {error.Data}".Trim()
            );
        }

        return envelope?.Result ?? [];
    }

    private static string Truncate(string value) =>
        value.Length <= 300 ? value : string.Concat(value.AsSpan(0, 300), "...");

    private sealed class ZabbixRequest
    {
        [JsonPropertyName("jsonrpc")]
        public string JsonRpc { get; init; } = "2.0";

        [JsonPropertyName("method")]
        public required string Method { get; init; }

        [JsonPropertyName("params")]
        public required IReadOnlyDictionary<string, object?> Params { get; init; }

        [JsonPropertyName("id")]
        public int Id { get; init; }
    }

    private sealed class ZabbixResponse
    {
        [JsonPropertyName("result")]
        public List<ZabbixApiEvent>? Result { get; init; }

        [JsonPropertyName("error")]
        public ZabbixApiError? Error { get; init; }
    }

    private sealed class ZabbixApiError
    {
        [JsonPropertyName("code")]
        public int Code { get; init; }

        [JsonPropertyName("message")]
        public string Message { get; init; } = "";

        [JsonPropertyName("data")]
        public string Data { get; init; } = "";
    }
}

public sealed class ZabbixApiException(string message, Exception? innerException = null)
    : Exception(message, innerException);

public sealed class ZabbixApiEvent
{
    [JsonPropertyName("eventid")]
    public string EventId { get; set; } = "";

    [JsonPropertyName("objectid")]
    public string? ObjectId { get; set; }

    [JsonPropertyName("clock")]
    public string? Clock { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("severity")]
    public string? Severity { get; set; }

    [JsonPropertyName("opdata")]
    public string? OpData { get; set; }

    [JsonPropertyName("suppressed")]
    public string? Suppressed { get; set; }

    [JsonPropertyName("hosts")]
    public List<ZabbixApiHost> Hosts { get; set; } = [];

    [JsonPropertyName("tags")]
    public List<ZabbixApiTag> Tags { get; set; } = [];
}

public sealed class ZabbixApiHost
{
    [JsonPropertyName("hostid")]
    public string? HostId { get; set; }

    [JsonPropertyName("host")]
    public string? Host { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }
}

public sealed class ZabbixApiTag
{
    [JsonPropertyName("tag")]
    public string Tag { get; set; } = "";

    [JsonPropertyName("value")]
    public string? Value { get; set; }
}
