namespace AlertHub.Infrastructure.Persistence.Entities;

public sealed class AuditLogEntity
{
    public Guid Id { get; set; }

    public string Actor { get; set; } = "";

    public string Action { get; set; } = "";

    public string ObjectType { get; set; } = "";

    public Guid ObjectId { get; set; }

    public string? Before { get; set; }

    public string? After { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class PolicyVersionEntity
{
    public string VersionHash { get; set; } = "";

    public DateTimeOffset LoadedAt { get; set; }

    public bool Active { get; set; }
}

public sealed class AcknowledgementEntity
{
    public Guid Id { get; set; }

    public Guid IncidentId { get; set; }

    public string Actor { get; set; } = "";

    public string Action { get; set; } = "";

    public string? Note { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class FeedbackEntity
{
    public Guid Id { get; set; }

    public Guid IncidentId { get; set; }

    public string Actor { get; set; } = "";

    public string Verdict { get; set; } = "";

    public string? Reason { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class ProbeEntity
{
    public string ProbeId { get; set; } = "";

    public string Target { get; set; } = "";

    public string Schedule { get; set; } = "";

    public string ServiceKey { get; set; } = "";

    public DateTimeOffset? LastSuccessAt { get; set; }

    public string? LastStatus { get; set; }

    public string? LastResult { get; set; }
}
