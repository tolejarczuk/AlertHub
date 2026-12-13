using AlertHub.Core.Model;

namespace AlertHub.Tests.Support;

public static class TestData
{
    public static readonly DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    public static SourceEvent CreateEvent(
        string service = "portal",
        FailureClass failureClass = FailureClass.DataFlow,
        AlertEnvironment environment = AlertEnvironment.Prod,
        string host = "prod-ingress-01",
        bool recovery = false,
        string? severity = "High",
        string source = "zabbix",
        string? component = "ingress",
        Dictionary<string, string>? tags = null,
        string? triggerKey = null
    ) =>
        new()
        {
            SchemaVersion = "1.0",
            Source = source,
            SourceEventId = Guid.NewGuid().ToString("N"),
            EventType = recovery ? SourceEventType.Recovery : SourceEventType.Problem,
            SourceTimestamp = Now,
            ReceivedAt = Now,
            Service = service,
            Component = component,
            Environment = environment,
            Host = host,
            TriggerKey = triggerKey ?? $"{service}.trigger.{failureClass.ToWire()}",
            TriggerName = "Test trigger",
            FailureClass = failureClass,
            SeverityRaw = severity,
            Tags = tags ?? new Dictionary<string, string>(),
            Evidence = new Evidence("Test evidence"),
        };
}
