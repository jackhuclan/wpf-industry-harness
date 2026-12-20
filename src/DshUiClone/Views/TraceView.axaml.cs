using Avalonia;
using Avalonia.Controls;
using DshUiClone.ViewModels;

namespace DshUiClone.Views;

/// <summary>
/// 轨迹视图 code-behind：仅尺寸测量（列宽下发），无业务逻辑。
/// 与 ChatView 一致——进入可视树与尺寸变化时把视口宽度下发给 VM 计算列宽与占比条。
/// </summary>
public partial class TraceView : UserControl
{
    /// <summary>构造。</summary>
    public TraceView()
    {
        InitializeComponent();
        SizeChanged += OnSizeChanged;
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (DataContext is TraceViewModel vm && Bounds.Width > 0)
        {
            vm.SetColumnWidth(Bounds.Width);
        }
    }

    private void OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (DataContext is TraceViewModel vm && e.NewSize.Width > 0)
        {
            vm.SetColumnWidth(e.NewSize.Width);
        }
    }
}
