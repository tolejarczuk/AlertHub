using AlertHub.Core.Model;

namespace AlertHub.Infrastructure.Configuration;

public sealed record LoadedConfiguration(
    ServiceCatalogue Services,
    PriorityRuleSet Rules,
    ProbeCatalogue Probes,
    string PolicyVersion
);
