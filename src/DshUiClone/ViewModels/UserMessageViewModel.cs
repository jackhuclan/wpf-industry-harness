using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using DshUiClone.Core.Models;

namespace DshUiClone.ViewModels;

/// <summary>用户消息气泡：右对齐，最大宽 = min(0.702×列宽, 82% 列宽)。</summary>
public partial class UserMessageViewModel : ChatNodeViewModel
{
    /// <summary>气泡文本（预换行）。</summary>
    [ObservableProperty]
    private string _text = string.Empty;

    /// <summary>气泡最大宽（随列宽变化）。</summary>
    public double BubbleMaxWidth => Math.Min(0.702 * ContainerWidth, 0.82 * ContainerWidth);

    /// <summary>构造。</summary>
    public UserMessageViewModel(string id, DateTimeOffset createdAt)
        : base(id, NodeKind.Text, createdAt, new Thickness(0, 12, 0, 0))
    {
    }

    /// <inheritdoc />
    protected override void OnContainerWidthChanged(double width)
    {
        OnPropertyChanged(nameof(BubbleMaxWidth));
    }
}
