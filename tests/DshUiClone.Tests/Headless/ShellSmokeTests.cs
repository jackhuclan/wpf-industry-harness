using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using DshUiClone.Core.Mock;
using DshUiClone.Tests.Support;
using DshUiClone.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DshUiClone.Tests.Headless;

/// <summary>Headless 冒烟：窗口构建 / 标题 / 主题资源命中 / 响应式三档。</summary>
public class ShellSmokeTests
{
    [AvaloniaFact]
    public async Task Shell_Initialize_Then_Window_Shows_WithTitle_And_Tiers()
    {
        using ServiceProvider provider = Bootstrapper.Build(
            time: TimeProvider.System,
            options: new ScriptedBackendOptions { ChunkDelayMs = 1 },
            store: new InMemorySettingsStore(),
            clipboard: new NoopClipboardService());
        ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();

        await shell.InitializeAsync();
        Dispatcher.UIThread.RunJobs();

        Assert.True(shell.IsReady);
        Assert.True(shell.Sidebar.IsEmpty);
        Assert.IsType<ChatViewModel>(shell.CurrentView);
        Assert.Equal("DeepSeek Harness", shell.WindowTitle);

        var window = new MainWindow { DataContext = shell };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("DeepSeek Harness", window.Title);

        shell.OnWindowWidthChanged(1440);
        Assert.Equal(LayoutTier.Wide, shell.Tier);
        Assert.Equal(280, shell.SidebarWidth);
        Assert.True(shell.IsSidebarInFlow);
        Assert.False(shell.Sidebar.IsRail);

        shell.OnWindowWidthChanged(1100);
        Assert.Equal(LayoutTier.Wide, shell.Tier);
        Assert.Equal(280, shell.SidebarWidth);

        shell.OnWindowWidthChanged(1000);
        Assert.Equal(LayoutTier.Rail, shell.Tier);
        Assert.Equal(56, shell.SidebarWidth);
        Assert.True(shell.Sidebar.IsRail);
        Assert.False(shell.IsMobile);

        shell.OnWindowWidthChanged(700);
        Assert.Equal(LayoutTier.Mobile, shell.Tier);
        Assert.Equal(0, shell.SidebarWidth);
        Assert.False(shell.IsSidebarInFlow);
        Assert.False(shell.Sidebar.IsRail);

        shell.ToggleDrawerCommand.Execute(null);
        Assert.True(shell.IsDrawerOpen);
        shell.ToggleDrawerCommand.Execute(null);
        Assert.False(shell.IsDrawerOpen);

        window.Close();
    }

    [AvaloniaFact]
    public void ThemeResources_SwitchBetweenLightAndDark()
    {
        Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
        bool foundDark = Application.Current.TryFindResource("dsw-alias-label-primary", ThemeVariant.Dark, out object? darkValue);
        Assert.True(foundDark);
        var darkBrush = Assert.IsType<SolidColorBrush>(darkValue);
        Assert.Equal(Color.Parse("#F9FAFB"), darkBrush.Color);

        bool foundBgDark = Application.Current.TryFindResource("dsw-alias-bg-base", ThemeVariant.Dark, out object? darkBg);
        Assert.True(foundBgDark);
        Assert.Equal(Color.Parse("#151517"), Assert.IsType<SolidColorBrush>(darkBg).Color);

        Application.Current.RequestedThemeVariant = ThemeVariant.Light;
        bool foundLight = Application.Current.TryFindResource("dsw-alias-label-primary", ThemeVariant.Light, out object? lightValue);
        Assert.True(foundLight);
        Assert.Equal(Color.Parse("#0F1115"), Assert.IsType<SolidColorBrush>(lightValue).Color);

        bool foundBubble = Application.Current.TryFindResource("dsw-specific-bubble", ThemeVariant.Light, out object? bubble);
        Assert.True(foundBubble);
        Assert.Equal(Color.Parse("#EDF3FE"), Assert.IsType<SolidColorBrush>(bubble).Color);

        Application.Current.RequestedThemeVariant = ThemeVariant.Default;
    }

    [AvaloniaFact]
    public void ComposerWidth_MatchesClampFormula_At1440()
    {
        using ServiceProvider provider = Bootstrapper.Build(
            time: TimeProvider.System,
            options: new ScriptedBackendOptions { ChunkDelayMs = 1 },
            store: new InMemorySettingsStore(),
            clipboard: new NoopClipboardService());
        ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();
        ChatViewModel chat = shell.Chat!;

        // 1440 窗口 - 280 侧栏 = 1160 聊天区宽；0.64×1160 = 742.4
        chat.SetColumnWidth(1160);
        Assert.Equal(742.4, chat.ContentWidth, 3);
        Assert.Equal(774.4, chat.ComposerWidth, 3);
    }
}
