using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hmi.Abstractions.Assembly;
using HmiBuilder.Core.Mock;
using HmiBuilder.Services;
using HmiBuilder.Tests.Support;
using HmiBuilder.ViewModels;
using HmiBuilder.Views;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HmiBuilder.Tests.Headless;

/// <summary>NuGet 配置并入设置页的回归测试：侧边栏无独立入口，设置页渲染并刷新 NuGet 分区。</summary>
public class NuGetInSettingsTests
{
    [AvaloniaFact]
    public async Task Settings_EmbedsNuGetSection_AndSidebarHasNoNuGetEntry()
    {
        var sourceStore = new InMemoryNuGetSourceStore([
            new NuGetSource("src-1", "Local", "http://localhost:5000/v3/index.json"),
        ]);
        using ServiceProvider provider = Bootstrapper.Build(
            time: TimeProvider.System,
            options: new ScriptedBackendOptions { ChunkDelayMs = 1 },
            store: new InMemorySettingsStore(),
            clipboard: new NoopClipboardService(),
            nugetSourceStore: sourceStore);
        ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();
        await shell.InitializeAsync();
        Dispatcher.UIThread.RunJobs();

        var window = new MainWindow { DataContext = shell };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        try
        {
            // 侧边栏不再有「NuGet 包」入口
            Assert.DoesNotContain(
                window.GetVisualDescendants().OfType<TextBlock>(),
                tb => tb.Text == Copy.NuGetPackages);

            shell.ShowSettingsCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();

            SettingsViewModel settings = Assert.IsType<SettingsViewModel>(shell.CurrentView);
            NuGetManagerViewModel nuget = Assert.IsType<NuGetManagerViewModel>(settings.NuGetManager);
            Assert.Contains(nuget.Sources, s => s.Id == "src-1");
            Assert.NotEmpty(window.GetVisualDescendants().OfType<NuGetManagerView>());
            Assert.Contains(
                window.GetVisualDescendants().OfType<TextBlock>(),
                tb => tb.Text == Copy.NuGetPackages);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Settings_NuGetSection_AddSource_PersistsToStore()
    {
        var sourceStore = new InMemoryNuGetSourceStore();
        using ServiceProvider provider = Bootstrapper.Build(
            time: TimeProvider.System,
            options: new ScriptedBackendOptions { ChunkDelayMs = 1 },
            store: new InMemorySettingsStore(),
            clipboard: new NoopClipboardService(),
            nugetSourceStore: sourceStore);
        ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();
        await shell.InitializeAsync();
        shell.ShowSettingsCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        NuGetManagerViewModel nuget = Assert.IsType<NuGetManagerViewModel>(shell.Settings!.NuGetManager);
        Assert.True(await nuget.AddSourceAsync("Local", "http://localhost:5000/v3/index.json", null));
        Assert.Single(nuget.Sources);
        Assert.Equal(1, sourceStore.SaveCount);
    }
}
