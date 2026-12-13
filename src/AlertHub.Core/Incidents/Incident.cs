using AlertHub.Core.Model;

namespace AlertHub.Core.Incidents;

public sealed class Incident
{
    private readonly List<IncidentTransition> _timeline = [];
    private readonly List<Guid> _sourceEventIds = [];

    private Incident() { }

    public Guid Id { get; internal set; }

    public int Number { get; internal set; }

    public string PublicId => $"AH-{Number}";

    public string Fingerprint { get; internal set; } = "";

    public string ServiceKey { get; internal set; } = "";

    public string ServiceDisplayName { get; internal set; } = "";

    public string? Component { get; internal set; }

    public AlertEnvironment Environment { get; internal set; }

    public Priority Priority { get; internal set; }

    public string PriorityReason { get; internal set; } = "";

    public string MatchedRule { get; internal set; } = "";

    public IncidentState State { get; internal set; }

    public string Title { get; internal set; } = "";

    public string Impact { get; internal set; } = "";

    public string FirstAction { get; internal set; } = "";

    public string Owner { get; internal set; } = "";

    public string? BackupOwner { get; internal set; }

    public string? RunbookUrl { get; internal set; }

    public string? DashboardUrl { get; internal set; }

    public string TriggerName { get; internal set; } = "";

    public string? Host { get; internal set; }

    public string EvidenceSummary { get; internal set; } = "";

    public DateTimeOffset FirstSeen { get; internal set; }

    public DateTimeOffset LastSeen { get; internal set; }

    public DateTimeOffset OpenedAt { get; internal set; }

    public DateTimeOffset? NotifiedAt { get; internal set; }

    public DateTimeOffset? AcknowledgedAt { get; internal set; }

    public DateTimeOffset? ResolvedAt { get; internal set; }

    public DateTimeOffset? ClosedAt { get; internal set; }

    public DateTimeOffset? AssessedAt { get; internal set; }

    public int OccurrenceCount { get; internal set; }

    public Guid? ParentIncidentId { get; internal set; }

    public string? SuppressionReason { get; internal set; }

    public string PolicyVersion { get; internal set; } = "";

    public IReadOnlyList<IncidentTransition> Timeline => _timeline;

    public IReadOnlyList<Guid> SourceEventIds => _sourceEventIds;

    public bool IsActive =>
        State
            is IncidentState.Open
                or IncidentState.Notified
                or IncidentState.Acknowledged
                or IncidentState.Reopened
                or IncidentState.Suppressed;

    public static Incident Open(
        SourceEvent sourceEvent,
        string fingerprint,
        PriorityDecision priority,
        ServiceDefinition? service,
        DateTimeOffset now
    )
    {
        var incident = new Incident
        {
            Id = Guid.NewGuid(),
            Number = 0,
            Fingerprint = fingerprint,
            ServiceKey = sourceEvent.Service,
            Component = sourceEvent.Component,
            Environment = sourceEvent.Environment,
            Priority = priority.Priority,
            PriorityReason = priority.Reason,
            MatchedRule = priority.MatchedRule,
            State = IncidentState.Open,
            TriggerName = sourceEvent.TriggerName,
            Host = sourceEvent.Host,
            EvidenceSummary = sourceEvent.Evidence.Summary,
            FirstSeen = sourceEvent.SourceTimestamp,
            LastSeen = sourceEvent.SourceTimestamp,
            OpenedAt = now,
            OccurrenceCount = 1,
            PolicyVersion = priority.PolicyVersion,
        };

        incident.ApplyEnrichment(service);
        incident._sourceEventIds.Add(sourceEvent.EventId);
        incident.AddTransition(
            now,
            null,
            IncidentState.Open,
            "opened",
            "system",
            $"source event {sourceEvent.SourceEventId}"
        );

        return incident;
    }

    public void RecordOccurrence(SourceEvent sourceEvent, DateTimeOffset now)
    {
        EnsureNotClosed();

        OccurrenceCount++;
        if (sourceEvent.SourceTimestamp < FirstSeen)
        {
            FirstSeen = sourceEvent.SourceTimestamp;
        }

        if (sourceEvent.SourceTimestamp > LastSeen)
        {
            LastSeen = sourceEvent.SourceTimestamp;
        }

        EvidenceSummary = sourceEvent.Evidence.Summary;

        if (!_sourceEventIds.Contains(sourceEvent.EventId))
        {
            _sourceEventIds.Add(sourceEvent.EventId);
        }

        AddTransition(
            now,
            State,
            State,
            "occurrence",
            "system",
            $"source event {sourceEvent.SourceEventId}; occurrences={OccurrenceCount}"
        );
    }

