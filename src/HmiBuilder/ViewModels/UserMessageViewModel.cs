using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HmiBuilder.Core.Models;
using HmiBuilder.Services;

namespace HmiBuilder.ViewModels;

/// <summary>用户消息气泡：右对齐，最大宽 = min(0.702×列宽, 82% 列宽)；下方元信息行含时间与复制反馈。</summary>
public partial class UserMessageViewModel : ChatNodeViewModel
{
    private readonly Func<string, Task>? _copy;
    private int _copyResetVersion;

    /// <summary>气泡文本（预换行）。</summary>
    [ObservableProperty]
    private string _text = string.Empty;

    /// <summary>复制成功反馈（约 1.5s 自动复位）。</summary>
    [ObservableProperty]
    private bool _isCopied;

    /// <summary>气泡最大宽（随列宽变化）。</summary>
    public double BubbleMaxWidth => Math.Min(0.702 * ContainerWidth, 0.82 * ContainerWidth);

    /// <summary>构造。</summary>
    public UserMessageViewModel(string id, DateTimeOffset createdAt, Func<string, Task>? copy = null)
        : base(id, NodeKind.Text, createdAt, new Thickness(0, 12, 0, 0))
    {
        _copy = copy;
    }

    /// <inheritdoc />
    protected override void OnContainerWidthChanged(double width)
    {
        OnPropertyChanged(nameof(BubbleMaxWidth));
    }

    /// <summary>复制消息文本；成功后显示「已复制」，1.5s 后自动复位。</summary>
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
