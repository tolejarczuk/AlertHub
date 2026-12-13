using AlertHub.Core.Model;

namespace AlertHub.Infrastructure.Configuration;

internal sealed class ServicesFile
{
    public int Version { get; set; }

    public List<ServiceDefinition> Services { get; set; } = [];
}

internal sealed class RulesFile
{
    public int Version { get; set; }

    public int DedupeWindowMinutes { get; set; }

    public int CloseWindowHours { get; set; }

    public OfficeHoursFile OfficeHours { get; set; } = new();

    public List<RuleFile> Rules { get; set; } = [];
}

internal sealed class OfficeHoursFile
{
    public string Timezone { get; set; } = "Europe/Amsterdam";

    public string Start { get; set; } = "08:00";

    public string End { get; set; } = "18:00";

    public List<string> Days { get; set; } = [];
}

internal sealed class RuleFile
{
    public string Id { get; set; } = "";

    public string Priority { get; set; } = "";

    public List<Dictionary<string, List<string>>>? All { get; set; }

    public List<Dictionary<string, List<string>>>? Any { get; set; }

    public bool Default { get; set; }
}

internal sealed class ProbesFile
{
    public int Version { get; set; }

    public List<ProbeDefinition> Probes { get; set; } = [];
}
