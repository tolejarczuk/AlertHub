namespace AlertHub.Core.Model;

public sealed class ServiceDefinition
{
    public string Key { get; set; } = "";

    public string DisplayName { get; set; } = "";

    public int Tier { get; set; }

    public string Environment { get; set; } = "";

    public string Owner { get; set; } = "";

    public string BackupOwner { get; set; } = "";

    public string Impact { get; set; } = "";

    public string FirstAction { get; set; } = "";

    public string RunbookUrl { get; set; } = "";

    public string DashboardUrl { get; set; } = "";

    public List<string> Dependencies { get; set; } = [];

    public List<string> Tags { get; set; } = [];

    public bool CustomerImpact { get; set; }

    public bool DataLossRisk { get; set; }
}