    public void ApplyEnrichment(ServiceDefinition? service)
    {
        ServiceDisplayName = service?.DisplayName ?? ServiceKey;
        Title = $"{ServiceDisplayName} - {TriggerName}";
        Impact = service?.Impact ?? "Unknown service - catalogue entry missing.";
        FirstAction = service?.FirstAction ?? "Add the service to the catalogue, then investigate.";
        Owner = service?.Owner ?? "unassigned";
        BackupOwner = service?.BackupOwner;
        RunbookUrl = service?.RunbookUrl;
        DashboardUrl = service?.DashboardUrl;
    }

    public PriorityChange ApplyPriority(PriorityDecision decision, DateTimeOffset now)
    {
        if (decision.Priority == Priority)
        {
            return PriorityChange.None;
        }

        var previous = Priority;
        Priority = decision.Priority;
        PriorityReason = decision.Reason;
        MatchedRule = decision.MatchedRule;
        PolicyVersion = decision.PolicyVersion;

        AddTransition(
            now,
            State,
            State,
            "priority_changed",
            "system",
            $"{previous} -> {decision.Priority}; rule {decision.MatchedRule}"
        );

        return decision.Priority < previous ? PriorityChange.Escalated : PriorityChange.DeEscalated;
    }

    public bool CanNotify(Priority priority) =>
        priority is Priority.P1 or Priority.P2
        && State is not (IncidentState.Suppressed or IncidentState.Resolved or IncidentState.Closed);

    public void MarkNotified(DateTimeOffset now)
    {
        EnsureNotClosed();

        if (State is IncidentState.Suppressed or IncidentState.Resolved)
        {
            throw new InvalidOperationException($"Cannot notify incident {PublicId} in state {State}.");
        }

        var previous = State;
        NotifiedAt ??= now;
        if (State is IncidentState.Open or IncidentState.Reopened)
        {
            State = IncidentState.Notified;
        }

        AddTransition(now, previous, State, "notified", "system", null);
    }

    public void Acknowledge(string actor, DateTimeOffset now, string? note)
    {
        EnsureNotClosed();

        if (State is IncidentState.Resolved or IncidentState.Suppressed)
        {
            throw new InvalidOperationException($"Cannot acknowledge incident {PublicId} in state {State}.");
        }

        var previous = State;
        State = IncidentState.Acknowledged;
        AcknowledgedAt ??= now;
        AddTransition(now, previous, State, "acknowledged", actor, note);
    }

    public bool Resolve(string actor, DateTimeOffset now, string reason)
    {
        if (State is IncidentState.Resolved or IncidentState.Closed)
        {
            return false;
        }

        var previous = State;
        State = IncidentState.Resolved;
        ResolvedAt = now;
        AddTransition(now, previous, State, "resolved", actor, reason);
        return true;
    }

    public void Close(DateTimeOffset now)
    {
        if (State is IncidentState.Closed or not IncidentState.Resolved)
        {
            throw new InvalidOperationException($"Cannot close incident {PublicId} in state {State}.");
        }

        var previous = State;
        State = IncidentState.Closed;
        ClosedAt = now;
        AddTransition(now, previous, State, "closed", "system", null);
    }

    public void Reopen(DateTimeOffset now, string reason)
    {
        if (State is not IncidentState.Resolved)
        {
            throw new InvalidOperationException($"Cannot reopen incident {PublicId} in state {State}.");
        }

        var previous = State;
        State = IncidentState.Reopened;
        ResolvedAt = null;
        ClosedAt = null;
        AddTransition(now, previous, State, "reopened", "system", reason);
    }

    public void Suppress(SuppressionReason reason, DateTimeOffset now, string? note)
    {
        EnsureNotClosed();

        var previous = State;
        State = IncidentState.Suppressed;
        SuppressionReason = reason.ToString();
        AddTransition(now, previous, State, "suppressed", "system", $"{reason}: {note}");
    }

    public void RecordAssessment(string actor, DateTimeOffset now, string verdict)
    {
        AssessedAt ??= now;
        AddTransition(now, State, State, "assessed", actor, verdict);
    }

    internal static Incident Restore() => new();

    internal void RestoreTimeline(IEnumerable<IncidentTransition> timeline)
    {
        _timeline.Clear();
        _timeline.AddRange(timeline);
    }

    internal void RestoreSourceEventIds(IEnumerable<Guid> sourceEventIds)
    {
        _sourceEventIds.Clear();
        _sourceEventIds.AddRange(sourceEventIds);
    }

    private void EnsureNotClosed()
    {
        if (State is IncidentState.Closed)
        {
            throw new InvalidOperationException($"Incident {PublicId} is closed and immutable.");
        }
    }

    private void AddTransition(
        DateTimeOffset at,
        IncidentState? from,
        IncidentState to,
        string action,
        string? actor,
        string? note
    ) => _timeline.Add(new IncidentTransition(Guid.NewGuid(), at, from, to, action, actor, note));
}
