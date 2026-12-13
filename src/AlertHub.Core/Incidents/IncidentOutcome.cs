using AlertHub.Core.Model;

namespace AlertHub.Core.Incidents;

public sealed record IncidentOutcome(Incident? Incident, bool ShouldNotify, NotificationKind? Kind, string Reason);
