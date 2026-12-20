using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DshUiClone.Core.Mock;
using DshUiClone.Services;
using DshUiClone.Tests.Support;
using DshUiClone.ViewModels;
using DshUiClone.Views;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DshUiClone.Tests.Headless;

/// <summary>
/// 轨迹页冒烟：路由切换、空态、会话节点的轮次分组与统计、搜索过滤、展开/复制、响应式列宽。
/// </summary>
public class TraceViewTests
{
    private static ServiceProvider CreateProvider()
    {
        return Bootstrapper.Build(
            time: TimeProvider.System,
            options: new ScriptedBackendOptions { ChunkDelayMs = 1 },
            store: new InMemorySettingsStore(),
            clipboard: new NoopClipboardService());
    }

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 8000)
    {
        var sw = Stopwatch.StartNew();
        while (!condition())
        {
            Dispatcher.UIThread.RunJobs();
            if (sw.ElapsedMilliseconds > timeoutMs)
            {
                throw new TimeoutException($"条件在 {timeoutMs}ms 内未满足");
            }

            await Task.Delay(10);
        }

        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public async Task Trace_EmptyState_ThenLoadsTurnsStatsAndFilter()
    {
        using ServiceProvider provider = CreateProvider();
        ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();
        await shell.InitializeAsync();
        Dispatcher.UIThread.RunJobs();

        TraceViewModel trace = provider.GetRequiredService<TraceViewModel>();
        Assert.Same(trace, shell.Trace);

        // 空态：无会话 → 无轮次
        await shell.ShowTraceCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        Assert.IsType<TraceViewModel>(shell.CurrentView);
        Assert.True(shell.IsTraceActive);
        Assert.False(shell.IsChatActive);
        Assert.True(trace.IsEmpty);
        Assert.Empty(trace.Turns);
        Assert.Equal(0, trace.TurnCount);

        // 造一轮文本对话
        ChatViewModel chat = shell.Chat!;
        await chat.SendAsync("你好");
        await WaitUntilAsync(() => chat.Nodes.OfType<AssistantMessageViewModel>().Any(a => a.Text == MockSeed.ScriptTextReply) && !chat.IsRunning);

        // 回到对话再切轨迹 → 触发刷新
        shell.ShowChatCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.IsType<ChatViewModel>(shell.CurrentView);
        await shell.ShowTraceCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        await WaitUntilAsync(() => !trace.IsEmpty && trace.TurnCount == 1);

        Assert.Equal("你好", trace.SessionTitle);
        Assert.False(trace.IsEmpty);
        var turn = Assert.Single(trace.Turns);
        Assert.Equal("第 0 轮", turn.Title);

        // 请求侧：系统 + 用户 + 2 条上下文；响应侧：助手正文
        Assert.Contains(turn.Entries, e => e.IsSystem && e.Text == Copy.SystemPromptInitial);
        Assert.Contains(turn.Entries, e => e.IsUser && e.Text == "你好");
        Assert.Equal(2, turn.Entries.Count(e => e.IsContext));
        Assert.Contains(turn.Entries, e => e.IsAssistant);
        Assert.Equal(1, trace.TurnCount);
        Assert.Equal(0, trace.ToolCallCount);
        Assert.Equal(1.0, trace.OutputShare, 3);
        Assert.Equal(0.0, trace.ToolShare, 3);

        // 搜索：命中「你好」→ 仅保留匹配条目
        trace.SearchText = "你好";
        Dispatcher.UIThread.RunJobs();
        var filtered = Assert.Single(trace.Turns);
        Assert.NotEmpty(filtered.Entries);
        Assert.All(filtered.Entries, e => Assert.Contains("你好", e.Text, StringComparison.OrdinalIgnoreCase));

        // 清空搜索恢复
        trace.ClearSearchCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(string.Empty, trace.SearchText);
        Assert.Single(trace.Turns);

        // 展开 / 折叠
        TraceEntryViewModel assistant = trace.Turns[0].Entries.First(e => e.IsAssistant);
        Assert.False(assistant.IsExpanded);
        Assert.Equal(Copy.TraceExpand, assistant.ToggleLabel);
        assistant.ToggleCommand.Execute(null);
        Assert.True(assistant.IsExpanded);
        Assert.Equal(Copy.TraceCollapse, assistant.ToggleLabel);

        // 响应式列宽 + 占比条联动
        trace.SetColumnWidth(1160);
        Assert.Equal(Math.Min(Math.Clamp(1160 * 0.9, 600, 1120), 1160 - 48), trace.ContentWidth, 3);
        Assert.Equal(trace.ContentWidth * trace.OutputShare, trace.OutputBarWidth, 3);
        Assert.Equal(trace.ContentWidth * trace.ToolShare, trace.ToolBarWidth, 3);
        Assert.All(trace.Turns, t => Assert.Equal(trace.ContentWidth, t.ContainerWidth, 3));

        // 复制命令可调（NoopClipboard 静默）
        await assistant.CopyCommand.ExecuteAsync(null);
    }

    [AvaloniaFact]
    public async Task Trace_MultipleTurns_AndToolCall_GroupCorrectly()
    {
        using ServiceProvider provider = CreateProvider();
        ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();
        await shell.InitializeAsync();
        Dispatcher.UIThread.RunJobs();

        ChatViewModel chat = shell.Chat!;
        await chat.SendAsync("第一轮");
        await WaitUntilAsync(() => chat.Nodes.OfType<AssistantMessageViewModel>().Any(a => a.Text == MockSeed.ScriptTextReply) && !chat.IsRunning);
        await chat.SendAsync("第二轮");
        await WaitUntilAsync(() => chat.Nodes.OfType<ReasoningViewModel>().Any(r => r.Text == MockSeed.ScriptReasoning) && !chat.IsRunning);
        await chat.SendAsync("第三轮");
        await WaitUntilAsync(() => chat.Nodes.OfType<ToolCallViewModel>().Any(t => t.IsDone && t.Title == MockSeed.ToolReadTitle) && !chat.IsRunning);

        TraceViewModel trace = provider.GetRequiredService<TraceViewModel>();
        await trace.RefreshAsync();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(3, trace.TurnCount);
        Assert.Equal(3, trace.Turns.Count);
        Assert.Equal("第 0 轮", trace.Turns[0].Title);
        Assert.Equal("第 1 轮", trace.Turns[1].Title);
        Assert.Equal("第 2 轮", trace.Turns[2].Title);

        // 仅首个用户轮次注入系统提示词
        Assert.Equal(1, trace.Turns.Sum(t => t.Entries.Count(e => e.IsSystem)));
        // 第 2 轮含工具调用
        Assert.Contains(trace.Turns[2].Entries, e => e.IsTool);
        Assert.Equal(1, trace.ToolCallCount);
        Assert.True(trace.ToolShare > 0);
        Assert.Equal(1.0, trace.OutputShare + trace.ToolShare, 3);
    }

    [AvaloniaFact]
    public async Task Trace_Routing_TabSwitches_AndWindowTitle()
    {
        using ServiceProvider provider = CreateProvider();
        ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();
        await shell.InitializeAsync();
        Dispatcher.UIThread.RunJobs();

        Assert.True(shell.IsChatActive);
        Assert.False(shell.IsTraceActive);
        Assert.True(shell.IsConversationView);
        Assert.Equal("DeepSeek Harness", shell.WindowTitle);

        var window = new MainWindow { DataContext = shell };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            await shell.ShowTraceCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();
            Assert.IsType<TraceViewModel>(shell.CurrentView);
            Assert.True(shell.IsTraceActive);
            Assert.False(shell.IsChatActive);
            Assert.Equal("轨迹 — DeepSeek Harness", shell.WindowTitle);

            // 视觉树中轨迹视图已实例化
            Assert.Contains(window.GetVisualDescendants(), v => v is TraceView);

            shell.ShowSettingsCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(shell.IsConversationView);

            shell.ShowChatCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.IsType<ChatViewModel>(shell.CurrentView);
            Assert.True(shell.IsConversationView);
        }
        finally
        {
            window.Close();
        }
    }
}
