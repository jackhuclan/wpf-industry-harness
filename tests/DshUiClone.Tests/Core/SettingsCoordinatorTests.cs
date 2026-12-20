using Avalonia.Styling;
using DshUiClone.Core.Mock;
using DshUiClone.Core.Models;
using DshUiClone.Services;
using DshUiClone.Tests.Support;
using Xunit;

namespace DshUiClone.Tests.Core;

/// <summary>设置协调器（校验 / 应用 / 落盘 / 事件）、JSON 设置存储往返与 ThemeService 映射。</summary>
public class SettingsCoordinatorTests
{
    [Fact]
    public async Task Coordinator_Update_AppliesTheme_Saves_And_RaisesChanged()
    {
        var backend = new ScriptedHarnessBackend(TimeProvider.System, new ScriptedBackendOptions { ChunkDelayMs = 0 });
        var theme = new StubThemeService();
        var store = new InMemorySettingsStore();
        var coordinator = new SettingsCoordinator(backend, theme, store);
        int changed = 0;
        coordinator.Changed += (_, _) => changed++;

        await coordinator.UpdateAsync(new SettingsPatch(Theme: ThemeMode.Dark, ContentFontSize: 16, ModelId: "deepseek-r1"));

        Assert.Equal(ThemeMode.Dark, coordinator.Current.Theme);
        Assert.Equal(16, coordinator.Current.ContentFontSize);
        Assert.Equal("deepseek-r1", coordinator.Current.ModelId);
        Assert.Equal(coordinator.Current, store.Saved);
        Assert.Single(theme.Applied);
        Assert.Equal(ThemeMode.Dark, theme.Applied[0].Theme);
        Assert.Equal(1, changed);

        await Assert.ThrowsAsync<DshUiClone.Core.Errors.HarnessException>(() => coordinator.UpdateAsync(new SettingsPatch(ContentFontSize: 99)));
    }

    [Fact]
    public async Task Coordinator_Initialize_WithLocal_PushesToBackend()
    {
        var backend = new ScriptedHarnessBackend(TimeProvider.System, new ScriptedBackendOptions { ChunkDelayMs = 0 });
        var theme = new StubThemeService();
        var store = new InMemorySettingsStore();
        var coordinator = new SettingsCoordinator(backend, theme, store);

        var local = new SettingsDto(ThemeMode.Dark, 18, "deepseek-r1");
        await coordinator.InitializeAsync(local);

        Assert.Equal(local, coordinator.Current);
        Assert.Equal(local, await backend.GetSettingsAsync());
        Assert.Single(theme.Applied);
        Assert.Equal(local, store.Saved);
    }

    [Fact]
    public async Task Coordinator_Initialize_WithoutLocal_UsesBackendSettings()
    {
        var backend = new ScriptedHarnessBackend(TimeProvider.System, new ScriptedBackendOptions { ChunkDelayMs = 0 });
        await backend.UpdateSettingsAsync(new SettingsPatch(ContentFontSize: 20));
        var theme = new StubThemeService();
        var coordinator = new SettingsCoordinator(backend, theme, new InMemorySettingsStore());

        await coordinator.InitializeAsync(null);

        Assert.Equal(20, coordinator.Current.ContentFontSize);
        Assert.Single(theme.Applied);
    }

    [Fact]
    public void JsonSettingsStore_RoundTrips_And_RejectsInvalid()
    {
        string dir = Path.Combine(Path.GetTempPath(), "dsh-ui-clone-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new JsonSettingsStore(dir);
            Assert.Null(store.Load());
            Assert.EndsWith("settings.json", store.FilePath, StringComparison.Ordinal);

            var settings = new SettingsDto(ThemeMode.Dark, 17, "deepseek-r1");
            store.Save(settings);
            Assert.Equal(settings, store.Load());

            File.WriteAllText(store.FilePath, "{\"Theme\":\"Light\",\"ContentFontSize\":99,\"ModelId\":\"deepseek-v3\"}");
            Assert.Null(store.Load());
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, true);
            }
        }
    }

    [Fact]
    public void ThemeService_Resolve_MapsModes()
    {
        var service = new ThemeService();
        Assert.Equal(ThemeVariant.Light, service.Resolve(ThemeMode.Light));
        Assert.Equal(ThemeVariant.Dark, service.Resolve(ThemeMode.Dark));
        Assert.Equal(ThemeVariant.Default, service.Resolve(ThemeMode.System));
    }
}
