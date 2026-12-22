using HmiBuilder.Core.Errors;
using HmiBuilder.Core.Mock;
using HmiBuilder.Core.Models;
using HmiBuilder.Services;
using HmiBuilder.Tests.Support;
using Xunit;

namespace HmiBuilder.Tests.Core;

/// <summary>
/// 设置校验 / 持久化边界与「重启恢复外观偏好」模拟（QA 独立编写）：
/// JsonSettingsStore 边界与损坏载荷、SettingsCoordinator 回退语义、跨进程重启回灌。
/// </summary>
public class SettingsEdgeCaseTests
{
    private static string NewTempDir()
    {
        return Path.Combine(Path.GetTempPath(), "dsh-qa-settings-" + Guid.NewGuid().ToString("N"));
    }

    private static void SafeDelete(string dir)
    {
        try
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, true);
            }
        }
        catch (IOException)
        {
            // 清理失败不影响断言结论。
        }
    }

    [Fact]
    public void JsonSettingsStore_RoundTripsBoundaries_AndCreatesNestedDirectory()
    {
        string dir = NewTempDir();
        try
        {
            var store = new JsonSettingsStore(Path.Combine(dir, "nested", "deeper"));
            Assert.Null(store.Load());

            var min = new SettingsDto(ThemeMode.System, 10, "deepseek-r1");
            store.Save(min);
            Assert.Equal(min, store.Load());
            string json = File.ReadAllText(store.FilePath);
            Assert.Contains("\"System\"", json, StringComparison.Ordinal);

            var max = new SettingsDto(ThemeMode.Dark, 22, "deepseek-v3");
            store.Save(max);
            Assert.Equal(max, store.Load());
            Assert.Contains("\"Dark\"", File.ReadAllText(store.FilePath), StringComparison.Ordinal);
        }
        finally
        {
            SafeDelete(dir);
        }
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{\"Theme\":\"Purple\",\"ContentFontSize\":14,\"ModelId\":\"deepseek-v3\"}")]
    [InlineData("{\"Theme\":7,\"ContentFontSize\":14,\"ModelId\":\"deepseek-v3\"}")]
    [InlineData("{\"Theme\":\"Light\",\"ContentFontSize\":9,\"ModelId\":\"deepseek-v3\"}")]
    [InlineData("{\"Theme\":\"Light\",\"ContentFontSize\":23,\"ModelId\":\"deepseek-v3\"}")]
    [InlineData("{\"Theme\":\"Light\",\"ContentFontSize\":14,\"ModelId\":\"\"}")]
    public void JsonSettingsStore_CorruptOrOutOfRange_FallsBackToNull(string payload)
    {
        string dir = NewTempDir();
        try
        {
            var store = new JsonSettingsStore(dir);
            Directory.CreateDirectory(dir);
            File.WriteAllText(store.FilePath, payload);
            Assert.Null(store.Load());
        }
        finally
        {
            SafeDelete(dir);
        }
    }

    [Fact]
    public void JsonSettingsStore_DefaultDirectory_MatchesPlatformConvention()
    {
        string dir = JsonSettingsStore.ResolveDefaultDirectory();
        Assert.EndsWith(Path.Combine("HmiBuilder"), dir, StringComparison.Ordinal);
        if (OperatingSystem.IsMacOS())
        {
            Assert.Contains(Path.Combine("Library", "Application Support"), dir, StringComparison.Ordinal);
        }
        else if (OperatingSystem.IsLinux())
        {
            Assert.EndsWith(Path.Combine(".config", "HmiBuilder"), dir, StringComparison.Ordinal);
        }

        Assert.EndsWith("settings.json", new JsonSettingsStore().FilePath, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Coordinator_Update_Invalid_DoesNotApplyPersistOrNotify()
    {
        var backend = new ScriptedHarnessBackend(TimeProvider.System, new ScriptedBackendOptions { ChunkDelayMs = 0 });
        var theme = new StubThemeService();
        var store = new InMemorySettingsStore();
        var coordinator = new SettingsCoordinator(backend, theme, store);
        int changed = 0;
        coordinator.Changed += (_, _) => changed++;

        await Assert.ThrowsAsync<HarnessException>(() => coordinator.UpdateAsync(new SettingsPatch(ContentFontSize: 9)));
        await Assert.ThrowsAsync<HarnessException>(() => coordinator.UpdateAsync(new SettingsPatch(ContentFontSize: 23)));
        await Assert.ThrowsAsync<HarnessException>(() => coordinator.UpdateAsync(new SettingsPatch(ModelId: "gpt-x")));
        await Assert.ThrowsAsync<HarnessException>(() => coordinator.UpdateAsync(new SettingsPatch(Theme: (ThemeMode)42)));

        Assert.Empty(theme.Applied);
        Assert.Null(store.Saved);
        Assert.Equal(0, store.SaveCount);
        Assert.Equal(0, changed);
        Assert.Equal(SettingsCoordinator.DefaultSettings, coordinator.Current);
        Assert.Equal(SettingsCoordinator.DefaultSettings, await backend.GetSettingsAsync());
    }

    [Fact]
    public async Task Coordinator_Initialize_InvalidLocal_FallsBackToBackendWithoutThrowing()
    {
        var backend = new ScriptedHarnessBackend(TimeProvider.System, new ScriptedBackendOptions { ChunkDelayMs = 0 });
        await backend.UpdateSettingsAsync(new SettingsPatch(Theme: ThemeMode.Dark, ContentFontSize: 16));
        var theme = new StubThemeService();
        var store = new InMemorySettingsStore();
        var coordinator = new SettingsCoordinator(backend, theme, store);

        await coordinator.InitializeAsync(new SettingsDto(ThemeMode.Light, 99, "deepseek-v3"));

        Assert.Equal(new SettingsDto(ThemeMode.Dark, 16, "deepseek-v3"), coordinator.Current);
        Assert.Single(theme.Applied);
        Assert.Equal(coordinator.Current, theme.Applied[0]);
        Assert.Null(store.Saved);

        var coordinator2 = new SettingsCoordinator(backend, new StubThemeService(), new InMemorySettingsStore());
        await coordinator2.InitializeAsync(new SettingsDto(ThemeMode.Light, 14, "model-missing"));
        Assert.Equal(coordinator.Current, coordinator2.Current);
    }

    [Fact]
    public async Task Coordinator_SequentialPatches_AccumulateAndPersistLatest()
    {
        var backend = new ScriptedHarnessBackend(TimeProvider.System, new ScriptedBackendOptions { ChunkDelayMs = 0 });
        var theme = new StubThemeService();
        var store = new InMemorySettingsStore();
        var coordinator = new SettingsCoordinator(backend, theme, store);

        await coordinator.UpdateAsync(new SettingsPatch(Theme: ThemeMode.Dark));
        var dark = new SettingsDto(ThemeMode.Dark, 14, "deepseek-v3");
        Assert.Equal(dark, coordinator.Current);
        Assert.Equal(dark, store.Saved);

        await coordinator.UpdateAsync(new SettingsPatch(ContentFontSize: 20));
        var big = new SettingsDto(ThemeMode.Dark, 20, "deepseek-v3");
        Assert.Equal(big, coordinator.Current);
        Assert.Equal(big, store.Saved);

        await coordinator.UpdateAsync(new SettingsPatch(ModelId: "deepseek-r1"));
        var model = new SettingsDto(ThemeMode.Dark, 20, "deepseek-r1");
        Assert.Equal(model, coordinator.Current);
        Assert.Equal(model, store.Saved);
        Assert.Equal(model, await backend.GetSettingsAsync());
        Assert.Equal(3, theme.Applied.Count);
        Assert.Equal(3, store.SaveCount);
    }

    [Fact]
    public async Task RestartSimulation_FreshProcessLikeObjects_RestoreAppearanceFromDisk()
    {
        string dir = NewTempDir();
        try
        {
            // —— 第一次「进程」：改主题 / 字号 / 模型并落盘 ——
            var backend1 = new ScriptedHarnessBackend(TimeProvider.System, new ScriptedBackendOptions { ChunkDelayMs = 0 });
            var store1 = new JsonSettingsStore(dir);
            var coordinator1 = new SettingsCoordinator(backend1, new StubThemeService(), store1);
            await coordinator1.InitializeAsync(null);
            await coordinator1.UpdateAsync(new SettingsPatch(Theme: ThemeMode.Dark, ContentFontSize: 18));
            await coordinator1.UpdateAsync(new SettingsPatch(ModelId: "deepseek-r1"));
            Assert.Equal(new SettingsDto(ThemeMode.Dark, 18, "deepseek-r1"), store1.Load());

            // —— 第二次「进程」：新后端（内存清空）+ 同一磁盘目录 → 先把本地值应用再回灌后端 ——
            var backend2 = new ScriptedHarnessBackend(TimeProvider.System, new ScriptedBackendOptions { ChunkDelayMs = 0 });
            var store2 = new JsonSettingsStore(dir);
            SettingsDto? local = store2.Load();
            Assert.NotNull(local);

            var theme2 = new StubThemeService();
            theme2.Apply(local!); // 组合根在建窗之前先应用本地外观（App.axaml.cs 步骤 3）
            var coordinator2 = new SettingsCoordinator(backend2, theme2, store2);
            await coordinator2.InitializeAsync(local);

            Assert.Equal(new SettingsDto(ThemeMode.Dark, 18, "deepseek-r1"), coordinator2.Current);
            Assert.Equal(new SettingsDto(ThemeMode.Dark, 18, "deepseek-r1"), await backend2.GetSettingsAsync());
            Assert.Equal(ThemeMode.Dark, theme2.Applied[0].Theme);

            // 会话数据仅内存：新后端首屏无会话（PRD §7 假设 3）。
            Assert.Empty(await backend2.ListSessionsAsync());
        }
        finally
        {
            SafeDelete(dir);
        }
    }
}
