namespace AlertHub.Core.Model;

public sealed record IncidentTransition(
    Guid Id,
    DateTimeOffset At,
    IncidentState? From,
    IncidentState To,
    string Action,
    string? Actor,
    string? Note
);
