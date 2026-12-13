using System.Security.Cryptography;
using System.Text;
using AlertHub.Core.Model;

namespace AlertHub.Core.Incidents;

public static class FingerprintCalculator
{
    public static string Compute(SourceEvent sourceEvent)
    {
        var parts = sourceEvent.Source.Equals("probe", StringComparison.OrdinalIgnoreCase)
            ? new[]
            {
                "probe",
                sourceEvent.TriggerKey,
                sourceEvent.Host ?? "",
                sourceEvent.Environment.ToWire(),
                sourceEvent.FailureClass.ToWire(),
            }
            : new[]
            {
                "zabbix",
                sourceEvent.Service,
                sourceEvent.Component ?? "",
                sourceEvent.Environment.ToWire(),
                sourceEvent.Host ?? "",
                sourceEvent.TriggerKey,
                sourceEvent.FailureClass.ToWire(),
            };

        var identity = string.Join('|', parts.Select(part => (part ?? "").Trim().ToLowerInvariant()));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity))).ToLowerInvariant();
    }
}
