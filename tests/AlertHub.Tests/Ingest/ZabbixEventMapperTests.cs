using AlertHub.Core.Model;
using AlertHub.Infrastructure.Ingest;

namespace AlertHub.Tests.Ingest;

[TestFixture]
public sealed class ZabbixEventMapperTests
{
    private static readonly DateTimeOffset ReceivedAt = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void MapsAValidProblemEvent()
    {
        var sourceEvent = ZabbixEventMapper.Map(ValidPayload(), ReceivedAt);

        Assert.Multiple(() =>
        {
            Assert.That(sourceEvent.Source, Is.EqualTo("zabbix"));
            Assert.That(sourceEvent.SourceEventId, Is.EqualTo("event-1"));
            Assert.That(sourceEvent.EventType, Is.EqualTo(SourceEventType.Problem));
            Assert.That(sourceEvent.Service, Is.EqualTo("portal"));
            Assert.That(sourceEvent.Component, Is.EqualTo("ingress"));
            Assert.That(sourceEvent.Environment, Is.EqualTo(AlertEnvironment.Prod));
            Assert.That(sourceEvent.FailureClass, Is.EqualTo(FailureClass.DataFlow));
            Assert.That(sourceEvent.TriggerKey, Is.EqualTo("portal.ingress.mqtt"));
            Assert.That(sourceEvent.Evidence.Summary, Is.EqualTo("no messages"));
            Assert.That(sourceEvent.Links?.ZabbixEvent, Is.EqualTo("https://zabbix.example/event/1"));
            Assert.That(sourceEvent.Links?.Runbook, Is.EqualTo("https://runbook.example/portal"));
        });
    }

    [Test]
    public void MapsARecoveryEvent()
    {
        var payload = ValidPayload();
        payload.EventType = "recovery";

        var sourceEvent = ZabbixEventMapper.Map(payload, ReceivedAt);

        Assert.That(sourceEvent.EventType, Is.EqualTo(SourceEventType.Recovery));
    }

    [Test]
    public void UsesTheEventNameWhenNoTriggerKeyIsProvided()
    {
        var payload = ValidPayload();
        payload.TriggerKey = null;

        var sourceEvent = ZabbixEventMapper.Map(payload, ReceivedAt);

        Assert.That(sourceEvent.TriggerKey, Is.EqualTo(payload.EventName));
    }

    [Test]
    public void FallsBackToTheReceivedTimeWhenTheClockIsMissing()
    {
        var payload = ValidPayload();
        payload.Clock = null;

        var sourceEvent = ZabbixEventMapper.Map(payload, ReceivedAt);

        Assert.That(sourceEvent.SourceTimestamp, Is.EqualTo(ReceivedAt));
    }

    [Test]
    public void RejectsAMissingServiceTag()
    {
        var payload = ValidPayload();
        payload.Tags.Remove("service");

        var exception = Assert.Throws<IngestValidationException>(() => ZabbixEventMapper.Map(payload, ReceivedAt));

        Assert.That(exception!.Message, Does.Contain("service"));
    }

    [Test]
    public void RejectsAnInvalidEnvironment()
    {
        var payload = ValidPayload();
        payload.Tags["env"] = "production-ish";

        var exception = Assert.Throws<IngestValidationException>(() => ZabbixEventMapper.Map(payload, ReceivedAt));

        Assert.That(exception!.Message, Does.Contain("env"));
    }

    [Test]
    public void RejectsAnUnknownFailureClass()
    {
        var payload = ValidPayload();
        payload.Tags["failure_class"] = "explosion";

        var exception = Assert.Throws<IngestValidationException>(() => ZabbixEventMapper.Map(payload, ReceivedAt));

        Assert.That(exception!.Message, Does.Contain("failure_class"));
    }

    [Test]
    public void RejectsAMissingEventId()
    {
        var payload = ValidPayload();
        payload.EventId = "";

        Assert.Throws<IngestValidationException>(() => ZabbixEventMapper.Map(payload, ReceivedAt));
    }

    private static ZabbixEventPayload ValidPayload() =>
        new()
        {
            EventId = "event-1",
            EventType = "problem",
            EventName = "No MQTT messages received",
            Host = "prod-ingress-01",
            Severity = "High",
            Clock = ReceivedAt.ToUnixTimeSeconds(),
            TriggerKey = "portal.ingress.mqtt",
            EvidenceSummary = "no messages",
            ZabbixUrl = "https://zabbix.example/event/1",
            Tags = new SortedDictionary<string, string>(StringComparer.Ordinal)
            {
                ["service"] = "portal",
                ["env"] = "prod",
                ["component"] = "ingress",
                ["failure_class"] = "data_flow",
                ["tier"] = "1",
                ["runbook"] = "https://runbook.example/portal",
            },
        };
}
