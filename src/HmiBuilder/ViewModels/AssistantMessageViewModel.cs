using System.Globalization;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HmiBuilder.Core.Models;
using HmiBuilder.Services;

namespace HmiBuilder.ViewModels;

/// <summary>
/// 助手正文节点：流式追加文本；完成后显示状态行（用时）、底栏（复制/赞/踩/分享/用量/时间）；
/// 停止时显示「已中断」标记。
/// </summary>
public partial class AssistantMessageViewModel : ChatNodeViewModel
{
    private readonly Func<string, Task>? _copy;
    private readonly Func<Task>? _retry;
    private int _copyResetVersion;

    /// <summary>正文（累计 Markdown 文本）。</summary>
    [ObservableProperty]
    private string _text = string.Empty;

    /// <summary>是否仍在流式追加。</summary>
    [ObservableProperty]
    private bool _isStreaming;

    /// <summary>是否最新助手消息（历史兼容标记；底栏始终随完成态展示）。</summary>
    [ObservableProperty]
    private bool _isLatest;

    /// <summary>是否因停止生成而中断（尾部显示「已中断」标记）。</summary>
    [ObservableProperty]
    private bool _isInterrupted;

    /// <summary>状态行文案（「已完成，用时 1 秒」/「已停止，用时 2 秒」/「执行失败」；运行中为空）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string _statusText = string.Empty;

    /// <summary>用量文本（「用量 18.1K tok」）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUsage))]
    private string? _usageText;

    /// <summary>用量 tooltip（「输入 9 · 输出 1 tok」）。</summary>
    [ObservableProperty]
    private string? _usageDetailTip;

    /// <summary>复制成功反馈（约 1.5s 自动复位）。</summary>
    [ObservableProperty]
    private bool _isCopied;

    /// <summary>点赞选中。</summary>
    [ObservableProperty]
    private bool _isLiked;

    /// <summary>点踩选中。</summary>
    [ObservableProperty]
    private bool _isDisliked;

    /// <summary>是否显示状态行 / 底栏（完成后）。</summary>
    public bool HasStatus => !string.IsNullOrEmpty(StatusText);

    /// <summary>是否显示用量。</summary>
    public bool HasUsage => !string.IsNullOrEmpty(UsageText);

    /// <summary>构造。</summary>
    public AssistantMessageViewModel(string id, DateTimeOffset createdAt, Func<string, Task>? copy = null, Func<Task>? retry = null)
        : base(id, NodeKind.Text, createdAt, new Thickness(0, 12, 0, 12))
    {
        _copy = copy;
        _retry = retry;
    }

    /// <summary>
    /// 轮次结束：写状态行（Done / Stopped / Error）与用量文本；由 ChatViewModel.FinishTurn 调用。
    /// </summary>
    public void ApplyCompletion(TurnEndStatus status, int? durationMs, TokenUsageDto? usage)
    {
        switch (status)
        {
            case TurnEndStatus.Done:
                StatusText = durationMs is { } doneMs
                    ? string.Format(CultureInfo.InvariantCulture, Copy.CompletedStatusFormat, ToSeconds(doneMs))
                    : Copy.CompletedStatus;
                break;
            case TurnEndStatus.Stopped:
                StatusText = durationMs is { } stopMs
                    ? string.Format(CultureInfo.InvariantCulture, Copy.StoppedStatusFormat, ToSeconds(stopMs))
                    : Copy.StoppedStatus;
                break;
            default:
                StatusText = Copy.ErrorStatus;
                break;
        }

        if (usage is not null)
        {
            UsageText = string.Format(CultureInfo.InvariantCulture, Copy.UsageFormat, FormatCount(usage.TotalTokens));
            UsageDetailTip = string.Format(CultureInfo.InvariantCulture, Copy.UsageTipFormat, usage.InputTokens, usage.OutputTokens);
        }
    }

    /// <summary>由会话快照恢复完成态（切会话 / 刷新）：状态行、耗时与用量。</summary>
    public void ApplySnapshotState(ChatNodeDto node)
    {
        IsStreaming = node.Status == NodeStatus.Running;
        if (node.Status is { } status && status != NodeStatus.Running)
        {
            TurnEndStatus end = status == NodeStatus.Error ? TurnEndStatus.Error : TurnEndStatus.Done;
            ApplyCompletion(end, node.DurationMs, node.Usage);
        }
    }

    /// <summary>复制正文；成功后显示「已复制」，1.5s 后自动复位。</summary>
    [RelayCommand]
    private async Task CopyAsync()
    {
        try
        {
            if (_copy is not null)
            {
                await _copy(Text);
            }
        }
        catch (Exception)
        {
            return;
        }

        IsCopied = true;
        int version = ++_copyResetVersion;
        _ = ResetCopiedAsync(version);
    }

    /// <summary>点赞 / 取消点赞（与点踩互斥）。</summary>
    [RelayCommand]
    private void ToggleLike()
    {
        if (IsLiked)
        {
            IsLiked = false;
            return;
        }

        IsLiked = true;
        IsDisliked = false;
    }

    /// <summary>点踩 / 取消点踩（与点赞互斥）。</summary>
    [RelayCommand]
    private void ToggleDislike()
    {
        if (IsDisliked)
        {
            IsDisliked = false;
            return;
        }

        IsDisliked = true;
        IsLiked = false;
    }

    /// <summary>重试（用最近一条用户消息重发；保留命令兼容旧测试）。</summary>
    [RelayCommand]
    private async Task RetryAsync()
    {
        if (_retry is not null)
        {
            await _retry();
        }
    }

    /// <summary>用量数字格式化：≥1000 → 18.1K；否则整数。</summary>
    public static string FormatCount(int count)
    {
        if (count < 0)
        {
            count = 0;
        }

        return count >= 1000
            ? (count / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + "K"
            : count.ToString(CultureInfo.InvariantCulture);
    }

    private static int ToSeconds(int milliseconds)
    {
        return Math.Max(1, (int)Math.Ceiling(milliseconds / 1000.0));
    }

    private async Task ResetCopiedAsync(int version)
    {
        await Task.Delay(1500);
        await OnUiAsync(() =>
        {
            if (version == _copyResetVersion)
            {
                IsCopied = false;
            }
        });
    }
}
