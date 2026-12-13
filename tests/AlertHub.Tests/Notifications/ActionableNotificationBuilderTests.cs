using AlertHub.Core.Incidents;
using AlertHub.Core.Model;
using AlertHub.Core.Notifications;
using AlertHub.Tests.Support;

namespace AlertHub.Tests.Notifications;

[TestFixture]
public sealed class ActionableNotificationBuilderTests : TestFixtureBase
{
    [Test]
    public void ABuildsTheServiceIncidentUrlAndAge()
    {
        var incident = OpenIncident();
        var notification = ActionableNotificationBuilder.Build(
            incident,
            NotificationKind.Problem,
            TestData.Now.AddMinutes(12),
            "http://localhost:4200/"
        );

        Assert.Multiple(() =>
        {
            Assert.That(notification.Service, Is.EqualTo("Portal / ingress (prod)"));
            Assert.That(notification.IncidentUrl, Is.EqualTo("http://localhost:4200/incidents/AH-0"));
            Assert.That(notification.Age, Is.EqualTo(TimeSpan.FromMinutes(12)));
            Assert.That(notification.Title, Does.StartWith("P1 - "));
            Assert.That(notification.Note, Does.Contain("no on-call rota"));
        });
    }

    [Test]
    public void ARecoveryNotificationCarriesTheDuration()
    {
        var incident = OpenIncident();
        incident.Resolve("alice", TestData.Now.AddMinutes(42), "recovered");

        var notification = ActionableNotificationBuilder.Build(
            incident,
            NotificationKind.Recovery,
            TestData.Now.AddMinutes(42),
            "http://localhost:4200"
        );

        Assert.Multiple(() =>
        {
            Assert.That(notification.Title, Does.StartWith("RESOLVED - "));
            Assert.That(notification.Duration, Is.EqualTo(TimeSpan.FromMinutes(42)));
            Assert.That(notification.Note, Does.Contain("Resolved after 42 min"));
        });
    }

    private Incident OpenIncident()
    {
        var sourceEvent = TestData.CreateEvent();
        var service = Config.Services.Find("portal");
        var decision = new PriorityDecision(Priority.P1, "R1", "customer impact", Config.PolicyVersion);
        return Incident.Open(sourceEvent, "fingerprint", decision, service, TestData.Now);
    }
}
