using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DshUiClone.Core.Models;

namespace DshUiClone.ViewModels;

/// <summary>助手正文节点：流式追加文本；最新一条恒显操作行，停止时显示「已中断」标记。</summary>
public partial class AssistantMessageViewModel : ChatNodeViewModel
{
    private readonly Func<string, Task>? _copy;
    private readonly Func<Task>? _retry;

    /// <summary>正文（累计 Markdown 文本）。</summary>
    [ObservableProperty]
    private string _text = string.Empty;

    /// <summary>是否仍在流式追加。</summary>
    [ObservableProperty]
    private bool _isStreaming;

    /// <summary>是否最新助手消息（操作行常显）。</summary>
    [ObservableProperty]
    private bool _isLatest;

    /// <summary>是否因停止生成而中断（尾部显示「已中断」标记）。</summary>
    [ObservableProperty]
    private bool _isInterrupted;

    /// <summary>构造。</summary>
    public AssistantMessageViewModel(string id, DateTimeOffset createdAt, Func<string, Task>? copy = null, Func<Task>? retry = null)
        : base(id, NodeKind.Text, createdAt, new Thickness(0, 12, 0, 12))
    {
        _copy = copy;
        _retry = retry;
    }

    /// <summary>复制正文。</summary>
    [RelayCommand]
    private async Task CopyAsync()
    {
        if (_copy is not null)
        {
            await _copy(Text);
        }
    }

    /// <summary>重试（用最近一条用户消息重发）。</summary>
    [RelayCommand]
    private async Task RetryAsync()
    {
        if (_retry is not null)
        {
            await _retry();
        }
    }
}
