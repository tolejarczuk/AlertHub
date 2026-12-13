using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AlertHub.Core.Configuration;
using AlertHub.Core.Model;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace AlertHub.Infrastructure.Configuration;

public static partial class YamlConfigurationLoader
{
    private static readonly IDeserializer Deserializer = new DeserializerBuilder()
        .WithNamingConvention(UnderscoredNamingConvention.Instance)
        .WithDuplicateKeyChecking()
        .Build();

    private static readonly HashSet<string> SupportedFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "tier",
        "env",
        "environment",
        "failure_class",
        "customer_impact",
        "data_loss_risk",
        "threshold_critical",
        "severity",
        "severity_raw",
    };

    private static readonly HashSet<string> SupportedProbeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "mqtt-flow",
        "log-canary",
        "backup-age",
        "mongo-replica",
    };

    [GeneratedRegex("^[a-z0-9][a-z0-9-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();

    public static LoadedConfiguration Load(string configPath)
    {
        if (string.IsNullOrWhiteSpace(configPath))
        {
            throw new ConfigurationException("AlertHub:ConfigPath is empty.");
        }

        var basePath = Path.GetFullPath(configPath);
        var servicesPath = Path.Combine(basePath, "services.yaml");
        var rulesPath = Path.Combine(basePath, "rules.yaml");
        var probesPath = Path.Combine(basePath, "probes.yaml");

        var servicesText = ReadRequired(servicesPath);
        var rulesText = ReadRequired(rulesPath);
        var probesText = ReadRequired(probesPath);

        var servicesFile = Deserialize<ServicesFile>(servicesText, servicesPath);
        var rulesFile = Deserialize<RulesFile>(rulesText, rulesPath);
        var probesFile = Deserialize<ProbesFile>(probesText, probesPath);

        var services = BuildServices(servicesFile, servicesPath, ShortHash(servicesText));
        var policyVersion = ShortHash(servicesText + "\n---\n" + rulesText);
        var rules = BuildRules(rulesFile, rulesPath, policyVersion);
        var probes = BuildProbes(probesFile, probesPath, services, ShortHash(probesText));

        return new LoadedConfiguration(services, rules, probes, policyVersion);
    }

    private static ServiceCatalogue BuildServices(ServicesFile file, string path, string version)
    {
        if (file.Version != 1)
        {
            throw new ConfigurationException($"{path}: unsupported version {file.Version}; expected 1.");
        }

        if (file.Services.Count == 0)
        {
            throw new ConfigurationException($"{path}: at least one service is required.");
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var service in file.Services)
        {
            var key = Require(service.Key, "key", path);
            if (!KeyPattern().IsMatch(key))
            {
                throw new ConfigurationException($"{path}: service key '{key}' must match {KeyPattern()}.");
            }

            if (!seen.Add(key))
            {
                throw new ConfigurationException($"{path}: duplicate service key '{key}'.");
            }

            service.Key = key;
            Require(service.DisplayName, $"{key}.display_name", path);
            Require(service.Owner, $"{key}.owner", path);
            Require(service.BackupOwner, $"{key}.backup_owner", path);
            Require(service.Impact, $"{key}.impact", path);
            Require(service.FirstAction, $"{key}.first_action", path);
            Require(service.RunbookUrl, $"{key}.runbook_url", path);
            ValidateUrl(service.RunbookUrl, $"{key}.runbook_url", path, required: true);
            ValidateUrl(service.DashboardUrl, $"{key}.dashboard_url", path, required: false);

            if (service.Tier is < 1 or > 3)
            {
                throw new ConfigurationException($"{path}: service '{key}' tier must be 1, 2 or 3.");
            }

            if (!AlertEnumText.TryParseEnvironment(service.Environment, out _))
            {
                throw new ConfigurationException(
                    $"{path}: service '{key}' has invalid environment '{service.Environment}'."
                );
            }

            if (
                service.Dependencies.Any(dependency =>
                    string.Equals(dependency, key, StringComparison.OrdinalIgnoreCase)
                )
            )
            {
                throw new ConfigurationException($"{path}: service '{key}' cannot depend on itself.");
            }
        }

        return new ServiceCatalogue(version, file.Services);
    }

    private static PriorityRuleSet BuildRules(RulesFile file, string path, string version)
    {
        if (file.Version != 1)
        {
            throw new ConfigurationException($"{path}: unsupported version {file.Version}; expected 1.");
        }

        if (file.DedupeWindowMinutes <= 0)
        {
            throw new ConfigurationException($"{path}: dedupe_window_minutes must be positive.");
        }

        if (file.CloseWindowHours <= 0)
        {
            throw new ConfigurationException($"{path}: close_window_hours must be positive.");
        }

        var officeHours = BuildOfficeHours(file.OfficeHours, path);

        if (file.Rules.Count == 0)
        {
            throw new ConfigurationException($"{path}: at least one priority rule is required.");
        }

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rules = new List<PriorityRule>();
        var defaultSeen = false;

        for (var index = 0; index < file.Rules.Count; index++)
        {
            var rule = file.Rules[index];
            var id = Require(rule.Id, "rules[].id", path);
            if (!ids.Add(id))
            {
                throw new ConfigurationException($"{path}: duplicate rule id '{id}'.");
            }

            if (!AlertEnumText.TryParsePriority(rule.Priority, out var priority))
            {
                throw new ConfigurationException($"{path}: rule '{id}' has invalid priority '{rule.Priority}'.");
            }

            var hasAll = rule.All is { Count: > 0 };
            var hasAny = rule.Any is { Count: > 0 };
            var groups = (hasAll ? 1 : 0) + (hasAny ? 1 : 0) + (rule.Default ? 1 : 0);
            if (groups != 1)
            {
                throw new ConfigurationException(
                    $"{path}: rule '{id}' must have exactly one of 'all', 'any' or 'default'."
                );
            }

            if (rule.Default)
            {
                if (defaultSeen)
                {
                    throw new ConfigurationException($"{path}: more than one default rule.");
                }

                if (index != file.Rules.Count - 1)
                {
                    throw new ConfigurationException($"{path}: the default rule must be last.");
                }

                defaultSeen = true;
            }

            var all = hasAll ? BuildConditions(rule.All!, id, path) : [];
            var any = hasAny ? BuildConditions(rule.Any!, id, path) : [];

            rules.Add(new PriorityRule(id, priority, all, any, rule.Default));
        }

        if (!defaultSeen)
        {
            throw new ConfigurationException($"{path}: a default rule is required.");
        }

        return new PriorityRuleSet(version, rules, file.DedupeWindowMinutes, file.CloseWindowHours, officeHours);
    }

    private static List<RuleCondition> BuildConditions(
        List<Dictionary<string, List<string>>> maps,
        string ruleId,
        string path
    )
    {
        var conditions = new List<RuleCondition>();

        foreach (var map in maps)
        {
            if (map.Count == 0)
            {
                throw new ConfigurationException($"{path}: rule '{ruleId}' has an empty condition.");
            }

            foreach (var (field, values) in map)
            {
                if (!SupportedFields.Contains(field))
                {
                    throw new ConfigurationException($"{path}: rule '{ruleId}' uses unsupported field '{field}'.");
                }

                if (values.Count == 0)
                {
                    throw new ConfigurationException($"{path}: rule '{ruleId}' condition '{field}' has no values.");
                }

                foreach (var value in values)
                {
                    ValidateConditionValue(field, value, ruleId, path);
                }

                conditions.Add(new RuleCondition(field, values));
            }
        }

        return conditions;
    }

    private static void ValidateConditionValue(string field, string value, string ruleId, string path)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ConfigurationException($"{path}: rule '{ruleId}' condition '{field}' has an empty value.");
        }

        switch (field.Trim().ToLowerInvariant())
        {
            case "tier":
                if (!int.TryParse(value, out var tier) || tier is < 1 or > 3)
                {
                    throw new ConfigurationException($"{path}: rule '{ruleId}' has invalid tier '{value}'.");
                }

                break;

            case "env":
            case "environment":
                if (!AlertEnumText.TryParseEnvironment(value, out _))
                {
                    throw new ConfigurationException($"{path}: rule '{ruleId}' has invalid environment '{value}'.");
                }

                break;

            case "failure_class":
                if (!AlertEnumText.TryParseFailureClass(value, out _))
                {
                    throw new ConfigurationException($"{path}: rule '{ruleId}' has invalid failure class '{value}'.");
                }

                break;

            case "customer_impact":
            case "data_loss_risk":
            case "threshold_critical":
                if (!bool.TryParse(value, out _))
                {
                    throw new ConfigurationException(
                        $"{path}: rule '{ruleId}' has invalid boolean '{value}' for '{field}'."
                    );
                }

                break;
        }
    }

    private static OfficeHours BuildOfficeHours(OfficeHoursFile file, string path)
    {
        var timezone = Require(file.Timezone, "office_hours.timezone", path);
        try
        {
            TimeZoneInfo.FindSystemTimeZoneById(timezone);
        }
        catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            throw new ConfigurationException($"{path}: unknown timezone '{timezone}'.", exception);
        }

        if (
            !TimeOnly.TryParseExact(
                file.Start,
                "HH:mm",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var start
            )
            || !TimeOnly.TryParseExact(
                file.End,
                "HH:mm",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var end
            )
        )
        {
            throw new ConfigurationException($"{path}: office_hours start/end must use HH:mm.");
        }

        if (start >= end)
        {
            throw new ConfigurationException($"{path}: office_hours start must be before end.");
        }

        var days = new HashSet<DayOfWeek>();
        foreach (var day in file.Days)
        {
            if (!Enum.TryParse<DayOfWeek>(day, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
            {
                throw new ConfigurationException($"{path}: invalid office_hours day '{day}'.");
            }

            days.Add(parsed);
        }

        if (days.Count == 0)
        {
            throw new ConfigurationException($"{path}: office_hours.days must not be empty.");
        }

        return new OfficeHours(timezone, start, end, days);
    }

    private static ProbeCatalogue BuildProbes(ProbesFile file, string path, ServiceCatalogue services, string version)
    {
        if (file.Version != 1)
        {
            throw new ConfigurationException($"{path}: unsupported version {file.Version}; expected 1.");
        }

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var probe in file.Probes)
        {
            var id = Require(probe.Id, "probes[].id", path);
            if (!KeyPattern().IsMatch(id))
            {
                throw new ConfigurationException($"{path}: probe id '{id}' is invalid.");
            }

            if (!ids.Add(id))
            {
                throw new ConfigurationException($"{path}: duplicate probe id '{id}'.");
            }

            probe.Id = id;
            if (!SupportedProbeTypes.Contains(probe.Type))
            {
                throw new ConfigurationException($"{path}: probe '{id}' has unsupported type '{probe.Type}'.");
            }

            Require(probe.DisplayName, $"{id}.display_name", path);

            if (!AlertEnumText.TryParseFailureClass(probe.FailureClass, out _))
            {
                throw new ConfigurationException(
                    $"{path}: probe '{id}' has invalid failure_class '{probe.FailureClass}'."
                );
            }

            if (services.Find(probe.Service) is null)
            {
                throw new ConfigurationException($"{path}: probe '{id}' references unknown service '{probe.Service}'.");
            }

            if (!AlertEnumText.TryParseEnvironment(probe.Environment, out _))
            {
                throw new ConfigurationException(
                    $"{path}: probe '{id}' has invalid environment '{probe.Environment}'."
                );
            }

            if (!DurationParser.TryParse(probe.Interval, out _))
            {
                throw new ConfigurationException(
                    $"{path}: probe '{id}' has invalid interval '{probe.Interval}'; use 30s, 5m or 1h."
                );
            }
        }

        return new ProbeCatalogue(version, file.Probes);
    }

    private static string ReadRequired(string path) =>
        File.Exists(path)
            ? File.ReadAllText(path)
            : throw new ConfigurationException($"Configuration file not found: {path}");

    private static T Deserialize<T>(string text, string path)
        where T : class
    {
        try
        {
            return Deserializer.Deserialize<T>(text) ?? throw new ConfigurationException($"{path}: the file is empty.");
        }
        catch (YamlException exception)
        {
            throw new ConfigurationException($"Invalid YAML in {path}: {exception.Message}", exception);
        }
    }

    private static string Require(string? value, string field, string path)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ConfigurationException($"Missing required field '{field}' in {path}.");
        }

        return value.Trim();
    }

    private static void ValidateUrl(string? value, string field, string path, bool required)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            if (required)
            {
                throw new ConfigurationException($"Missing required URL '{field}' in {path}.");
            }

            return;
        }

        if (
            !Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        )
        {
            throw new ConfigurationException($"Invalid URL '{field}' in {path}: '{value}'.");
        }
    }

    private static string ShortHash(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant()[..16];
}
