using AlertHub.Core.Configuration;
using AlertHub.Core.Model;
using AlertHub.Infrastructure.Configuration;

namespace AlertHub.Tests.Configuration;

[TestFixture]
public sealed class YamlConfigurationLoaderTests
{
    private static string ConfigDirectory => Path.Combine(TestContext.CurrentContext.TestDirectory, "config");

    [Test]
    public void LoadsTheRealConfiguration()
    {
        var loaded = YamlConfigurationLoader.Load(ConfigDirectory);

        Assert.Multiple(() =>
        {
            Assert.That(loaded.Services.Services, Has.Count.EqualTo(8));
            Assert.That(loaded.Rules.Rules, Has.Count.EqualTo(9));
            Assert.That(loaded.Probes.Probes, Has.Count.EqualTo(5));
            Assert.That(loaded.PolicyVersion, Is.Not.Empty);
            Assert.That(loaded.Services.Find("portal")?.Tier, Is.EqualTo(1));
            Assert.That(loaded.Rules.Rules[0].Id, Is.EqualTo("R1"));
            Assert.That(loaded.Rules.Rules[0].Priority, Is.EqualTo(Priority.P1));
            Assert.That(loaded.Rules.Rules[^1].IsDefault, Is.True);
        });
    }

    [Test]
    public void RejectsAMissingRequiredServiceField()
    {
        using var config = TempConfig.Create();
        config.ReplaceInServices("owner: t.olejarczuk", "owner: \"\"");

        var exception = Assert.Throws<ConfigurationException>(() => YamlConfigurationLoader.Load(config.Path));
        Assert.That(exception!.Message, Does.Contain("owner"));
    }

    [Test]
    public void RejectsDuplicateRuleIds()
    {
        using var config = TempConfig.Create();
        config.ReplaceInRules("  - id: R2", "  - id: R1");

        var exception = Assert.Throws<ConfigurationException>(() => YamlConfigurationLoader.Load(config.Path));
        Assert.That(exception!.Message, Does.Contain("duplicate rule id"));
    }

    [Test]
    public void RejectsUnsupportedRuleFields()
    {
        using var config = TempConfig.Create();
        config.ReplaceInRules(
            "      - failure_class: [data_flow, availability, backup]",
            "      - failure_clas: [data_flow]"
        );

        var exception = Assert.Throws<ConfigurationException>(() => YamlConfigurationLoader.Load(config.Path));
        Assert.That(exception!.Message, Does.Contain("unsupported field"));
    }

    [Test]
    public void RequiresADefaultRule()
    {
        using var config = TempConfig.Create();
        config.ReplaceInRules("  - id: R9\n    priority: P3\n    default: true\n", "");

        var exception = Assert.Throws<ConfigurationException>(() => YamlConfigurationLoader.Load(config.Path));
        Assert.That(exception!.Message, Does.Contain("default rule"));
    }

    [Test]
    public void RejectsAProbeForAnUnknownService()
    {
        using var config = TempConfig.Create();
        config.ReplaceInProbes("service: portal", "service: does-not-exist");

        var exception = Assert.Throws<ConfigurationException>(() => YamlConfigurationLoader.Load(config.Path));
        Assert.That(exception!.Message, Does.Contain("unknown service"));
    }

    private sealed class TempConfig : IDisposable
    {
        private readonly string _root;

        private TempConfig(string root) => _root = root;

        public string Path => _root;

        public static TempConfig Create()
        {
            var root = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "alerthub-tests-" + Guid.NewGuid().ToString("N")
            );
            Directory.CreateDirectory(root);

            foreach (var file in new[] { "services.yaml", "rules.yaml", "probes.yaml" })
            {
                File.Copy(System.IO.Path.Combine(ConfigDirectory, file), System.IO.Path.Combine(root, file));
            }

            return new TempConfig(root);
        }

        public void ReplaceInServices(string oldValue, string newValue) => Replace("services.yaml", oldValue, newValue);

        public void ReplaceInRules(string oldValue, string newValue) => Replace("rules.yaml", oldValue, newValue);

        public void ReplaceInProbes(string oldValue, string newValue) => Replace("probes.yaml", oldValue, newValue);

        public void Dispose() => Directory.Delete(_root, recursive: true);

        private void Replace(string file, string oldValue, string newValue)
        {
            var path = System.IO.Path.Combine(_root, file);
            var text = File.ReadAllText(path);
            Assert.That(text, Does.Contain(oldValue), $"Test setup expected '{oldValue}' in {file}.");
            File.WriteAllText(path, text.Replace(oldValue, newValue, StringComparison.Ordinal));
        }
    }
}
