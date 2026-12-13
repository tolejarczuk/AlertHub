namespace AlertHub.Core.Model;

public sealed class ProbeDefinition
{
    public string Id { get; set; } = "";

    public string Type { get; set; } = "";

    public string DisplayName { get; set; } = "";

    public bool Enabled { get; set; }

    public string Service { get; set; } = "";

    public string? Component { get; set; }

    public string Environment { get; set; } = "";

    public string Interval { get; set; } = "60s";

    public string FailureClass { get; set; } = "";

    public Dictionary<string, string> Thresholds { get; set; } = [];

    public Dictionary<string, string> Settings { get; set; } = [];
}

public sealed class ProbeCatalogue
{
    private readonly Dictionary<string, ProbeDefinition> _probes;

    public ProbeCatalogue(string version, IEnumerable<ProbeDefinition> probes)
    {
        Version = version;
        _probes = probes.ToDictionary(probe => probe.Id, StringComparer.OrdinalIgnoreCase);
    }

    public string Version { get; }

    public IReadOnlyCollection<ProbeDefinition> Probes => _probes.Values;

    public ProbeDefinition? Find(string id) => _probes.GetValueOrDefault(id);
}
