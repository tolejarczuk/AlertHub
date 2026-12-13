using AlertHub.Core.Model;
using AlertHub.Core.Probes;

namespace AlertHub.Tests.Probes;

[TestFixture]
public sealed class ProbeResultPayloadTests
{
    private static readonly DateTimeOffset ObservedAt = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void RoundTripsAValidPayload()
    {
        var payload = ValidPayload();

        var domain = payload.ToDomain();
        var roundTrip = ProbeResultPayload.From(domain);

        Assert.Multiple(() =>
        {
            Assert.That(domain.ProbeId, Is.EqualTo("local-mqtt-flow"));
            Assert.That(domain.DisplayName, Is.EqualTo("Local MQTT flow"));
            Assert.That(domain.Service, Is.EqualTo("portal"));
            Assert.That(domain.Status, Is.EqualTo(ProbeStatus.Fail));
            Assert.That(domain.FailureClass, Is.EqualTo(FailureClass.DataFlow));
            Assert.That(domain.Environment, Is.EqualTo(AlertEnvironment.Prod));
            Assert.That(domain.Evidence.Summary, Is.EqualTo("No MQTT messages"));
            Assert.That(roundTrip.Status, Is.EqualTo("fail"));
            Assert.That(roundTrip.ProbeId, Is.EqualTo("local-mqtt-flow"));
            Assert.That(roundTrip.Metrics, Contains.Key("messages_per_minute"));
        });
    }

    [Test]
    public void RejectsAnUnknownStatus()
    {
        var payload = ValidPayload() with { Status = "exploded" };

        Assert.Throws<ArgumentException>(() => payload.ToDomain());
    }

    [Test]
    public void RejectsAnUnknownFailureClass()
    {
        var payload = ValidPayload() with { FailureClass = "explosion" };

        Assert.Throws<ArgumentException>(() => payload.ToDomain());
    }

    [Test]
    public void RejectsAMissingProbeId()
    {
        var payload = ValidPayload() with { ProbeId = "" };

        Assert.Throws<ArgumentException>(() => payload.ToDomain());
    }

    [Test]
    public void DefaultsTheDisplayNameToTheProbeId()
    {
        var payload = ValidPayload() with { DisplayName = "" };

        Assert.That(payload.ToDomain().DisplayName, Is.EqualTo("local-mqtt-flow"));
    }

    private static ProbeResultPayload ValidPayload() =>
        new()
        {
            ProbeId = "local-mqtt-flow",
            DisplayName = "Local MQTT flow",
            Service = "portal",
            Component = "ingress",
            Target = "local-mosquitto",
            Environment = "prod",
            FailureClass = "data_flow",
            Status = "fail",
            ObservedAt = ObservedAt,
            LatencyMs = 12,
            Metrics = new Dictionary<string, string>
            {
                ["messages_per_minute"] = "0",
                ["last_message_age_seconds"] = "31",
            },
            Evidence = new ProbeEvidencePayload
            {
                Summary = "No MQTT messages",
                Details = new Dictionary<string, string> { ["topic"] = "robots/+/status" },
            },
        };
}
