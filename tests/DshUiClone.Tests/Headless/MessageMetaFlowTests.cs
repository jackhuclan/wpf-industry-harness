using System.Text.RegularExpressions;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using DshUiClone.Core.Mock;
using DshUiClone.Core.Models;
using DshUiClone.Services;
using DshUiClone.Tests.Support;
using DshUiClone.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DshUiClone.Tests.Headless;

/// <summary>
/// 对话区元信息回归：消息时间 HH:mm、完成状态行（用时）、真实/估算用量、用户与助手复制反馈、
/// 赞踩互斥切换、切会话快照恢复（状态行 + 用量）。
/// </summary>
public class MessageMetaFlowTests
{
    private const string TimePattern = @"^\d{2}:\d{2}$";
    private const string UsagePattern = @"^用量 \d+(\.\d)?K? tok$";
    private const string UsageTipPattern = @"^输入 \d+ · 输出 \d+ tok$";

    private static ServiceProvider CreateProvider()
    {
        return Bootstrapper.Build(
            time: TimeProvider.System,
            options: new ScriptedBackendOptions { ChunkDelayMs = 1 },
            store: new InMemorySettingsStore(),
            clipboard: new NoopClipboardService());
    }

    [Fact]
    public void ApplyCompletion_FormatsDoneStoppedError_AndUsageK()
    {
        var done = new AssistantMessageViewModel("n_1", DateTimeOffset.Now);
        done.ApplyCompletion(TurnEndStatus.Done, 1234, new TokenUsageDto(9, 1, 10));
        Assert.Equal("已完成，用时 2 秒", done.StatusText);
        Assert.True(done.HasStatus);
        Assert.Equal("用量 10 tok", done.UsageText);
        Assert.Equal("输入 9 · 输出 1 tok", done.UsageDetailTip);
        Assert.True(done.HasUsage);

        done.ApplyCompletion(TurnEndStatus.Done, 180, new TokenUsageDto(15000, 3100, 18100));
        Assert.Equal("已完成，用时 1 秒", done.StatusText);
        Assert.Equal("用量 18.1K tok", done.UsageText);
        Assert.Equal("输入 15000 · 输出 3100 tok", done.UsageDetailTip);

        done.ApplyCompletion(TurnEndStatus.Stopped, 2500, null);
        Assert.Equal("已停止，用时 3 秒", done.StatusText);

        done.ApplyCompletion(TurnEndStatus.Error, 500, null);
        Assert.Equal("执行失败", done.StatusText);
        Assert.Equal("执行失败", Copy.ErrorStatus);
    }

    [AvaloniaFact]
    public async Task AssistantAndUserMeta_CopyFeedback_LikeDislike_AndSnapshotRestore()
    {
        using ServiceProvider provider = CreateProvider();
        ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();
        await shell.InitializeAsync();
        Dispatcher.UIThread.RunJobs();
        ChatViewModel chat = shell.Chat!;

        await chat.SendAsync("你好");
        await WaitUntilAsync(() => chat.Nodes.OfType<AssistantMessageViewModel>().Any(a => a.HasStatus) && !chat.IsRunning, 8000);

        UserMessageViewModel user = chat.Nodes.OfType<UserMessageViewModel>().Single();
        AssistantMessageViewModel assistant = chat.Nodes.OfType<AssistantMessageViewModel>().Last();
        string sessionId = chat.ActiveSessionId!;

        // 用户元信息
        Assert.Matches(TimePattern, user.TimeText);
        Assert.False(user.IsCopied);

        // 助手状态行 / 用量 / 时间
        Assert.True(assistant.HasStatus);
        Assert.Matches(@"^已完成，用时 \d+ 秒$", assistant.StatusText);
        Assert.True(assistant.HasUsage);
        Assert.Matches(UsagePattern, assistant.UsageText!);
        Assert.Matches(UsageTipPattern, assistant.UsageDetailTip!);
        Assert.Matches(TimePattern, assistant.TimeText);
        Assert.True(assistant.IsLatest);

        // 复制反馈
        await user.CopyCommand.ExecuteAsync(null);
        Assert.True(user.IsCopied);
        await assistant.CopyCommand.ExecuteAsync(null);
        Assert.True(assistant.IsCopied);

        // 赞 / 踩互斥
        assistant.ToggleLikeCommand.Execute(null);
        Assert.True(assistant.IsLiked);
        Assert.False(assistant.IsDisliked);
        assistant.ToggleDislikeCommand.Execute(null);
        Assert.False(assistant.IsLiked);
        Assert.True(assistant.IsDisliked);
        assistant.ToggleDislikeCommand.Execute(null);
        Assert.False(assistant.IsDisliked);
        assistant.ToggleLikeCommand.Execute(null);
        assistant.ToggleLikeCommand.Execute(null);
        Assert.False(assistant.IsLiked);
        Assert.False(assistant.IsDisliked);

        // 切到空白 Hero 再切回：快照恢复状态行与用量
        await chat.SelectSessionAsync(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(chat.IsEmpty);
        Assert.Empty(chat.Nodes);

        await chat.SelectSessionAsync(sessionId);
        Dispatcher.UIThread.RunJobs();
        Assert.False(chat.IsEmpty);
        AssistantMessageViewModel restored = chat.Nodes.OfType<AssistantMessageViewModel>().Single();
        Assert.True(restored.HasStatus);
        Assert.Matches(@"^已完成，用时 \d+ 秒$", restored.StatusText);
        Assert.True(restored.HasUsage);
        Assert.Matches(UsagePattern, restored.UsageText!);
        Assert.Equal(assistant.UsageText, restored.UsageText);
        Assert.Matches(TimePattern, restored.TimeText);
    }

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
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
