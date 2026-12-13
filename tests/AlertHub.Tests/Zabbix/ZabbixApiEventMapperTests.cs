using System.Text.Json;
using AlertHub.Core.Configuration;
using AlertHub.Infrastructure.Serialization;
using AlertHub.Infrastructure.Zabbix;

namespace AlertHub.Tests.Zabbix;

[TestFixture]
public sealed class ZabbixApiEventMapperTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);

    private static readonly ZabbixOptions Options = new()
    {
        Enabled = true,
        Url = "https://status.example.com/",
        Token = "token",
    };

    [Test]
    public void MapsAnActiveProblemToTheCanonicalPayload()
    {
        var payload = ZabbixApiEventMapper.TryMap(ProblemEvent(), ZabbixApiEventKind.Problem, Options, Now);

        Assert.That(payload, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(payload!.EventId, Is.EqualTo("1001"));
            Assert.That(payload.EventType, Is.EqualTo("problem"));
            Assert.That(payload.EventName, Is.EqualTo("Portal ingress has no robot data"));
            Assert.That(payload.Host, Is.EqualTo("srv-prod-01"));
            Assert.That(payload.Severity, Is.EqualTo("High"));
            Assert.That(payload.Clock, Is.EqualTo(1764590400));
            Assert.That(payload.TriggerKey, Is.EqualTo("portal.ingress.mqtt"));
            Assert.That(payload.EvidenceSummary, Is.EqualTo("last message 4 days ago"));
            Assert.That(payload.ZabbixUrl, Is.EqualTo("https://status.example.com/tr_events.php?eventid=1001"));
            Assert.That(payload.Tags["service"], Is.EqualTo("portal"));
            Assert.That(payload.Tags["env"], Is.EqualTo("prod"));
            Assert.That(payload.Tags["failure_class"], Is.EqualTo("data_flow"));
        });
    }

    [Test]
    public void MapsARecoveryEventAsRecovery()
    {
        var payload = ZabbixApiEventMapper.TryMap(ProblemEvent(), ZabbixApiEventKind.Recovery, Options, Now);

        Assert.That(payload!.EventType, Is.EqualTo("recovery"));
    }

    [Test]
    public void FallsBackToTheTriggerIdWhenTriggerKeyTagIsMissing()
    {
        var apiEvent = ProblemEvent();
        apiEvent.Tags.RemoveAll(tag => tag.Tag == "trigger_key");

        var payload = ZabbixApiEventMapper.TryMap(apiEvent, ZabbixApiEventKind.Problem, Options, Now);

        Assert.That(payload!.TriggerKey, Is.EqualTo("42"));
    }

    [Test]
    public void FallsBackToTheReceivedTimeWhenTheClockIsInvalid()
    {
        var apiEvent = ProblemEvent();
        apiEvent.Clock = "not-a-timestamp";

        var payload = ZabbixApiEventMapper.TryMap(apiEvent, ZabbixApiEventKind.Problem, Options, Now);

        Assert.That(payload!.Clock, Is.EqualTo(Now.ToUnixTimeSeconds()));
    }

    [Test]
    public void SkipsAnEventWithoutTheFailureClassTag()
    {
        var apiEvent = ProblemEvent();
        apiEvent.Tags.RemoveAll(tag => tag.Tag == "failure_class");

        var payload = ZabbixApiEventMapper.TryMap(apiEvent, ZabbixApiEventKind.Problem, Options, Now);

        Assert.That(payload, Is.Null);
    }

    [Test]
    public void SkipsAnEventWithAnEmptyServiceTagValue()
    {
        var apiEvent = ProblemEvent();
        apiEvent.Tags.First(tag => tag.Tag == "service").Value = " ";

        var payload = ZabbixApiEventMapper.TryMap(apiEvent, ZabbixApiEventKind.Problem, Options, Now);

        Assert.That(payload, Is.Null);
    }

    [Test]
    public void ProducesTheSameBodyWhenZabbixReturnsTagsInAnotherOrder()
    {
        var first = ProblemEvent();
        var second = ProblemEvent();
        second.Tags.Reverse();

        var firstBody = JsonSerializer.Serialize(
            ZabbixApiEventMapper.TryMap(first, ZabbixApiEventKind.Problem, Options, Now),
            AlertHubJson.Options
        );
        var secondBody = JsonSerializer.Serialize(
            ZabbixApiEventMapper.TryMap(second, ZabbixApiEventKind.Problem, Options, Now),
            AlertHubJson.Options
        );

        Assert.That(secondBody, Is.EqualTo(firstBody));
    }

    [Test]
    public void MapsTheExistingTargetAndScopeTagsWhenFallbacksAreConfigured()
    {
        var apiEvent = ProblemEvent();
        apiEvent.Hosts[0].Host = "prod.worker03";
        apiEvent.Tags.RemoveAll(tag =>
            tag.Tag is "service" or "env" or "failure_class" or "component" or "trigger_key"
        );
        apiEvent.Tags.Add(new ZabbixApiTag { Tag = "target", Value = "mssql" });
        apiEvent.Tags.Add(new ZabbixApiTag { Tag = "scope", Value = "performance" });

        var options = new ZabbixOptions
        {
            Url = Options.Url,
            ServiceFallbackTag = "target",
            FailureClassFallbackTag = "scope",
            FailureClassValueMap = "performance=capacity",
            EnvironmentFromHost = true,
        };

        var payload = ZabbixApiEventMapper.TryMap(apiEvent, ZabbixApiEventKind.Problem, options, Now);

        Assert.That(payload, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(payload!.Tags["service"], Is.EqualTo("mssql"));
            Assert.That(payload.Tags["env"], Is.EqualTo("prod"));
            Assert.That(payload.Tags["failure_class"], Is.EqualTo("capacity"));
        });
    }

    [Test]
    public void UsesTheDefaultEnvironmentWhenTheHostHasNoPrefix()
    {
        var apiEvent = ProblemEvent();
        apiEvent.Hosts[0].Host = "db01";
        apiEvent.Tags.RemoveAll(tag => tag.Tag is "env" or "failure_class");
        apiEvent.Tags.Add(new ZabbixApiTag { Tag = "scope", Value = "availability" });

        var options = new ZabbixOptions
        {
            Url = Options.Url,
            FailureClassFallbackTag = "scope",
            EnvironmentFromHost = true,
            DefaultEnvironment = "prod",
        };

        var payload = ZabbixApiEventMapper.TryMap(apiEvent, ZabbixApiEventKind.Problem, options, Now);

        Assert.That(payload!.Tags["env"], Is.EqualTo("prod"));
        Assert.That(payload.Tags["failure_class"], Is.EqualTo("availability"));
    }

    [Test]
    public void DoesNotApplyFallbacksWhenTheyAreNotConfigured()
    {
        var apiEvent = ProblemEvent();
        apiEvent.Tags.RemoveAll(tag => tag.Tag is "service" or "env" or "failure_class");
        apiEvent.Tags.Add(new ZabbixApiTag { Tag = "target", Value = "mssql" });
        apiEvent.Tags.Add(new ZabbixApiTag { Tag = "scope", Value = "performance" });

        var payload = ZabbixApiEventMapper.TryMap(apiEvent, ZabbixApiEventKind.Problem, Options, Now);

        Assert.That(payload, Is.Null);
    }

    private static ZabbixApiEvent ProblemEvent() =>
        new()
        {
            EventId = "1001",
            ObjectId = "42",
            Clock = "1764590400",
            Name = "Portal ingress has no robot data",
            Severity = "4",
            OpData = "last message 4 days ago",
            Hosts =
            [
                new ZabbixApiHost
                {
                    HostId = "7",
                    Host = "srv-prod-01",
                    Name = "Production 01",
                },
            ],
            Tags =
            [
                new ZabbixApiTag { Tag = "service", Value = "portal" },
                new ZabbixApiTag { Tag = "env", Value = "prod" },
                new ZabbixApiTag { Tag = "failure_class", Value = "data_flow" },
                new ZabbixApiTag { Tag = "component", Value = "ingress" },
                new ZabbixApiTag { Tag = "trigger_key", Value = "portal.ingress.mqtt" },
            ],
        };
}
