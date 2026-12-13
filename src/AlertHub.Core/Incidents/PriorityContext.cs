using AlertHub.Core.Model;

namespace AlertHub.Core.Incidents;

public sealed record PriorityContext(
    int Tier,
    AlertEnvironment Environment,
    FailureClass FailureClass,
    bool CustomerImpact,
    bool DataLossRisk,
    string? SeverityRaw,
    bool ThresholdCritical,
    bool UnknownService
)
{
    public static PriorityContext From(SourceEvent sourceEvent, ServiceDefinition? service) =>
        new(
            Tier: service?.Tier ?? 3,
            Environment: sourceEvent.Environment,
            FailureClass: sourceEvent.FailureClass,
            CustomerImpact: service?.CustomerImpact ?? false,
            DataLossRisk: service?.DataLossRisk ?? false,
            SeverityRaw: sourceEvent.SeverityRaw,
            ThresholdCritical: IsCriticalThreshold(sourceEvent),
            UnknownService: service is null
        );

    private static bool IsCriticalThreshold(SourceEvent sourceEvent) =>
        string.Equals(sourceEvent.Tag("threshold"), "critical", StringComparison.OrdinalIgnoreCase)
        || string.Equals(sourceEvent.Tag("threshold_critical"), "true", StringComparison.OrdinalIgnoreCase);
}
