using HmiBuilder.Core.Hmi.Assembly;
using HmiBuilder.Tests.Support;
using Xunit;

namespace HmiBuilder.Tests.Core;

/// <summary>
/// NuGet 源管理服务单测：增删改查、启用禁用、冲突与校验。
/// 全部走内存存储，不触网。
/// </summary>
public class NuGetSourceManagerTests
{
    private static NuGetSourceManager NewManager(IReadOnlyList<NuGetSource>? initial = null)
    {
        return new NuGetSourceManager(new InMemoryNuGetSourceStore(initial));
    }

    [Fact]
    public void Add_CreatesSource_WithGeneratedId_AndPersists()
    {
        NuGetSourceManager manager = NewManager();

        NuGetSource added = manager.Add("NuGet.org", "https://api.nuget.org/v3/index.json");

        Assert.Equal("src-1", added.Id);
        Assert.Equal("NuGet.org", added.Name);
        Assert.True(added.Enabled);
        Assert.Single(manager.List());
    }

    [Fact]
    public void Add_GeneratesIncrementingIds()
    {
        NuGetSourceManager manager = NewManager();
        manager.Add("A", "https://a.example/v3/index.json");
        NuGetSource second = manager.Add("B", "https://b.example/v3/index.json");

        Assert.Equal("src-2", second.Id);
        Assert.Equal(2, manager.List().Count);
    }

    [Fact]
    public void Add_RejectsInvalidUrl()
    {
        NuGetSourceManager manager = NewManager();

        Assert.Throws<ArgumentException>(() => manager.Add("Bad", "not-a-url"));
        Assert.Throws<ArgumentException>(() => manager.Add("Empty", ""));
    }

    [Fact]
    public void Add_RejectsDuplicateUrl_AndDuplicateName()
    {
        NuGetSourceManager manager = NewManager();
        manager.Add("NuGet.org", "https://api.nuget.org/v3/index.json");

        Assert.Throws<ArgumentException>(() => manager.Add("Another", "https://api.nuget.org/v3/index.json"));
        Assert.Throws<ArgumentException>(() => manager.Add("NuGet.org", "https://other.example/v3/index.json"));
    }

    [Fact]
    public void Edit_UpdatesFields_ByKey()
    {
        NuGetSourceManager manager = NewManager();
        NuGetSource added = manager.Add("NuGet.org", "https://api.nuget.org/v3/index.json", "key1");

        NuGetSource updated = manager.Edit(added.Id, "NuGet 官方", "https://api.nuget.org/v3/index.json", apiKey: "", enabled: false);

        Assert.Equal(added.Id, updated.Id);
        Assert.Equal("NuGet 官方", updated.Name);
        Assert.False(updated.Enabled);
        Assert.Null(updated.ApiKey);
        Assert.Single(manager.List());
        Assert.Equal("NuGet 官方", manager.List()[0].Name);
    }

    [Fact]
    public void Edit_KeepsApiKey_WhenNullPassed()
    {
        NuGetSourceManager manager = NewManager();
        NuGetSource added = manager.Add("NuGet.org", "https://api.nuget.org/v3/index.json", "secret");

        NuGetSource updated = manager.Edit(added.Id, "NuGet.org", "https://api.nuget.org/v3/index.json", apiKey: null);

        Assert.Equal("secret", updated.ApiKey);
    }

    [Fact]
    public void Edit_Throws_WhenIdNotFound()
    {
        NuGetSourceManager manager = NewManager();

        Assert.Throws<KeyNotFoundException>(() => manager.Edit("missing", "X", "https://x.example/v3/index.json"));
    }

    [Fact]
    public void Remove_DeletesSource_AndSilentlyIgnoresMissing()
    {
        NuGetSourceManager manager = NewManager();
        NuGetSource added = manager.Add("NuGet.org", "https://api.nuget.org/v3/index.json");

        manager.Remove(added.Id);
        Assert.Empty(manager.List());

        manager.Remove("missing"); // 不抛异常
    }

    [Fact]
    public void SetEnabled_TogglesState_AndThrowsWhenMissing()
    {
        NuGetSourceManager manager = NewManager();
        NuGetSource added = manager.Add("NuGet.org", "https://api.nuget.org/v3/index.json");

        NuGetSource disabled = manager.SetEnabled(added.Id, false);
        Assert.False(disabled.Enabled);
        Assert.False(manager.List()[0].Enabled);

        Assert.Throws<KeyNotFoundException>(() => manager.SetEnabled("missing", true));
    }

    [Fact]
    public void EnabledSources_ReturnsOnlyEnabled()
    {
        NuGetSourceManager manager = NewManager();
        NuGetSource a = manager.Add("A", "https://a.example/v3/index.json");
        manager.Add("B", "https://b.example/v3/index.json");
        manager.SetEnabled(a.Id, false);

        IReadOnlyList<NuGetSource> enabled = manager.EnabledSources();

        Assert.Single(enabled);
        Assert.Equal("B", enabled[0].Name);
    }
}
