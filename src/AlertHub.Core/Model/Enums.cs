namespace AlertHub.Core.Model;

public enum Priority
{
    P1 = 1,
    P2 = 2,
    P3 = 3,
    P4 = 4,
}

public enum IncidentState
{
    Received,
    Suppressed,
    Open,
    Notified,
    Acknowledged,
    Resolved,
    Reopened,
    Closed,
}

public enum FailureClass
{
    DataFlow,
    Availability,
    Capacity,
    Security,
    Backup,
    Certificate,
    Delivery,
    Info,
}

public enum AlertEnvironment
{
    Prod,
    Staging,
    Test,
    Dev,
}

public enum SourceEventType
{
    Problem,
    Recovery,
}

public enum ProbeStatus
{
    Ok,
    Fail,
    Error,
}

public enum NotificationChannel
{
    Teams,
    Email,
    Console,
}

public enum NotificationKind
{
    Problem,
    Recovery,
    Escalation,
    Reopened,
}

public enum SuppressionReason
{
    Maintenance,
    Inhibited,
    Manual,
}

public static class AlertEnumText
{
    public static string ToWire(this Priority priority) => priority.ToString();

    public static string ToWire(this IncidentState state) => state.ToString().ToLowerInvariant();

    public static string ToWire(this AlertEnvironment environment) =>
        environment switch
        {
            AlertEnvironment.Prod => "prod",
            AlertEnvironment.Staging => "staging",
            AlertEnvironment.Test => "test",
            AlertEnvironment.Dev => "dev",
            _ => throw new ArgumentOutOfRangeException(nameof(environment), environment, null),
        };

    public static string ToWire(this FailureClass failureClass) =>
        failureClass switch
        {
            FailureClass.DataFlow => "data_flow",
            FailureClass.Availability => "availability",
            FailureClass.Capacity => "capacity",
            FailureClass.Security => "security",
            FailureClass.Backup => "backup",
            FailureClass.Certificate => "certificate",
            FailureClass.Delivery => "delivery",
            FailureClass.Info => "info",
            _ => throw new ArgumentOutOfRangeException(nameof(failureClass), failureClass, null),
        };

    public static bool TryParseEnvironment(string? value, out AlertEnvironment environment)
    {
        environment = AlertEnvironment.Prod;
        return value?.Trim().ToLowerInvariant() switch
        {
            "prod" => Set(AlertEnvironment.Prod, out environment),
            "staging" => Set(AlertEnvironment.Staging, out environment),
            "test" => Set(AlertEnvironment.Test, out environment),
            "dev" => Set(AlertEnvironment.Dev, out environment),
            _ => false,
        };

        static bool Set(AlertEnvironment parsed, out AlertEnvironment target)
        {
            target = parsed;
            return true;
        }
    }

    public static bool TryParseFailureClass(string? value, out FailureClass failureClass)
    {
        failureClass = FailureClass.Info;
        return value?.Trim().ToLowerInvariant() switch
        {
            "data_flow" => Set(FailureClass.DataFlow, out failureClass),
            "availability" => Set(FailureClass.Availability, out failureClass),
            "capacity" => Set(FailureClass.Capacity, out failureClass),
            "security" => Set(FailureClass.Security, out failureClass),
            "backup" => Set(FailureClass.Backup, out failureClass),
            "certificate" => Set(FailureClass.Certificate, out failureClass),
            "delivery" => Set(FailureClass.Delivery, out failureClass),
            "info" => Set(FailureClass.Info, out failureClass),
            _ => false,
        };

        static bool Set(FailureClass parsed, out FailureClass target)
        {
            target = parsed;
            return true;
        }
    }

    public static bool TryParsePriority(string? value, out Priority priority) =>
        Enum.TryParse(value, ignoreCase: true, out priority) && Enum.IsDefined(priority);
}
