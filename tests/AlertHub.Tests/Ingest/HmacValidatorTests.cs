using AlertHub.Core.Configuration;
using AlertHub.Infrastructure.Ingest;
using AlertHub.Tests.Support;
using Microsoft.Extensions.Options;

namespace AlertHub.Tests.Ingest;

[TestFixture]
public sealed class HmacValidatorTests
{
    private const string Secret = "test-secret";

    private static HmacValidator CreateValidator(FakeClock clock) =>
        new(Options.Create(new AlertHubOptions { Hmac = new HmacOptions { ToleranceSeconds = 300 } }), clock);

    [Test]
    public void AcceptsAValidSignature()
    {
        var clock = new FakeClock();
        var timestamp = clock.UtcNow.ToString("O");
        const string body = "{\"event_id\":\"1\"}";
        var signature = HmacValidator.Compute(Secret, timestamp, body);

        var valid = CreateValidator(clock).TryValidate(body, $"sha256={signature}", timestamp, Secret, out var error);

        Assert.Multiple(() =>
        {
            Assert.That(valid, Is.True);
            Assert.That(error, Is.Null);
        });
    }

    [Test]
    public void RejectsAWrongSignature()
    {
        var clock = new FakeClock();
        var timestamp = clock.UtcNow.ToString("O");

        var valid = CreateValidator(clock).TryValidate("{}", "sha256=deadbeef", timestamp, Secret, out var error);

        Assert.Multiple(() =>
        {
            Assert.That(valid, Is.False);
            Assert.That(error, Does.Contain("Invalid signature"));
        });
    }

    [Test]
    public void RejectsAnExpiredTimestamp()
    {
        var clock = new FakeClock();
        var timestamp = clock.UtcNow.AddMinutes(-10).ToString("O");
        var signature = HmacValidator.Compute(Secret, timestamp, "{}");

        var valid = CreateValidator(clock).TryValidate("{}", $"sha256={signature}", timestamp, Secret, out var error);

        Assert.Multiple(() =>
        {
            Assert.That(valid, Is.False);
            Assert.That(error, Does.Contain("outside the allowed window"));
        });
    }

    [Test]
    public void RejectsAMissingTimestamp()
    {
        var clock = new FakeClock();

        var valid = CreateValidator(clock).TryValidate("{}", "sha256=abc", null, Secret, out var error);

        Assert.Multiple(() =>
        {
            Assert.That(valid, Is.False);
            Assert.That(error, Does.Contain("X-AlertHub-Timestamp"));
        });
    }

    [Test]
    public void ComputeIsDeterministic()
    {
        var first = HmacValidator.Compute(Secret, "2026-12-01T12:00:00Z", "{}");
        var second = HmacValidator.Compute(Secret, "2026-12-01T12:00:00Z", "{}");

        Assert.That(first, Is.EqualTo(second));
    }
}
