using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HmiBuilder.Core.Mock;
using HmiBuilder.Tests.Support;
using HmiBuilder.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HmiBuilder.Tests.Headless;

/// <summary>
/// 回归：侧边栏手动收起为 56px 图标轨后必须仍有可见、可点的「展开侧边栏」入口，
/// 点击后回到 280 展开态；1000 宽自动收轨后同样可展开。
/// </summary>
public class SidebarExpandRegressionTests
{
    private static ServiceProvider CreateProvider()
    {
        return Bootstrapper.Build(
            time: TimeProvider.System,
            options: new ScriptedBackendOptions { ChunkDelayMs = 0 },
            store: new InMemorySettingsStore(),
            clipboard: new NoopClipboardService());
    }

    private static Button FindVisibleCollapseButton(MainWindow window, ShellViewModel shell)
    {
        var matches = window.GetVisualDescendants()
            .OfType<Button>()
            .Where(b => b.IsEffectivelyVisible && ReferenceEquals(b.Command, shell.Sidebar.CollapseSidebarCommand))
            .ToList();
        Assert.Single(matches);
        return matches[0];
    }

    [AvaloniaFact]
    public async Task ManualCollapse_ThenRailExpandButton_RestoresExpandedSidebar()
    {
        using ServiceProvider provider = CreateProvider();
        ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();
        await shell.InitializeAsync();
        Dispatcher.UIThread.RunJobs();

        var window = new MainWindow { DataContext = shell };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            shell.OnWindowWidthChanged(1440);
            Dispatcher.UIThread.RunJobs();
            Assert.False(shell.IsRail);
            Assert.False(shell.Sidebar.IsRail);
            Assert.Equal(280, shell.SidebarWidth);

            // 展开态点击「收起侧边栏」→ 56 图标轨
            shell.ToggleSidebarCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(shell.IsRail);
            Assert.True(shell.Sidebar.IsRail);
            Assert.Equal(56, shell.SidebarWidth);

            // rail 分支存在真实可点的展开入口（可见且绑定 CollapseSidebarCommand）
            Button expandButton = FindVisibleCollapseButton(window, shell);
            expandButton.Command!.Execute(expandButton.CommandParameter);
            Dispatcher.UIThread.RunJobs();

            Assert.False(shell.IsRail);
            Assert.False(shell.Sidebar.IsRail);
            Assert.Equal(280, shell.SidebarWidth);
            // 展开态重新出现展开分支的收起按钮（rail 入口隐藏）
            Assert.False(shell.Sidebar.IsRail);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task AutoRail_At1000_AlsoExposesExpandEntry()
    {
        using ServiceProvider provider = CreateProvider();
        ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();
        await shell.InitializeAsync();
        Dispatcher.UIThread.RunJobs();

        var window = new MainWindow { DataContext = shell };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            shell.OnWindowWidthChanged(1000);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(LayoutTier.Rail, shell.Tier);
            Assert.True(shell.IsRail);
            Assert.True(shell.Sidebar.IsRail);
            Assert.Equal(56, shell.SidebarWidth);

            Button expandButton = FindVisibleCollapseButton(window, shell);
            expandButton.Command!.Execute(expandButton.CommandParameter);
            Dispatcher.UIThread.RunJobs();

            Assert.False(shell.IsRail);
            Assert.False(shell.Sidebar.IsRail);
            Assert.Equal(280, shell.SidebarWidth);
        }
        finally
        {
            window.Close();
        }
    }
}
