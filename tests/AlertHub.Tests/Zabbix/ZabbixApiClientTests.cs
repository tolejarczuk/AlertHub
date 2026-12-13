using System.Net;
using System.Text;
using System.Text.Json;
using AlertHub.Core.Configuration;
using AlertHub.Infrastructure.Zabbix;
using Microsoft.Extensions.Options;

namespace AlertHub.Tests.Zabbix;

[TestFixture]
public sealed class ZabbixApiClientTests
{
    private static readonly DateTimeOffset From = new(2026, 12, 13, 11, 58, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Till = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task SendsAReadOnlyEventGetWithABearerToken()
    {
        var handler = new StubHandler(
            """
            {
              "jsonrpc": "2.0",
              "result": [
                {
                  "eventid": "20",
                  "objectid": "22395",
                  "clock": "1764590300",
                  "value": "0",
                  "name": "Load average is too high",
                  "severity": "3",
                  "opdata": "load 1.6",
                  "suppressed": "0",
                  "hosts": [{ "hostid": "7", "host": "srv-prod-01", "name": "Production 01" }],
                  "tags": [{ "tag": "service", "value": "portal" }]
                }
              ],
              "id": 1
            }
            """
        );
        var client = CreateClient(handler);

        var events = await client.GetRecoveryEventsAsync(From, Till, 250);

        Assert.Multiple(() =>
        {
            Assert.That(events, Has.Count.EqualTo(1));
            Assert.That(events[0].EventId, Is.EqualTo("20"));
            Assert.That(events[0].Hosts[0].Host, Is.EqualTo("srv-prod-01"));
            Assert.That(events[0].Tags[0].Tag, Is.EqualTo("service"));
            Assert.That(events[0].Suppressed, Is.EqualTo("0"));
            Assert.That(handler.Request!.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(handler.Request.RequestUri!.ToString(), Is.EqualTo("https://zabbix.example/api_jsonrpc.php"));
            Assert.That(handler.Request.Headers.Authorization!.Scheme, Is.EqualTo("Bearer"));
            Assert.That(handler.Request.Headers.Authorization.Parameter, Is.EqualTo("read-only-token"));
        });

        using var body = JsonDocument.Parse(handler.RequestBody!);
        var root = body.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("method").GetString(), Is.EqualTo("event.get"));
            Assert.That(root.GetProperty("params").GetProperty("value")[0].GetInt32(), Is.EqualTo(0));
            Assert.That(
                root.GetProperty("params").GetProperty("time_from").GetInt64(),
                Is.EqualTo(From.ToUnixTimeSeconds())
            );
            Assert.That(
                root.GetProperty("params").GetProperty("time_till").GetInt64(),
                Is.EqualTo(Till.ToUnixTimeSeconds())
            );
            Assert.That(root.GetProperty("params").GetProperty("limit").GetInt32(), Is.EqualTo(250));
            Assert.That(root.GetProperty("params").GetProperty("selectTags").GetString(), Is.EqualTo("extend"));
            Assert.That(root.TryGetProperty("auth", out _), Is.False);
        });
    }

    [Test]
    public async Task SendsProblemGetForUnresolvedTriggerProblems()
    {
        var handler = new StubHandler("""{"jsonrpc":"2.0","result":[],"id":1}""");
        var client = CreateClient(handler);

        var events = await client.GetActiveProblemsAsync(50);

        Assert.That(events, Is.Empty);

        using var body = JsonDocument.Parse(handler.RequestBody!);
        var root = body.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("method").GetString(), Is.EqualTo("problem.get"));
            Assert.That(root.GetProperty("params").GetProperty("source").GetInt32(), Is.EqualTo(0));
            Assert.That(root.GetProperty("params").GetProperty("object").GetInt32(), Is.EqualTo(0));
            Assert.That(root.GetProperty("params").GetProperty("limit").GetInt32(), Is.EqualTo(50));
            Assert.That(root.GetProperty("params").TryGetProperty("value", out _), Is.False);
        });
    }

    [Test]
    public async Task FetchesHostsWithEventGetBecauseProblemGetHasNoHosts()
    {
        var handler = new StubHandler(
            """
            {
              "jsonrpc": "2.0",
              "result": [
                {
                  "eventid": "1001",
                  "objectid": "42",
                  "clock": "1764590400",
                  "name": "Portal ingress has no robot data",
                  "severity": "4",
                  "opdata": "last message 4 days ago",
                  "tags": [{ "tag": "service", "value": "portal" }]
                }
              ],
              "id": 1
            }
            """,
            """
            {
              "jsonrpc": "2.0",
              "result": [
                {
                  "eventid": "1001",
                  "hosts": [{ "hostid": "7", "host": "srv-prod-01", "name": "Production 01" }]
                }
              ],
              "id": 1
            }
            """
        );
        var client = CreateClient(handler);

        var problems = await client.GetActiveProblemsAsync(50);

        Assert.That(problems[0].Hosts[0].Host, Is.EqualTo("srv-prod-01"));
        Assert.That(handler.RequestBodies, Has.Count.EqualTo(2));

        using var first = JsonDocument.Parse(handler.RequestBodies[0]);
        Assert.Multiple(() =>
        {
            Assert.That(first.RootElement.GetProperty("method").GetString(), Is.EqualTo("problem.get"));
            Assert.That(first.RootElement.GetProperty("params").TryGetProperty("selectHosts", out _), Is.False);
        });

        using var second = JsonDocument.Parse(handler.RequestBodies[1]);
        Assert.Multiple(() =>
        {
            Assert.That(second.RootElement.GetProperty("method").GetString(), Is.EqualTo("event.get"));
            Assert.That(
                second.RootElement.GetProperty("params").GetProperty("eventids")[0].GetString(),
                Is.EqualTo("1001")
            );
        });
    }

    [Test]
    public void SurfacesAZabbixApiError()
    {
        var handler = new StubHandler(
            """{"jsonrpc":"2.0","error":{"code":-32602,"message":"Invalid params.","data":"Invalid parameter"},"id":1}"""
        );
        var client = CreateClient(handler);

        var exception = Assert.ThrowsAsync<ZabbixApiException>(() => client.GetActiveProblemsAsync(50));

        Assert.That(exception!.Message, Does.Contain("Invalid params."));
        Assert.That(exception.Message, Does.Contain("-32602"));
    }

    private static ZabbixApiClient CreateClient(StubHandler handler)
    {
        var options = Options.Create(
            new AlertHubOptions
            {
                Zabbix = new ZabbixOptions
                {
                    Enabled = true,
                    Url = "https://zabbix.example",
                    Token = "read-only-token",
                },
            }
        );

        return new ZabbixApiClient(
            new HttpClient(handler) { BaseAddress = new Uri("https://zabbix.example/") },
            options
        );
    }

    private sealed class StubHandler(params string[] responseBodies) : HttpMessageHandler
    {
        private int _index;

        public List<HttpRequestMessage> Requests { get; } = [];

        public List<string> RequestBodies { get; } = [];

        public HttpRequestMessage? Request => Requests.LastOrDefault();

        public string? RequestBody => RequestBodies.LastOrDefault();

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Requests.Add(request);
            RequestBodies.Add(
                request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken)
            );

            var body = responseBodies[Math.Min(_index, responseBodies.Length - 1)];
            _index++;

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
        }
    }
}
