using System.Globalization;
using AlertHub.Core.Model;

namespace AlertHub.Core.Incidents;

public sealed class PriorityEngine
{
    private readonly PriorityRuleSet _ruleSet;

    public PriorityEngine(PriorityRuleSet ruleSet) => _ruleSet = ruleSet;

    public PriorityDecision Evaluate(PriorityContext context)
    {
        foreach (var rule in _ruleSet.Rules)
        {
            if (!rule.IsDefault && !Matches(rule, context))
            {
                continue;
            }

            var decision = new PriorityDecision(
                rule.Priority,
                rule.Id,
                Describe(rule, context),
                _ruleSet.Version,
                Unmatched: rule.IsDefault
            );

            return CapForUnknownService(decision, context);
        }

        return new PriorityDecision(Priority.P3, "R9", "no rule matched", _ruleSet.Version, Unmatched: true);
    }

    private static bool Matches(PriorityRule rule, PriorityContext context)
    {
        var allMatch = rule.All.Count == 0 || rule.All.All(condition => ConditionMatches(condition, context));
        var anyMatch = rule.Any.Count == 0 || rule.Any.Any(condition => ConditionMatches(condition, context));
        return allMatch && anyMatch;
    }

    private static bool ConditionMatches(RuleCondition condition, PriorityContext context)
    {
        var actual = FieldValue(condition.Field, context);
        if (actual is null)
        {
            return false;
        }

        return condition.Values.Any(value => string.Equals(actual, value.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private static string? FieldValue(string field, PriorityContext context) =>
        field.Trim().ToLowerInvariant() switch
        {
            "tier" => context.Tier.ToString(CultureInfo.InvariantCulture),
            "env" or "environment" => context.Environment.ToWire(),
            "failure_class" => context.FailureClass.ToWire(),
            "customer_impact" => Boolean(context.CustomerImpact),
            "data_loss_risk" => Boolean(context.DataLossRisk),
            "threshold_critical" => Boolean(context.ThresholdCritical),
            "severity" or "severity_raw" => context.SeverityRaw?.Trim().ToLowerInvariant() ?? "",
            _ => null,
        };

    private static string Boolean(bool value) => value ? "true" : "false";

    private static string Describe(PriorityRule rule, PriorityContext context)
    {
        var conditions = rule.All.Count > 0 ? rule.All : rule.Any;
        var matched =
            conditions.Count == 0
                ? "default"
                : string.Join(
                    ", ",
                    conditions.Select(condition => $"{condition.Field}={FieldValue(condition.Field, context)}")
                );

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{rule.Id}: {matched}; tier={context.Tier}; env={context.Environment.ToWire()}; failure_class={context.FailureClass.ToWire()}; customer_impact={Boolean(context.CustomerImpact)}; data_loss_risk={Boolean(context.DataLossRisk)}"
        );
    }

    private static PriorityDecision CapForUnknownService(PriorityDecision decision, PriorityContext context)
    {
        if (!context.UnknownService || decision.Priority is not (Priority.P1 or Priority.P2))
        {
            return decision;
        }

        return decision with
        {
            Priority = Priority.P3,
            Reason = decision.Reason + "; unknown service capped at P3; add it to services.yaml",
        };
    }
}
