using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using AlertHub.Core.Model;
using AlertHub.Core.Notifications;

namespace AlertHub.Infrastructure.Notifications;

public static class AdaptiveCardBuilder
{
    public static string Build(ActionableNotification notification)
    {
        var facts = new JsonArray();

        AddFact(facts, "Service", notification.Service);
        AddFact(facts, "Impact", notification.Impact);
        AddFact(facts, "Since", FormatSince(notification));
        AddFact(facts, "Evidence", notification.Evidence);
        AddFact(facts, "First action", notification.FirstAction);
        AddFact(
            facts,
            "Owner",
            string.IsNullOrWhiteSpace(notification.BackupOwner)
                ? notification.Owner
                : $"{notification.Owner} / backup {notification.BackupOwner}"
        );
        AddFact(facts, "Runbook", notification.RunbookUrl ?? "not configured");

        var footer = $"Incident {notification.IncidentId} - {notification.Note}";
        if (notification.OccurrenceCount > 1)
        {
            footer += $" Occurrences: {notification.OccurrenceCount}.";
        }

        var body = new JsonArray
        {
            new JsonObject
            {
                ["type"] = "TextBlock",
                ["text"] = notification.Title,
                ["weight"] = "Bolder",
                ["size"] = "Medium",
                ["color"] = Color(notification),
                ["wrap"] = true,
            },
            new JsonObject { ["type"] = "FactSet", ["facts"] = facts },
            new JsonObject
            {
                ["type"] = "TextBlock",
                ["text"] = footer,
                ["isSubtle"] = true,
                ["wrap"] = true,
            },
        };

        var actions = new JsonArray
        {
            new JsonObject
            {
                ["type"] = "Action.OpenUrl",
                ["title"] = "Open incident",
                ["url"] = notification.IncidentUrl,
            },
        };

        if (!string.IsNullOrWhiteSpace(notification.RunbookUrl))
        {
            actions.Add(
                new JsonObject
                {
                    ["type"] = "Action.OpenUrl",
                    ["title"] = "Open runbook",
                    ["url"] = notification.RunbookUrl,
                }
            );
        }

        var card = new JsonObject
        {
            ["type"] = "AdaptiveCard",
            ["$schema"] = "http://adaptivecards.io/schemas/adaptive-card.json",
            ["version"] = "1.4",
            ["body"] = body,
            ["actions"] = actions,
        };

        var payload = new JsonObject
        {
            ["type"] = "message",
            ["attachments"] = new JsonArray
            {
                new JsonObject { ["contentType"] = "application/vnd.microsoft.card.adaptive", ["content"] = card },
            },
        };

        return payload.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    private static void AddFact(JsonArray facts, string title, string value) =>
        facts.Add(
            new JsonObject { ["title"] = title, ["value"] = string.IsNullOrWhiteSpace(value) ? "not available" : value }
        );

    private static string FormatSince(ActionableNotification notification) =>
        $"{notification.Since.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC ({ActionableNotificationBuilder.FormatDuration(notification.Age)})";

    private static string Color(ActionableNotification notification) =>
        notification.Kind switch
        {
            NotificationKind.Recovery => "Good",
            _ => notification.Priority switch
            {
                Priority.P1 => "Attention",
                Priority.P2 => "Warning",
                _ => "Default",
            },
        };
}
