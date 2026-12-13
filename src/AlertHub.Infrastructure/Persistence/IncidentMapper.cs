using System.Text.Json;
using AlertHub.Core.Incidents;
using AlertHub.Core.Model;
using AlertHub.Infrastructure.Persistence.Entities;
using AlertHub.Infrastructure.Serialization;

namespace AlertHub.Infrastructure.Persistence;

public static class IncidentMapper
{
    public static Incident ToDomain(IncidentEntity entity)
    {
        var incident = Incident.Restore();

        incident.Id = entity.Id;
        incident.Number = entity.Number;
        incident.Fingerprint = entity.Fingerprint;
        incident.ServiceKey = entity.ServiceKey;
        incident.ServiceDisplayName = entity.ServiceDisplayName;
        incident.Component = entity.Component;
        incident.Environment = ParseEnvironment(entity.Environment);
        incident.Priority = ParsePriority(entity.Priority);
        incident.PriorityReason = entity.PriorityReason;
        incident.MatchedRule = entity.MatchedRule;
        incident.State = ParseState(entity.State);
        incident.Title = entity.Title;
        incident.Impact = entity.Impact;
        incident.FirstAction = entity.FirstAction;
        incident.Owner = entity.Owner;
        incident.BackupOwner = entity.BackupOwner;
        incident.RunbookUrl = entity.RunbookUrl;
        incident.DashboardUrl = entity.DashboardUrl;
        incident.TriggerName = entity.TriggerName;
        incident.Host = entity.Host;
        incident.EvidenceSummary = entity.EvidenceSummary;
        incident.FirstSeen = entity.FirstSeen;
        incident.LastSeen = entity.LastSeen;
        incident.OpenedAt = entity.OpenedAt;
        incident.NotifiedAt = entity.NotifiedAt;
        incident.AcknowledgedAt = entity.AcknowledgedAt;
        incident.ResolvedAt = entity.ResolvedAt;
        incident.ClosedAt = entity.ClosedAt;
        incident.AssessedAt = entity.AssessedAt;
        incident.OccurrenceCount = entity.OccurrenceCount;
        incident.ParentIncidentId = entity.ParentIncidentId;
        incident.SuppressionReason = entity.SuppressionReason;
        incident.PolicyVersion = entity.PolicyVersion;

        incident.RestoreSourceEventIds(entity.SourceEventIds);
        incident.RestoreTimeline(
            JsonSerializer.Deserialize<List<IncidentTransition>>(entity.TimelineJson, AlertHubJson.Options) ?? []
        );

        return incident;
    }

    public static void Apply(Incident incident, IncidentEntity entity)
    {
        entity.Id = incident.Id;
        if (incident.Number != 0)
        {
            entity.Number = incident.Number;
        }

        entity.Fingerprint = incident.Fingerprint;
        entity.ServiceKey = incident.ServiceKey;
        entity.ServiceDisplayName = incident.ServiceDisplayName;
        entity.Component = incident.Component;
        entity.Environment = incident.Environment.ToWire();
        entity.Priority = incident.Priority.ToWire();
        entity.PriorityReason = incident.PriorityReason;
        entity.MatchedRule = incident.MatchedRule;
        entity.State = incident.State.ToWire();
        entity.Title = incident.Title;
        entity.Impact = incident.Impact;
        entity.FirstAction = incident.FirstAction;
        entity.Owner = incident.Owner;
        entity.BackupOwner = incident.BackupOwner;
        entity.RunbookUrl = incident.RunbookUrl;
        entity.DashboardUrl = incident.DashboardUrl;
        entity.TriggerName = incident.TriggerName;
        entity.Host = incident.Host;
        entity.EvidenceSummary = incident.EvidenceSummary;
        entity.FirstSeen = incident.FirstSeen;
        entity.LastSeen = incident.LastSeen;
        entity.OpenedAt = incident.OpenedAt;
        entity.NotifiedAt = incident.NotifiedAt;
        entity.AcknowledgedAt = incident.AcknowledgedAt;
        entity.ResolvedAt = incident.ResolvedAt;
        entity.ClosedAt = incident.ClosedAt;
        entity.AssessedAt = incident.AssessedAt;
        entity.OccurrenceCount = incident.OccurrenceCount;
        entity.ParentIncidentId = incident.ParentIncidentId;
        entity.SuppressionReason = incident.SuppressionReason;
        entity.PolicyVersion = incident.PolicyVersion;
        entity.SourceEventIds = incident.SourceEventIds.ToList();
        entity.TimelineJson = JsonSerializer.Serialize(incident.Timeline, AlertHubJson.Options);
    }

    private static Priority ParsePriority(string value) =>
        Enum.TryParse<Priority>(value, ignoreCase: true, out var priority)
            ? priority
            : throw new InvalidOperationException($"Unknown priority '{value}'.");

    private static IncidentState ParseState(string value) =>
        Enum.TryParse<IncidentState>(value, ignoreCase: true, out var state)
            ? state
            : throw new InvalidOperationException($"Unknown incident state '{value}'.");

    private static AlertEnvironment ParseEnvironment(string value) =>
        AlertEnumText.TryParseEnvironment(value, out var environment)
            ? environment
            : throw new InvalidOperationException($"Unknown environment '{value}'.");
}
