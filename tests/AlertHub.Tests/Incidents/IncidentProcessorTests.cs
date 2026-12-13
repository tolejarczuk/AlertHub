using AlertHub.Core.Incidents;
using AlertHub.Core.Model;
using AlertHub.Tests.Support;

namespace AlertHub.Tests.Incidents;

[TestFixture]
public sealed class IncidentProcessorTests : TestFixtureBase
{
    private FakeClock _clock = null!;
    private IncidentProcessor _processor = null!;

    [SetUp]
    public void SetUp()
    {
        _clock = new FakeClock();
        _processor = new IncidentProcessor(new PriorityEngine(Config.Rules), Config.Services, _clock);
    }

    [Test]
    public void ANewP1EventNotifies()
    {
        var outcome = _processor.Process(TestData.CreateEvent(), activeIncident: null, resolvedWithinCloseWindow: null);

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Incident, Is.Not.Null);
            Assert.That(outcome.Incident!.Priority, Is.EqualTo(Priority.P1));
            Assert.That(outcome.Incident.State, Is.EqualTo(IncidentState.Open));
            Assert.That(outcome.ShouldNotify, Is.True);
            Assert.That(outcome.Kind, Is.EqualTo(NotificationKind.Problem));
            Assert.That(outcome.Incident.PolicyVersion, Is.EqualTo(Config.PolicyVersion));
        });
    }

    [Test]
    public void ANewP4EventDoesNotNotify()
    {
        var outcome = _processor.Process(
            TestData.CreateEvent(service: "log-pipeline", failureClass: FailureClass.Info),
            activeIncident: null,
            resolvedWithinCloseWindow: null
        );

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Incident!.Priority, Is.EqualTo(Priority.P4));
            Assert.That(outcome.ShouldNotify, Is.False);
            Assert.That(outcome.Kind, Is.Null);
        });
    }

    [Test]
    public void ADuplicateEventDoesNotNotify()
    {
        var first = _processor.Process(TestData.CreateEvent(), null, null);

        var second = _processor.Process(TestData.CreateEvent(), first.Incident, null);

        Assert.Multiple(() =>
        {
            Assert.That(second.Incident, Is.SameAs(first.Incident));
            Assert.That(second.Incident!.OccurrenceCount, Is.EqualTo(2));
            Assert.That(second.ShouldNotify, Is.False);
            Assert.That(second.Kind, Is.Null);
        });
    }

    [Test]
    public void AnEscalationNotifies()
    {
        var service = new ServiceDefinition
        {
            Key = "svc",
            DisplayName = "Svc",
            Tier = 1,
            Environment = "prod",
            Owner = "owner",
            BackupOwner = "backup",
            Impact = "impact",
            FirstAction = "action",
            RunbookUrl = "https://runbook.example",
        };
        var catalogue = new ServiceCatalogue("test", [service]);
        var processor = new IncidentProcessor(new PriorityEngine(Config.Rules), catalogue, _clock);

        var first = processor.Process(
            TestData.CreateEvent(service: "svc", failureClass: FailureClass.Capacity),
            null,
            null
        );

        var firstPriority = first.Incident!.Priority;

        var second = processor.Process(
            TestData.CreateEvent(
                service: "svc",
                failureClass: FailureClass.Capacity,
                tags: new Dictionary<string, string> { ["threshold"] = "critical" }
            ),
            first.Incident,
            null
        );

        Assert.Multiple(() =>
        {
            Assert.That(firstPriority, Is.EqualTo(Priority.P2));
            Assert.That(second.Incident!.Priority, Is.EqualTo(Priority.P1));
            Assert.That(second.ShouldNotify, Is.True);
            Assert.That(second.Kind, Is.EqualTo(NotificationKind.Escalation));
        });
    }

    [Test]
    public void RecoveryOfANotifiedIncidentResolvesAndNotifies()
    {
        var first = _processor.Process(TestData.CreateEvent(), null, null);
        first.Incident!.MarkNotified(_clock.UtcNow);

        var recovery = _processor.Process(TestData.CreateEvent(recovery: true), first.Incident, null);

        Assert.Multiple(() =>
        {
            Assert.That(recovery.Incident!.State, Is.EqualTo(IncidentState.Resolved));
            Assert.That(recovery.ShouldNotify, Is.True);
            Assert.That(recovery.Kind, Is.EqualTo(NotificationKind.Recovery));
        });
    }

    [Test]
    public void RecoveryOfANeverNotifiedIncidentIsSilent()
    {
        var first = _processor.Process(
            TestData.CreateEvent(service: "log-pipeline", failureClass: FailureClass.Info),
            null,
            null
        );

        var recovery = _processor.Process(
            TestData.CreateEvent(service: "log-pipeline", failureClass: FailureClass.Info, recovery: true),
            first.Incident,
            null
        );

        Assert.Multiple(() =>
        {
            Assert.That(recovery.Incident!.State, Is.EqualTo(IncidentState.Resolved));
            Assert.That(recovery.ShouldNotify, Is.False);
            Assert.That(recovery.Kind, Is.Null);
        });
    }

    [Test]
    public void RecoveryForAnUnknownIncidentReturnsNull()
    {
        var recovery = _processor.Process(TestData.CreateEvent(recovery: true), null, null);

        Assert.Multiple(() =>
        {
            Assert.That(recovery.Incident, Is.Null);
            Assert.That(recovery.ShouldNotify, Is.False);
            Assert.That(recovery.Reason, Does.Contain("unknown"));
        });
    }

    [Test]
    public void ReopeningWithinTheCloseWindowNotifies()
    {
        var first = _processor.Process(TestData.CreateEvent(), null, null);
        first.Incident!.MarkNotified(_clock.UtcNow);
        first.Incident.Resolve("alice", _clock.UtcNow, "fixed");

        var reopened = _processor.Process(TestData.CreateEvent(), null, first.Incident);

        Assert.Multiple(() =>
        {
            Assert.That(reopened.Incident!.State, Is.EqualTo(IncidentState.Reopened));
            Assert.That(reopened.ShouldNotify, Is.True);
            Assert.That(reopened.Kind, Is.EqualTo(NotificationKind.Reopened));
        });
    }

    [Test]
    public void AnUnknownServiceIsCappedAndDoesNotNotify()
    {
        var outcome = _processor.Process(
            TestData.CreateEvent(service: "unknown", failureClass: FailureClass.Security),
            null,
            null
        );

        Assert.Multiple(() =>
        {
            Assert.That(outcome.Incident!.Priority, Is.EqualTo(Priority.P3));
            Assert.That(outcome.Incident.PriorityReason, Does.Contain("capped at P3"));
            Assert.That(outcome.ShouldNotify, Is.False);
        });
    }
}
