using AlertHub.Core.Model;
using AlertHub.Core.Probes;

namespace AlertHub.Probes;

internal static class ProbeResultFactory
{
    public static ProbeResult Ok(
        ProbeDefinition definition,
        string target,
        DateTimeOffset now,
        string summary,
        IReadOnlyDictionary<string, string>? metrics = null,
        IReadOnlyDictionary<string, string>? details = null
    ) => Create(definition, target, now, ProbeStatus.Ok, summary, metrics, details);

    public static ProbeResult Fail(
        ProbeDefinition definition,
        string target,
        DateTimeOffset now,
        string summary,
        IReadOnlyDictionary<string, string>? metrics = null,
        IReadOnlyDictionary<string, string>? details = null
    ) => Create(definition, target, now, ProbeStatus.Fail, summary, metrics, details);

    public static ProbeResult Error(
        ProbeDefinition definition,
        string target,
        DateTimeOffset now,
        string summary,
        IReadOnlyDictionary<string, string>? metrics = null,
        IReadOnlyDictionary<string, string>? details = null
    ) => Create(definition, target, now, ProbeStatus.Error, summary, metrics, details);

    private static ProbeResult Create(
        ProbeDefinition definition,
        string target,
        DateTimeOffset now,
        ProbeStatus status,
        string summary,
        IReadOnlyDictionary<string, string>? metrics,
        IReadOnlyDictionary<string, string>? details
    )
    {
        var environment = AlertEnumText.TryParseEnvironment(definition.Environment, out var parsedEnvironment)
            ? parsedEnvironment
            : AlertEnvironment.Prod;
        var failureClass = AlertEnumText.TryParseFailureClass(definition.FailureClass, out var parsedFailureClass)
            ? parsedFailureClass
            : FailureClass.DataFlow;

        return new ProbeResult(
            definition.Id,
            definition.DisplayName,
            definition.Service,
            definition.Component,
            target,
            environment,
            failureClass,
            status,
            now,
            null,
            metrics ?? new Dictionary<string, string>(),
            new Evidence(summary, details)
        );
    }
}
