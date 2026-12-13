using AlertHub.Core.Incidents;
using AlertHub.Core.Model;
using AlertHub.Tests.Support;

namespace AlertHub.Tests.Incidents;

[TestFixture]
public sealed class PriorityEngineTests : TestFixtureBase
{
    private PriorityEngine Engine => new(Config.Rules);

    [Test]
    public void CustomerImpactIsAlwaysP1()
    {
        var decision = Evaluate(AlertEnvironment.Prod, FailureClass.DataFlow, tier: 1, customerImpact: true);

        Assert.Multiple(() =>
        {
            Assert.That(decision.Priority, Is.EqualTo(Priority.P1));
            Assert.That(decision.MatchedRule, Is.EqualTo("R1"));
        });
    }

    [Test]
    public void TierOneProductionDataFlowWithoutCustomerImpactIsStillP1()
    {
        var decision = Evaluate(AlertEnvironment.Prod, FailureClass.DataFlow, tier: 1);

        Assert.Multiple(() =>
        {
            Assert.That(decision.Priority, Is.EqualTo(Priority.P1));
            Assert.That(decision.MatchedRule, Is.EqualTo("R2"));
        });
    }

    [Test]
    public void TierOneProductionCapacityWithCriticalThresholdIsP1()
    {
        var decision = Evaluate(AlertEnvironment.Prod, FailureClass.Capacity, tier: 1, thresholdCritical: true);

        Assert.Multiple(() =>
        {
            Assert.That(decision.Priority, Is.EqualTo(Priority.P1));
            Assert.That(decision.MatchedRule, Is.EqualTo("R3"));
        });
    }

    [Test]
    public void TierOneProductionCapacityWithoutCriticalThresholdIsP2()
    {
        var decision = Evaluate(AlertEnvironment.Prod, FailureClass.Capacity, tier: 1);

        Assert.Multiple(() =>
        {
            Assert.That(decision.Priority, Is.EqualTo(Priority.P2));
            Assert.That(decision.MatchedRule, Is.EqualTo("R4"));
        });
    }

    [Test]
    public void TierTwoProductionDataFlowIsP2()
    {
        var decision = Evaluate(AlertEnvironment.Prod, FailureClass.DataFlow, tier: 2);

        Assert.Multiple(() =>
        {
            Assert.That(decision.Priority, Is.EqualTo(Priority.P2));
            Assert.That(decision.MatchedRule, Is.EqualTo("R5"));
        });
    }

    [Test]
    public void TierTwoProductionDeliveryIsP3()
    {
        var decision = Evaluate(AlertEnvironment.Prod, FailureClass.Delivery, tier: 2);

        Assert.Multiple(() =>
        {
            Assert.That(decision.Priority, Is.EqualTo(Priority.P3));
            Assert.That(decision.MatchedRule, Is.EqualTo("R6"));
        });
    }

    [Test]
    public void ADevDiskAlertIsP4()
    {
        var decision = Evaluate(AlertEnvironment.Dev, FailureClass.Capacity, tier: 3);

        Assert.Multiple(() =>
        {
            Assert.That(decision.Priority, Is.EqualTo(Priority.P4));
            Assert.That(decision.MatchedRule, Is.EqualTo("R7"));
        });
    }

    [Test]
    public void AnInformationalRecompileWarningIsP4EvenWhenItLooksCritical()
    {
        var decision = Evaluate(AlertEnvironment.Prod, FailureClass.Info, tier: 1, severity: "High");

        Assert.Multiple(() =>
        {
            Assert.That(decision.Priority, Is.EqualTo(Priority.P4));
            Assert.That(decision.MatchedRule, Is.EqualTo("R8"));
        });
    }

    [Test]
    public void NoMatchFallsBackToP3AndIsFlagged()
    {
        var decision = Evaluate(
            AlertEnvironment.Prod,
            FailureClass.DataFlow,
            tier: 3,
            customerImpact: false,
            dataLossRisk: false
        );

        Assert.Multiple(() =>
        {
            Assert.That(decision.Priority, Is.EqualTo(Priority.P3));
            Assert.That(decision.MatchedRule, Is.EqualTo("R9"));
            Assert.That(decision.Unmatched, Is.True);
        });
    }

    [Test]
    public void AnUnknownServiceIsCappedAtP3()
    {
        var sourceEvent = TestData.CreateEvent(service: "unknown", failureClass: FailureClass.Security);
        var decision = Engine.Evaluate(PriorityContext.From(sourceEvent, service: null));

        Assert.Multiple(() =>
        {
            Assert.That(decision.Priority, Is.EqualTo(Priority.P3));
            Assert.That(decision.Reason, Does.Contain("capped at P3"));
        });
    }

    [Test]
    public void ZabbixSeverityNeverOverridesTheRule()
    {
        var low = Evaluate(AlertEnvironment.Prod, FailureClass.Info, tier: 1, severity: "Warning");
        var high = Evaluate(AlertEnvironment.Prod, FailureClass.Info, tier: 1, severity: "Disaster");

        Assert.That(low.Priority, Is.EqualTo(high.Priority));
    }

    private PriorityDecision Evaluate(
        AlertEnvironment environment,
        FailureClass failureClass,
        int tier,
        bool customerImpact = false,
        bool dataLossRisk = false,
        bool thresholdCritical = false,
        string? severity = "High"
    ) =>
        Engine.Evaluate(
            new PriorityContext(
                tier,
                environment,
                failureClass,
                customerImpact,
                dataLossRisk,
                severity,
                thresholdCritical,
                UnknownService: false
            )
        );
}
