namespace AlertHub.Core.Abstractions;

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}
