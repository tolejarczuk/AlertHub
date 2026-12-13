using AlertHub.Core.Model;
using AlertHub.Core.Probes;

namespace AlertHub.Probes;

public interface IProbe
{
    string Type { get; }

    Task<ProbeResult> RunAsync(ProbeDefinition definition, CancellationToken cancellationToken);
}
