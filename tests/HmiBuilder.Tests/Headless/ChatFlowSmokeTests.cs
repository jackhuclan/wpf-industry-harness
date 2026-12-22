using System.Diagnostics;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HmiBuilder.Core.Mock;
using HmiBuilder.Core.Models;
using HmiBuilder.Tests.Support;
using HmiBuilder.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HmiBuilder.Tests.Headless;

/// <summary>Headless 聊天流冒烟：新建 → 发送 → 流式节点 → 4 剧本 → 审批允许 → 停止生成。</summary>
public class ChatFlowSmokeTests
{
    private static ServiceProvider CreateProvider()
    {
        return Bootstrapper.Build(
            time: TimeProvider.System,
            options: new ScriptedBackendOptions { ChunkDelayMs = 1 },
            store: new InMemorySettingsStore(),
            clipboard: new NoopClipboardService());
    }

    [AvaloniaFact]
    public async Task Send_StreamsReply_Then_Approval_Allow_Works()
    {
        using ServiceProvider provider = CreateProvider();
        ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();
        await shell.InitializeAsync();
        Dispatcher.UIThread.RunJobs();
        ChatViewModel chat = shell.Chat!;

        // 第 1 轮：文本回复
        await chat.SendAsync("你好");
        await WaitUntilAsync(() => chat.Nodes.OfType<AssistantMessageViewModel>().Any(a => a.Text.Length > 0), 8000);
        await WaitUntilAsync(() => !chat.IsRunning && !chat.IsSending, 8000);

        Assert.Contains(chat.Nodes, n => n is UserMessageViewModel { Text: "你好" });
        AssistantMessageViewModel first = chat.Nodes.OfType<AssistantMessageViewModel>().Single();
        Assert.Equal(MockSeed.ScriptTextReply, first.Text);
        Assert.True(first.IsLatest);
        Assert.False(chat.IsEmpty);
        Assert.NotNull(chat.ActiveSessionId);
        Assert.False(chat.Composer.IsRunning);
        Assert.Equal(string.Empty, chat.Composer.Text);

        // 第 2 轮：思考 + 回复
        await chat.SendAsync("第二轮");
        await WaitUntilAsync(() => chat.Nodes.OfType<ReasoningViewModel>().Any() && !chat.IsRunning, 8000);
        Assert.Equal(MockSeed.ScriptReasoning, chat.Nodes.OfType<ReasoningViewModel>().Single().Text);

        // 第 3 轮：工具调用
        await chat.SendAsync("第三轮");
        await WaitUntilAsync(() => chat.Nodes.OfType<ToolCallViewModel>().Any(t => t.IsDone) && !chat.IsRunning, 8000);
        Assert.Equal(NodeStatus.Done, chat.Nodes.OfType<ToolCallViewModel>().Single().Status);

        // 第 4 轮：需审批 → 允许
        await chat.SendAsync("第四轮");
        await WaitUntilAsync(() => chat.Nodes.OfType<ApprovalCardViewModel>().Any(), 8000);
        ApprovalCardViewModel card = chat.Nodes.OfType<ApprovalCardViewModel>().Single();
        Assert.True(card.CanDecide);
        Assert.False(card.IsResolved);
        Assert.StartsWith("拒绝 (", card.DenyLabel, StringComparison.Ordinal);

        card.AllowCommand.Execute(null);
        await WaitUntilAsync(() => card.IsResolved && !chat.IsRunning, 8000);

        Assert.Equal(ApprovalDecision.Allow, card.Decision);
        Assert.False(card.CanDecide);
        Assert.Equal("已允许", card.StatusNote);
        Assert.Contains(chat.Nodes.OfType<AssistantMessageViewModel>(), a => a.Text == MockSeed.ScriptApprovalAllowedText);
    }

    [AvaloniaFact]
    public async Task Stop_MarksInterrupted_And_KeepsPartialText()
    {
        using ServiceProvider provider = CreateProvider();
        ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();
        await shell.InitializeAsync();
        Dispatcher.UIThread.RunJobs();
        ChatViewModel chat = shell.Chat!;

        await chat.SendAsync("请开始一条长回复");
        await WaitUntilAsync(() => chat.Nodes.OfType<AssistantMessageViewModel>().Any(a => a.Text.Length > 0), 8000);
        Assert.True(chat.IsRunning);

        await chat.StopAsync();
        await WaitUntilAsync(() => !chat.IsRunning, 8000);

        AssistantMessageViewModel assistant = chat.Nodes.OfType<AssistantMessageViewModel>().Single();
        Assert.True(assistant.IsInterrupted);
        Assert.False(string.IsNullOrEmpty(assistant.Text));
        Assert.NotEqual(MockSeed.ScriptTextReply, assistant.Text);
        Assert.False(chat.Composer.IsRunning);
    }

    [AvaloniaFact]
    public async Task ErrorText_AddsErrorRow_And_ClearsRunning()
    {
        using ServiceProvider provider = CreateProvider();
        ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();
        await shell.InitializeAsync();
        Dispatcher.UIThread.RunJobs();
        ChatViewModel chat = shell.Chat!;

        await chat.SendAsync("/error 演示");
        await WaitUntilAsync(() => chat.Nodes.OfType<ErrorRowViewModel>().Any() && !chat.IsRunning, 8000);

        ErrorRowViewModel row = chat.Nodes.OfType<ErrorRowViewModel>().Single();
        Assert.Equal(MockSeed.ErrorTitle, row.Title);
        Assert.Equal(MockSeed.ErrorCode, row.Code);
        Assert.Equal(MockSeed.ErrorMessage, row.Message);
    }

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs)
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
}
