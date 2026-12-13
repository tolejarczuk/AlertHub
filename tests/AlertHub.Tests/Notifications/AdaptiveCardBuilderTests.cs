using System.Text.Json.Nodes;
using AlertHub.Core.Model;
using AlertHub.Core.Notifications;
using AlertHub.Infrastructure.Notifications;

namespace AlertHub.Tests.Notifications;

[TestFixture]
public sealed class AdaptiveCardBuilderTests
{
    [Test]
    public void TheCardContainsTheSevenContractFields()
    {
        var card = ParseCard(Notification());
        var facts = card["body"]![1]!["facts"]!.AsArray();
        var titles = facts.Select(fact => fact!["title"]!.GetValue<string>()).ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(
                titles,
                Is.EquivalentTo(new[] { "Service", "Impact", "Since", "Evidence", "First action", "Owner", "Runbook" })
            );
            Assert.That(facts.All(fact => !string.IsNullOrWhiteSpace(fact!["value"]!.GetValue<string>())), Is.True);
        });
    }

    [Test]
    public void TheCardCarriesTheIncidentLinkAndTheAfterHoursReality()
    {
        var card = ParseCard(Notification());
        var footer = card["body"]![2]!["text"]!.GetValue<string>();
        var actions = card["actions"]!.AsArray();

        Assert.Multiple(() =>
        {
            Assert.That(footer, Does.Contain("AH-1042"));
            Assert.That(footer, Does.Contain("no on-call rota"));
            Assert.That(actions, Has.Count.EqualTo(2));
            Assert.That(actions[0]!["title"]!.GetValue<string>(), Is.EqualTo("Open incident"));
        });
    }

    [Test]
    public void AMissingRunbookKeepsTheFieldAndRemovesTheAction()
    {
        var notification = Notification() with { RunbookUrl = null };
        var card = ParseCard(notification);
        var facts = card["body"]![1]!["facts"]!.AsArray();
        var runbook = facts.Single(fact => fact!["title"]!.GetValue<string>() == "Runbook");

        Assert.Multiple(() =>
        {
            Assert.That(runbook!["value"]!.GetValue<string>(), Is.EqualTo("not configured"));
            Assert.That(card["actions"]!.AsArray(), Has.Count.EqualTo(1));
        });
    }

    [Test]
    public void PriorityAndRecoveryDriveTheCardColour()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ColorFor(Priority.P1), Is.EqualTo("Attention"));
            Assert.That(ColorFor(Priority.P2), Is.EqualTo("Warning"));
            Assert.That(ColorFor(Priority.P4), Is.EqualTo("Default"));
            Assert.That(ColorFor(Priority.P1, NotificationKind.Recovery), Is.EqualTo("Good"));
        });
    }

    [Test]
    public void ThePayloadIsATeamsMessageWithAnAdaptiveCard()
    {
        var payload = ParsePayload(Notification());
        var attachment = payload["attachments"]![0]!;

        Assert.Multiple(() =>
        {
            Assert.That(payload["type"]!.GetValue<string>(), Is.EqualTo("message"));
            Assert.That(
                attachment["contentType"]!.GetValue<string>(),
                Is.EqualTo("application/vnd.microsoft.card.adaptive")
            );
            Assert.That(
                attachment["content"]!["$schema"]!.GetValue<string>(),
                Is.EqualTo("http://adaptivecards.io/schemas/adaptive-card.json")
            );
        });
    }

    private static string ColorFor(Priority priority, NotificationKind kind = NotificationKind.Problem)
    {
        var card = ParseCard(Notification() with { Priority = priority, Kind = kind });
        return card["body"]![0]!["color"]!.GetValue<string>();
    }

    private static JsonNode ParsePayload(ActionableNotification notification) =>
        JsonNode.Parse(AdaptiveCardBuilder.Build(notification))!;

    private static JsonNode ParseCard(ActionableNotification notification) =>
        ParsePayload(notification)["attachments"]![0]!["content"]!;

    private static ActionableNotification Notification() =>
        new()
        {
            IncidentId = "AH-1042",
            Priority = Priority.P1,
            Title = "P1 - Portal - No MQTT messages received",
            Service = "Portal / ingress (prod)",
            Impact = "Robot data is not being received.",
            Since = new DateTimeOffset(2026, 12, 1, 14, 3, 0, TimeSpan.Zero),
            Age = TimeSpan.FromMinutes(12),
            Evidence = "No MQTT messages for 6 min (threshold 3 min)",
            FirstAction = "Check the ingress deployment.",
            Owner = "T. Olejarczuk",
            BackupOwner = "infra",
            RunbookUrl = "https://runbooks.example/portal",
            IncidentUrl = "https://alert-hub.example/incidents/AH-1042",
            Kind = NotificationKind.Problem,
            Note = "Best effort outside office hours (no on-call rota).",
        };
}
