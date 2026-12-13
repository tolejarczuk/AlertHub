using AlertHub.Core.Incidents;
using AlertHub.Core.Model;
using AlertHub.Tests.Support;

namespace AlertHub.Tests.Incidents;

[TestFixture]
public sealed class IncidentTests : TestFixtureBase
{
    [Test]
    public void OpeningAnIncidentRecordsTheFirstEvent()
    {
        var incident = OpenIncident();

        Assert.Multiple(() =>
        {
            Assert.That(incident.State, Is.EqualTo(IncidentState.Open));
            Assert.That(incident.OccurrenceCount, Is.EqualTo(1));
            Assert.That(incident.SourceEventIds, Has.Count.EqualTo(1));
            Assert.That(incident.Timeline, Has.Count.EqualTo(1));
            Assert.That(incident.PublicId, Is.EqualTo("AH-0"));
            Assert.That(incident.Owner, Is.EqualTo("t.olejarczuk"));
        });
    }

    [Test]
    public void RecordingAnOccurrenceIncrementsAndKeepsTheState()
    {
        var incident = OpenIncident();
        var secondEvent = TestData.CreateEvent();

        incident.RecordOccurrence(secondEvent, TestData.Now.AddMinutes(1));

        Assert.Multiple(() =>
        {
            Assert.That(incident.State, Is.EqualTo(IncidentState.Open));
            Assert.That(incident.OccurrenceCount, Is.EqualTo(2));
            Assert.That(incident.SourceEventIds, Has.Count.EqualTo(2));
            Assert.That(incident.LastSeen, Is.EqualTo(secondEvent.SourceTimestamp));
        });
    }

    [Test]
    public void NotifyingMovesOpenToNotified()
    {
        var incident = OpenIncident();

        incident.MarkNotified(TestData.Now.AddMinutes(1));

        Assert.Multiple(() =>
        {
            Assert.That(incident.State, Is.EqualTo(IncidentState.Notified));
            Assert.That(incident.NotifiedAt, Is.EqualTo(TestData.Now.AddMinutes(1)));
        });
    }

    [Test]
    public void AcknowledgingRecordsTheActorAndTime()
    {
        var incident = OpenIncident();
        incident.MarkNotified(TestData.Now.AddMinutes(1));

        incident.Acknowledge("alice", TestData.Now.AddMinutes(5), "looking");

        Assert.Multiple(() =>
        {
            Assert.That(incident.State, Is.EqualTo(IncidentState.Acknowledged));
            Assert.That(incident.AcknowledgedAt, Is.EqualTo(TestData.Now.AddMinutes(5)));
            Assert.That(incident.Timeline[^1].Actor, Is.EqualTo("alice"));
            Assert.That(incident.Timeline[^1].Action, Is.EqualTo("acknowledged"));
        });
    }

    [Test]
    public void ResolvingAndClosingFollowTheLifecycle()
    {
        var incident = OpenIncident();
        incident.MarkNotified(TestData.Now.AddMinutes(1));

        var resolved = incident.Resolve("alice", TestData.Now.AddMinutes(10), "fixed");
        incident.Close(TestData.Now.AddMinutes(30));

        Assert.Multiple(() =>
        {
            Assert.That(resolved, Is.True);
            Assert.That(incident.State, Is.EqualTo(IncidentState.Closed));
            Assert.That(incident.ResolvedAt, Is.EqualTo(TestData.Now.AddMinutes(10)));
            Assert.That(incident.ClosedAt, Is.EqualTo(TestData.Now.AddMinutes(30)));
        });
    }

    [Test]
    public void ClosingANonResolvedIncidentThrows()
    {
        var incident = OpenIncident();

        Assert.Throws<InvalidOperationException>(() => incident.Close(TestData.Now.AddMinutes(1)));
    }

    [Test]
    public void ReopeningAResolvedIncidentClearsTheResolution()
    {
        var incident = OpenIncident();
        incident.Resolve("alice", TestData.Now.AddMinutes(10), "fixed");

        incident.Reopen(TestData.Now.AddMinutes(20), "still failing");

        Assert.Multiple(() =>
        {
            Assert.That(incident.State, Is.EqualTo(IncidentState.Reopened));
            Assert.That(incident.ResolvedAt, Is.Null);
            Assert.That(incident.ClosedAt, Is.Null);
        });
    }

    [Test]
    public void EscalatingChangesThePriorityAndRecordsIt()
    {
        var incident = OpenIncident(Priority.P2);
        var decision = new PriorityDecision(Priority.P1, "R3", "threshold critical", "policy-2");

        var change = incident.ApplyPriority(decision, TestData.Now.AddMinutes(1));

        Assert.Multiple(() =>
        {
            Assert.That(change, Is.EqualTo(PriorityChange.Escalated));
            Assert.That(incident.Priority, Is.EqualTo(Priority.P1));
            Assert.That(incident.MatchedRule, Is.EqualTo("R3"));
            Assert.That(incident.Timeline[^1].Action, Is.EqualTo("priority_changed"));
        });
    }

    [Test]
    public void DeEscalatingChangesThePriorityWithoutEscalation()
    {
        var incident = OpenIncident(Priority.P1);
        var decision = new PriorityDecision(Priority.P2, "R4", "no longer critical", "policy-2");

        var change = incident.ApplyPriority(decision, TestData.Now.AddMinutes(1));

        Assert.Multiple(() =>
        {
            Assert.That(change, Is.EqualTo(PriorityChange.DeEscalated));
            Assert.That(incident.Priority, Is.EqualTo(Priority.P2));
        });
    }

    [Test]
    public void CanNotifyOnlyForP1AndP2InAnActiveState()
    {
        var p1 = OpenIncident(Priority.P1);
        var p4 = OpenIncident(Priority.P4);

        Assert.Multiple(() =>
        {
            Assert.That(p1.CanNotify(Priority.P1), Is.True);
            Assert.That(p4.CanNotify(Priority.P4), Is.False);
        });

        p1.Suppress(SuppressionReason.Maintenance, TestData.Now.AddMinutes(1), "window");
        Assert.That(p1.CanNotify(Priority.P1), Is.False);
    }

    [Test]
    public void SuppressedIncidentsCannotBeNotified()
    {
        var incident = OpenIncident(Priority.P1);
        incident.Suppress(SuppressionReason.Maintenance, TestData.Now.AddMinutes(1), "window");

        Assert.Multiple(() =>
        {
            Assert.That(incident.State, Is.EqualTo(IncidentState.Suppressed));
            Assert.Throws<InvalidOperationException>(() => incident.MarkNotified(TestData.Now.AddMinutes(2)));
        });
    }

    [Test]
    public void AnUnknownServiceGetsSafePlaceholders()
    {
        var incident = OpenIncident(knownService: false);

        Assert.Multiple(() =>
        {
            Assert.That(incident.Impact, Does.Contain("Unknown service"));
            Assert.That(incident.FirstAction, Does.Contain("catalogue"));
            Assert.That(incident.Owner, Is.EqualTo("unassigned"));
        });
    }

    private Incident OpenIncident(Priority priority = Priority.P1, bool knownService = true)
    {
        var sourceEvent = TestData.CreateEvent();
        var service = knownService ? Config.Services.Find("portal") : null;
        var decision = new PriorityDecision(priority, "R1", "test reason", Config.PolicyVersion);
        return Incident.Open(sourceEvent, "fingerprint", decision, service, TestData.Now);
    }
}
