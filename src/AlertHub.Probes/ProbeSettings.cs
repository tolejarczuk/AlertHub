using System.Globalization;
using AlertHub.Core.Model;

namespace AlertHub.Probes;

internal static class ProbeSettings
{
    public static string? Get(ProbeDefinition definition, string key) =>
        definition.Settings.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    public static int GetInt(ProbeDefinition definition, string key, int fallback) =>
        int.TryParse(Get(definition, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : fallback;

    public static int GetThresholdInt(ProbeDefinition definition, string key, int fallback) =>
        int.TryParse(
            definition.Thresholds.TryGetValue(key, out var value) ? value : null,
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var parsed
        )
            ? parsed
            : fallback;

    public static string? Secret(ProbeDefinition definition, string key)
    {
        var value = Get(definition, key);
        if (value is null)
        {
            return null;
        }

        return value.StartsWith("env:", StringComparison.OrdinalIgnoreCase)
            ? Environment.GetEnvironmentVariable(value[4..])
            : value;
    }
}
