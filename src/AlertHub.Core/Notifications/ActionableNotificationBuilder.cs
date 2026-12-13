using AlertHub.Core.Incidents;
using AlertHub.Core.Model;

namespace AlertHub.Core.Notifications;

public static class ActionableNotificationBuilder
{
    public static ActionableNotification Build(
        Incident incident,
        NotificationKind kind,
        DateTimeOffset now,
        string incidentBaseUrl
    )
    {
        var age = now - incident.FirstSeen;
        if (age < TimeSpan.Zero)
        {
            age = TimeSpan.Zero;
        }

        TimeSpan? duration = incident.ResolvedAt is null ? null : incident.ResolvedAt.Value - incident.FirstSeen;
        if (duration < TimeSpan.Zero)
        {
            duration = TimeSpan.Zero;
        }

        var service = string.IsNullOrWhiteSpace(incident.Component)
            ? $"{incident.ServiceDisplayName} ({incident.Environment.ToWire()})"
            : $"{incident.ServiceDisplayName} / {incident.Component} ({incident.Environment.ToWire()})";

        var prefix = kind switch
        {
            NotificationKind.Recovery => "RESOLVED",
            NotificationKind.Escalation => $"ESCALATED to {incident.Priority.ToWire()}",
            NotificationKind.Reopened => "REOPENED",
            _ => incident.Priority.ToWire(),
        };

        return new ActionableNotification
        {
            IncidentId = incident.PublicId,
            Priority = incident.Priority,
            Title = $"{prefix} - {incident.Title}",
            Service = service,
            Impact = incident.Impact,
            Since = incident.FirstSeen,
            Age = age,
            Evidence = incident.EvidenceSummary,
            FirstAction = incident.FirstAction,
            Owner = incident.Owner,
            BackupOwner = incident.BackupOwner,
            RunbookUrl = incident.RunbookUrl,
            IncidentUrl = $"{incidentBaseUrl.TrimEnd('/')}/incidents/{incident.PublicId}",
            Kind = kind,
            Note =
                kind == NotificationKind.Recovery
                    ? $"Resolved after {FormatDuration(duration ?? age)}. Best effort outside office hours (no on-call rota)."
                    : "Best effort outside office hours (no on-call rota).",
            Duration = duration,
            OccurrenceCount = incident.OccurrenceCount,
            PolicyVersion = incident.PolicyVersion,
        };
    }

    public static string FormatDuration(TimeSpan duration)
    {
        if (duration < TimeSpan.FromMinutes(1))
        {
            return "less than a minute";
        }

        if (duration < TimeSpan.FromHours(1))
        {
            return $"{(int)duration.TotalMinutes} min";
        }

        if (duration < TimeSpan.FromDays(1))
        {
            return $"{(int)duration.TotalHours} h {duration.Minutes} min";
        }

        return $"{(int)duration.TotalDays} d {duration.Hours} h";
    }
}
