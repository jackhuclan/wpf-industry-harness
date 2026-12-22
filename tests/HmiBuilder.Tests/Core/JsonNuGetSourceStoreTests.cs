using HmiBuilder.Core.Hmi.Assembly;
using HmiBuilder.Services;
using Xunit;

namespace HmiBuilder.Tests.Core;

/// <summary>NuGet 源配置 JSON 持久化测试。</summary>
public class JsonNuGetSourceStoreTests
{
    [Fact]
    public void Save_ThenLoad_RoundTrips()
    {
        string dir = Directory.CreateTempSubdirectory("nugsrcstore").FullName;
        try
        {
            var store = new JsonNuGetSourceStore(dir);
            var sources = new List<NuGetSource>
            {
                new("src-1", "NuGet.org", "https://api.nuget.org/v3/index.json"),
                new("src-2", "Private", "http://localhost:5000/v3/index.json", "key", Enabled: false),
            };

            store.Save(sources);
            IReadOnlyList<NuGetSource> loaded = store.Load();

            Assert.Equal(2, loaded.Count);
            Assert.Equal("src-1", loaded[0].Id);
            Assert.Equal("NuGet.org", loaded[0].Name);
            Assert.True(loaded[0].Enabled);
            Assert.Null(loaded[0].ApiKey);
            Assert.Equal("Private", loaded[1].Name);
            Assert.Equal("key", loaded[1].ApiKey);
            Assert.False(loaded[1].Enabled);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Load_ReturnsDefaultSource_WhenFileMissing()
    {
        string dir = Directory.CreateTempSubdirectory("nugsrcstore").FullName;
        try
        {
            var store = new JsonNuGetSourceStore(dir);

            IReadOnlyList<NuGetSource> loaded = store.Load();

            Assert.Single(loaded);
            Assert.Equal("NuGet.org", loaded[0].Name);
            Assert.Equal("https://api.nuget.org/v3/index.json", loaded[0].SourceUrl);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Load_ToleratesMalformedConfig_ReturnsDefault()
    {
        string dir = Directory.CreateTempSubdirectory("nugsrcstore").FullName;
        try
        {
            var store = new JsonNuGetSourceStore(dir);
            File.WriteAllText(store.FilePath, "{ not json");

            IReadOnlyList<NuGetSource> loaded = store.Load();

            Assert.Single(loaded);
            Assert.Equal("NuGet.org", loaded[0].Name);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Load_FiltersOutInvalidEntries()
    {
        string dir = Directory.CreateTempSubdirectory("nugsrcstore").FullName;
        try
        {
            var store = new JsonNuGetSourceStore(dir);
            store.Save(
            [
                new("src-1", "NuGet.org", "https://api.nuget.org/v3/index.json"),
                new("", "", ""), // 无效，应被过滤
            ]);

            IReadOnlyList<NuGetSource> loaded = store.Load();

            Assert.Single(loaded);
            Assert.Equal("src-1", loaded[0].Id);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
