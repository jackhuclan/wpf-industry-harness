using DshUiClone.Core.Hmi.Assembly;
using Xunit;

namespace DshUiClone.Tests.Core;

/// <summary>NuGet 源配置加载器测试（阶段：私有源接入）。</summary>
public class NuGetSourceConfigLoaderTests
{
    [Fact]
    public void Load_ReadsPrivateSourceWithApiKey_FromConfigFile()
    {
        string dir = Directory.CreateTempSubdirectory("nugsrc").FullName;
        try
        {
            string config = Path.Combine(dir, "nuget.sources.json");
            File.WriteAllText(config,
                """
                {
                  "sources": [
                    { "source": "http://localhost:5000/v3/index.json", "apiKey": "test-key" },
                    { "source": "https://api.nuget.org/v3/index.json" }
                  ]
                }
                """);

            IReadOnlyList<NuGetSourceConfig> sources = NuGetSourceConfigLoader.Load(dir);

            Assert.Equal(2, sources.Count);
            Assert.Equal("http://localhost:5000/v3/index.json", sources[0].SourceUrl);
            Assert.Equal("test-key", sources[0].ApiKey);
            Assert.Equal("https://api.nuget.org/v3/index.json", sources[1].SourceUrl);
            Assert.Null(sources[1].ApiKey);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Load_DefaultsToNugetOrg_WhenNoConfigFile()
    {
        string dir = Directory.CreateTempSubdirectory("nugsrc").FullName;
        try
        {
            IReadOnlyList<NuGetSourceConfig> sources = NuGetSourceConfigLoader.Load(dir);

            Assert.Single(sources);
            Assert.Equal("https://api.nuget.org/v3/index.json", sources[0].SourceUrl);
            Assert.Null(sources[0].ApiKey);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Load_ToleratesMalformedConfig_AndFallsBackToDefault()
    {
        string dir = Directory.CreateTempSubdirectory("nugsrc").FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "nuget.sources.json"), "{ not valid json");

            IReadOnlyList<NuGetSourceConfig> sources = NuGetSourceConfigLoader.Load(dir);

            Assert.Single(sources);
            Assert.Equal("https://api.nuget.org/v3/index.json", sources[0].SourceUrl);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
