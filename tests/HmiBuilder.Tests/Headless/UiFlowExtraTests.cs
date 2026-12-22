using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HmiBuilder.Core.Abstractions;
using HmiBuilder.Core.Mock;
using HmiBuilder.Core.Models;
using HmiBuilder.Services;
using HmiBuilder.Tests.Support;
using HmiBuilder.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HmiBuilder.Tests.Headless;

/// <summary>
/// 场景级 UI 冒烟（QA 独立编写）：4 剧本节点落位与审批拒绝分支、标题 / 窗口标题联动、
/// 会话新建 / 切换快照 / 删除回 Hero、设置页切主题与字号持久化、模型切换、基础几何断言。
/// </summary>
public class UiFlowExtraTests
{
    private static ServiceProvider CreateProvider(out InMemorySettingsStore store)
    {
        store = new InMemorySettingsStore();
        return Bootstrapper.Build(
            time: TimeProvider.System,
            options: new ScriptedBackendOptions { ChunkDelayMs = 1 },
            store: store,
            clipboard: new NoopClipboardService());
    }

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 8000)
    {
        var stopwatch = Stopwatch.StartNew();
        while (!condition())
        {
            Dispatcher.UIThread.RunJobs();
            if (stopwatch.ElapsedMilliseconds > timeoutMs)
            {
                throw new TimeoutException($"条件在 {timeoutMs}ms 内未满足");
            }

            await Task.Delay(10);
        }

        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public async Task AllFourScripts_RenderInOrder_InWindow_AndDenyClosesApprovalCard()
    {
        using ServiceProvider provider = CreateProvider(out _);
        ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();
        await shell.InitializeAsync();
        Dispatcher.UIThread.RunJobs();
        ChatViewModel chat = shell.Chat!;
        Assert.True(chat.IsEmpty);
        Assert.True(chat.Composer.IsHero);

        var window = new MainWindow { DataContext = shell };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            // 第 1 轮：文本回复 + 标题联动（首条消息取 24 字内）
            await chat.SendAsync("你好世界");
            await WaitUntilAsync(() => chat.Nodes.OfType<AssistantMessageViewModel>().Any(a => a.Text == MockSeed.ScriptTextReply) && !chat.IsRunning);
            await WaitUntilAsync(() => shell.Sidebar.Sessions.Count == 1 && shell.Sidebar.Sessions[0].Title == "你好世界");

            SessionRowViewModel row = shell.Sidebar.Sessions[0];
            Assert.True(row.IsSelected);
            Assert.Equal("你好世界", chat.ActiveSessionTitle);
            Assert.Equal("你好世界", chat.HeaderTitle);
            Assert.Equal("你好世界 — DeepSeek Harness", shell.WindowTitle);
            Assert.Equal("你好世界 — DeepSeek Harness", window.Title);
            Assert.False(chat.Composer.IsRunning);
            Assert.False(chat.IsEmpty);
            Assert.False(chat.Composer.IsHero);

            // 第 2 轮：思考 + 回复
            await chat.SendAsync("第二轮");
            await WaitUntilAsync(() => chat.Nodes.OfType<ReasoningViewModel>().Any(r => r.Text == MockSeed.ScriptReasoning) && !chat.IsRunning);
            Assert.True(chat.Nodes.OfType<ReasoningViewModel>().Single().IsRunning == false);
            Assert.Single(chat.Nodes.OfType<ReasoningViewModel>());

            // 第 3 轮：工具调用
            await chat.SendAsync("第三轮");
            await WaitUntilAsync(() => chat.Nodes.OfType<ToolCallViewModel>().Any(t => t.IsDone && t.Title == MockSeed.ToolReadTitle) && !chat.IsRunning);

            // 第 4 轮：需审批 → 节点顺序：工具 → 审批 → 助手锚点（末尾）
            await chat.SendAsync("第四轮");
            await WaitUntilAsync(() => chat.Nodes.OfType<ApprovalCardViewModel>().Any());
            ApprovalCardViewModel card = chat.Nodes.OfType<ApprovalCardViewModel>().Single();
            ToolCallViewModel commandTool = chat.Nodes.OfType<ToolCallViewModel>().Last();

            int toolIndex = chat.Nodes.IndexOf(commandTool);
            int approvalIndex = chat.Nodes.IndexOf(card);
            int assistantIndex = chat.Nodes.IndexOf(chat.Nodes.OfType<AssistantMessageViewModel>().Last());
            Assert.True(toolIndex < approvalIndex, $"toolIndex={toolIndex} approvalIndex={approvalIndex}");
            Assert.True(approvalIndex < assistantIndex, $"approvalIndex={approvalIndex} assistantIndex={assistantIndex}");
            Assert.IsType<AssistantMessageViewModel>(chat.Nodes[^1]);
            Assert.Equal(MockSeed.ApprovalCommand, card.Command);
            Assert.Equal(ApprovalRisk.Warn, card.Risk);
            Assert.True(card.CanDecide);
            Assert.False(card.IsResolved);
            Assert.StartsWith("拒绝 (", card.DenyLabel, StringComparison.Ordinal);

            // 审批卡几何（视觉树）：圆角 20、1px 边框、边框色 = 当前主题 warn-secondary
            Dispatcher.UIThread.RunJobs();
            Border? cardBorder = window.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Classes.Contains("approval-card"));
            Assert.NotNull(cardBorder);
            Assert.Equal(new CornerRadius(20), cardBorder!.CornerRadius);
            Assert.Equal(new Thickness(1), cardBorder.BorderThickness);
            Assert.Equal(ThemeColor("dsw-alias-state-warn-secondary"), Assert.IsType<SolidColorBrush>(cardBorder.BorderBrush).Color);

            // 拒绝分支
            card.DenyCommand.Execute(null);
            await WaitUntilAsync(() => card.IsResolved && !chat.IsRunning);
            Assert.Equal(ApprovalDecision.Deny, card.Decision);
            Assert.False(card.CanDecide);
            Assert.False(card.IsWarnBanner);
            Assert.True(card.IsErrorBanner);
            Assert.Equal(Copy.ApprovalBannerDenied, card.BannerText);
            Assert.Equal(Copy.StatusDenied, card.StatusNote);
            Assert.Equal(NodeStatus.Error, commandTool.Status);
            Assert.True(chat.Nodes.OfType<AssistantMessageViewModel>().Last().Text == MockSeed.ScriptApprovalDeniedText);
            Assert.False(chat.Composer.IsRunning);
            Assert.Equal(Copy.TipSend, chat.Composer.PrimaryActionTip);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task NewSession_SwitchRestoresSnapshot_DeleteActiveReturnsToHero()
    {
        using ServiceProvider provider = CreateProvider(out _);
        ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();
        await shell.InitializeAsync();
        Dispatcher.UIThread.RunJobs();
        ChatViewModel chat = shell.Chat!;

        // 会话 A：首条消息自动建会话
        await chat.SendAsync("第一条会话消息");
        await WaitUntilAsync(() => chat.Nodes.OfType<AssistantMessageViewModel>().Any(a => a.Text == MockSeed.ScriptTextReply) && !chat.IsRunning);
        string? sessionA = chat.ActiveSessionId;
        Assert.NotNull(sessionA);
        await WaitUntilAsync(() => shell.Sidebar.Sessions.Count == 1);

        // 新建会话 B（仍空 → Hero）
        await shell.NewSessionCommand.ExecuteAsync(null);
        await WaitUntilAsync(() => shell.Sidebar.Sessions.Count == 2 && chat.ActiveSessionId != sessionA && chat.IsEmpty);
        Assert.True(chat.Composer.IsHero);
        Assert.Empty(chat.Nodes);
        Assert.NotNull(chat.ActiveSessionId);
        string sessionB = chat.ActiveSessionId!;

        // 在 B 中发送 → 脚本索引独立（B 首轮也是剧本 0）
        await chat.SendAsync("第二条会话消息");
        await WaitUntilAsync(() => chat.Nodes.OfType<AssistantMessageViewModel>().Any(a => a.Text == MockSeed.ScriptTextReply) && !chat.IsRunning);
        Assert.Single(chat.Nodes.OfType<UserMessageViewModel>());

        // 侧栏时间不早于当前：新建的 B 排在最前
        Assert.Equal(sessionB, shell.Sidebar.Sessions[0].Id);

        // 切回 A：快照恢复 2 个节点
        SessionRowViewModel rowA = shell.Sidebar.Sessions.Single(r => r.Id == sessionA);
        await rowA.SelectCommand.ExecuteAsync(null);
        await WaitUntilAsync(() => chat.ActiveSessionId == sessionA && chat.Nodes.Count == 2);
        Assert.IsType<UserMessageViewModel>(chat.Nodes[0]);
        Assert.IsType<AssistantMessageViewModel>(chat.Nodes[1]);
        Assert.Equal("第一条会话消息", ((UserMessageViewModel)chat.Nodes[0]).Text);
        Assert.True(rowA.IsSelected);
        Assert.Equal("第一条会话消息", shell.WindowTitle.Replace(" — DeepSeek Harness", string.Empty, StringComparison.Ordinal));

        // 删除当前会话 A → 回 Hero，侧栏剩 1 行
        await rowA.DeleteCommand.ExecuteAsync(null);
        await WaitUntilAsync(() => chat.IsEmpty && chat.ActiveSessionId is null && shell.Sidebar.Sessions.Count == 1);
        Assert.True(chat.Composer.IsHero);
        Assert.Equal("DeepSeek Harness", shell.WindowTitle);
        Assert.Equal(sessionB, shell.Sidebar.Sessions[0].Id);
    }

    [AvaloniaFact]
    public async Task SettingsView_ThemeFontModelChanges_ApplyPersistAndReturn()
    {
        Application app = Application.Current!;
        using ServiceProvider provider = CreateProvider(out InMemorySettingsStore store);
        IHarnessBackend backend = provider.GetRequiredService<IHarnessBackend>();
        ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();
        await shell.InitializeAsync();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(ThemeMode.Light, (await backend.GetSettingsAsync()).Theme);

        try
        {
            shell.ShowSettingsCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.IsType<SettingsViewModel>(shell.CurrentView);
            SettingsViewModel settings = shell.Settings!;
            await WaitUntilAsync(() => settings.ModelOptions.Count == 2);
            Assert.True(settings.IsLightSelected);
            Assert.Equal(14, settings.FontSizeValue);
            Assert.EndsWith("settings.json", settings.PersistenceInfo, StringComparison.Ordinal);

            // 主题 → 深色
            await settings.SetThemeCommand.ExecuteAsync(ThemeMode.Dark);
            Assert.Equal(ThemeMode.Dark, settings.Theme);
            Assert.True(settings.IsDarkSelected);
            Assert.False(settings.IsLightSelected);
            Assert.Equal(ThemeVariant.Dark, app.RequestedThemeVariant);
            Assert.Equal(new SettingsDto(ThemeMode.Dark, 14, "deepseek-v3"), store.Saved);
            Assert.Equal(ThemeMode.Dark, (await backend.GetSettingsAsync()).Theme);

            // 字号滑杆 → 18（120ms 防抖后落盘并联动资源）
            settings.FontSizeValue = 18;
            await WaitUntilAsync(() => store.Saved?.ContentFontSize == 18 && settings.ErrorMessage is null);
            Assert.Equal(18, (await backend.GetSettingsAsync()).ContentFontSize);
            Assert.Equal(18.0, Assert.IsType<double>(app.Resources["dsh-content-font-size"]));
            Assert.Equal(28.0, Assert.IsType<double>(app.Resources["dsh-body-line-height"]));
            Assert.Equal(16.0, Assert.IsType<double>(app.Resources["dsh-secondary-font-size"]));
            Assert.Equal("18", settings.FontSizeDisplay);

            // 模型单选 → deepseek-r1
            settings.ModelOptions.Single(o => o.Id == "deepseek-r1").SelectCommand.Execute(null);
            await WaitUntilAsync(() => store.Saved?.ModelId == "deepseek-r1");
            Assert.Equal("deepseek-r1", (await backend.GetSettingsAsync()).ModelId);

            // 返回聊天视图
            settings.CloseCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.IsType<ChatViewModel>(shell.CurrentView);
        }
        finally
        {
            app.RequestedThemeVariant = ThemeVariant.Default;
        }
    }

    [AvaloniaFact]
    public async Task Composer_States_SendAndModelSwitch_FlowThroughToBackend()
    {
        using ServiceProvider provider = CreateProvider(out InMemorySettingsStore store);
        IHarnessBackend backend = provider.GetRequiredService<IHarnessBackend>();
        ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();
        await shell.InitializeAsync();
        Dispatcher.UIThread.RunJobs();
        ChatViewModel chat = shell.Chat!;
        ComposerViewModel composer = chat.Composer;
        await WaitUntilAsync(() => composer.ModelOptions.Count == 2);

        Assert.True(composer.IsHero);
        Assert.Equal(Copy.PlaceholderHero, composer.Placeholder);
        Assert.Equal(52.0, composer.ComposerMinHeight);
        Assert.False(composer.CanSend);
        Assert.False(composer.IsPrimaryEnabled);
        Assert.True(composer.IsPlaceholderVisible);

        composer.Text = "   ";
        Assert.False(composer.CanSend);

        composer.Text = "通过输入卡发送";
        Assert.True(composer.CanSend);
        Assert.True(composer.IsPrimaryEnabled);
        Assert.False(composer.IsPlaceholderVisible);
        Assert.Equal(Copy.TipSend, composer.PrimaryActionTip);

        // 模型菜单：打开 → 选择第二项 → 关闭并持久化
        composer.ToggleMenuCommand.Execute(null);
        Assert.True(composer.IsMenuOpen);
        composer.ModelOptions[1].SelectCommand.Execute(null);
        Assert.False(composer.IsMenuOpen);
        Assert.Equal("deepseek-r1", composer.SelectedModelId);
        Assert.Equal("DeepSeek-V4-Pro", composer.SelectedModelLabel);
        await WaitUntilAsync(() => store.Saved?.ModelId == "deepseek-r1");
        Assert.Equal("deepseek-r1", (await backend.GetSettingsAsync()).ModelId);

        // 主按钮发送（运行中切换为停止提示）
        await composer.PrimaryActionCommand.ExecuteAsync(null);
        await WaitUntilAsync(() => chat.IsRunning);
        Assert.True(composer.IsRunning);
        Assert.Equal(Copy.TipStop, composer.PrimaryActionTip);
        await WaitUntilAsync(() => !chat.IsRunning && chat.Nodes.OfType<AssistantMessageViewModel>().Any(a => a.Text == MockSeed.ScriptTextReply));
        Assert.False(composer.IsRunning);
        Assert.Equal(Copy.TipSend, composer.PrimaryActionTip);
        Assert.Equal(string.Empty, composer.Text);
        Assert.Single(chat.Nodes.OfType<UserMessageViewModel>(), u => u.Text == "通过输入卡发送");
    }

    [AvaloniaFact]
    public async Task MainWindow_Geometry_AndCoreComponentRadii()
    {
        using ServiceProvider provider = CreateProvider(out _);
        ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();
        await shell.InitializeAsync();
        Dispatcher.UIThread.RunJobs();
        ChatViewModel chat = shell.Chat!;

        var window = new MainWindow { DataContext = shell };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            Assert.Equal(1440, window.Width);
            Assert.Equal(900, window.Height);
            Assert.Equal(960, window.MinWidth);
            Assert.Equal(640, window.MinHeight);
            Assert.Equal("DeepSeek Harness", window.Title);

            shell.OnWindowWidthChanged(1440);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(LayoutTier.Wide, shell.Tier);
            Assert.Equal(280, shell.SidebarWidth);
            Assert.True(shell.IsSidebarInFlow);

            // 侧栏列宽 280（视觉树中存在 280 宽的侧栏 Border）
            IEnumerable<Border> borders = window.GetVisualDescendants().OfType<Border>();
            Assert.Contains(borders, b => Math.Abs(b.Width - 280) < 0.5);

            // 输入卡：圆角 28（Hero 态与 docked 态共用 input-card）
            Border? inputCard = borders.FirstOrDefault(b => b.Classes.Contains("input-card"));
            Assert.NotNull(inputCard);
            Assert.Equal(new CornerRadius(28), inputCard!.CornerRadius);

            // 统一页头：高 44（与轨迹页统计栏对齐，消除对话态双重页头）、0.5px 底分隔线
            Assert.Contains(borders, b => Math.Abs(b.Height - 44) < 0.5 && Math.Abs(b.BorderThickness.Bottom - 0.5) < 0.01);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task ThemeSwitch_LiveReskinsRealizedWindow_AndKeyBindingsAreRegistered()
    {
        Application app = Application.Current!;
        using ServiceProvider provider = CreateProvider(out _);
        ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();
        await shell.InitializeAsync();
        Dispatcher.UIThread.RunJobs();

        var window = new MainWindow { DataContext = shell };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            // D22：Ctrl/Meta+N（新建会话）×2 + Ctrl/Meta+, （设置）×2
            Assert.Equal(4, window.KeyBindings.Count);

            var background = Assert.IsType<SolidColorBrush>(window.Background);
            Assert.Equal(Color.Parse("#FFFFFF"), background.Color);

            app.RequestedThemeVariant = ThemeVariant.Dark;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Color.Parse("#151517"), Assert.IsType<SolidColorBrush>(window.Background).Color);

            app.RequestedThemeVariant = ThemeVariant.Light;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Color.Parse("#FFFFFF"), Assert.IsType<SolidColorBrush>(window.Background).Color);
        }
        finally
        {
            app.RequestedThemeVariant = ThemeVariant.Default;
            window.Close();
        }
    }

    private static Color ThemeColor(string key)
    {
        Application app = Application.Current!;
        Assert.True(app.TryFindResource(key, app.ActualThemeVariant, out object? value), $"缺少资源：{key}");
        return Assert.IsType<SolidColorBrush>(value).Color;
    }
}
