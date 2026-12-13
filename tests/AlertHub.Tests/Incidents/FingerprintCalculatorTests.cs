using AlertHub.Core.Incidents;
using AlertHub.Tests.Support;

namespace AlertHub.Tests.Incidents;

[TestFixture]
public sealed class FingerprintCalculatorTests
{
    [Test]
    public void SameIdentityProducesTheSameFingerprint()
    {
        var first = TestData.CreateEvent();
        var second = TestData.CreateEvent();

        Assert.That(FingerprintCalculator.Compute(first), Is.EqualTo(FingerprintCalculator.Compute(second)));
    }

    [Test]
    public void RecoveryUsesTheSameFingerprintAsTheProblem()
    {
        var problem = TestData.CreateEvent();
        var recovery = TestData.CreateEvent(recovery: true);

        Assert.That(FingerprintCalculator.Compute(recovery), Is.EqualTo(FingerprintCalculator.Compute(problem)));
    }

    [Test]
    public void TheHostIsPartOfTheIdentity()
    {
        var first = TestData.CreateEvent(host: "prod-ingress-01");
        var second = TestData.CreateEvent(host: "prod-ingress-02");

        Assert.That(FingerprintCalculator.Compute(first), Is.Not.EqualTo(FingerprintCalculator.Compute(second)));
    }

    [Test]
    public void AProbeFingerprintDoesNotDependOnTheService()
    {
        var first = TestData.CreateEvent(source: "probe", service: "portal", component: null, triggerKey: "probe-1");
        var second = TestData.CreateEvent(
            source: "probe",
            service: "log-pipeline",
            component: null,
            triggerKey: "probe-1"
        );

        Assert.That(FingerprintCalculator.Compute(first), Is.EqualTo(FingerprintCalculator.Compute(second)));
    }

    [Test]
    public void AProbeFingerprintDependsOnTheTarget()
    {
        var first = TestData.CreateEvent(source: "probe", host: "target-1", component: null);
        var second = TestData.CreateEvent(source: "probe", host: "target-2", component: null);

        Assert.That(FingerprintCalculator.Compute(first), Is.Not.EqualTo(FingerprintCalculator.Compute(second)));
    }
}
