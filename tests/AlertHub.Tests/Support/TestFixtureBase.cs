using AlertHub.Infrastructure.Configuration;

namespace AlertHub.Tests.Support;

public abstract class TestFixtureBase
{
    protected LoadedConfiguration Config { get; private set; } = null!;

    [OneTimeSetUp]
    public void LoadConfiguration()
    {
        Config = YamlConfigurationLoader.Load(Path.Combine(TestContext.CurrentContext.TestDirectory, "config"));
    }
}
