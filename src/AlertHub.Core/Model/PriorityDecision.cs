namespace AlertHub.Core.Model;

public sealed record PriorityDecision(
    Priority Priority,
    string MatchedRule,
    string Reason,
    string PolicyVersion,
    bool Unmatched = false
);

public enum PriorityChange
{
    None,
    Escalated,
    DeEscalated,
}
