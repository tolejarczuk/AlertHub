namespace AlertHub.Core.Model;

public sealed record RuleCondition(string Field, IReadOnlyList<string> Values);

public sealed record PriorityRule(
    string Id,
    Priority Priority,
    IReadOnlyList<RuleCondition> All,
    IReadOnlyList<RuleCondition> Any,
    bool IsDefault
);

public sealed class PriorityRuleSet
{
    public PriorityRuleSet(
        string version,
        IReadOnlyList<PriorityRule> rules,
        int dedupeWindowMinutes,
        int closeWindowHours,
        OfficeHours officeHours
    )
    {
        Version = version;
        Rules = rules;
        DedupeWindowMinutes = dedupeWindowMinutes;
        CloseWindowHours = closeWindowHours;
        OfficeHours = officeHours;
    }

    public string Version { get; }

    public IReadOnlyList<PriorityRule> Rules { get; }

    public int DedupeWindowMinutes { get; }

    public int CloseWindowHours { get; }

    public OfficeHours OfficeHours { get; }
}

public sealed class ServiceCatalogue
{
    private readonly Dictionary<string, ServiceDefinition> _services;

    public ServiceCatalogue(string version, IEnumerable<ServiceDefinition> services)
    {
        Version = version;
        _services = services.ToDictionary(service => service.Key, StringComparer.OrdinalIgnoreCase);
    }

    public string Version { get; }

    public IReadOnlyCollection<ServiceDefinition> Services => _services.Values;

    public ServiceDefinition? Find(string key) => _services.GetValueOrDefault(key);
}
