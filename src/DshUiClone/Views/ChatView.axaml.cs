using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using DshUiClone.ViewModels;

namespace DshUiClone.Views;

/// <summary>
/// 聊天视图 code-behind：仅尺寸测量（列宽下发）与滚动跟随（阈值 48px，Background 优先级滚动到底）。
/// </summary>
public partial class ChatView : UserControl
{
    private readonly ScrollViewer? _scroll;
    private bool _follow = true;

    /// <summary>构造。</summary>
    public ChatView()
    {
        InitializeComponent();
        _scroll = this.FindControl<ScrollViewer>("StreamScroll");
        SizeChanged += OnSizeChanged;
        if (_scroll is not null)
        {
            _scroll.ScrollChanged += OnScrollChanged;
        }
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (DataContext is ChatViewModel vm && Bounds.Width > 0)
        {
            vm.SetColumnWidth(Bounds.Width);
        }
    }

    private void OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (DataContext is ChatViewModel vm && e.NewSize.Width > 0)
        {
            vm.SetColumnWidth(e.NewSize.Width);
        }
    }

    private void OnScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (_scroll is null)
        {
            return;
        }

        if (e.ExtentDelta.Y != 0 || e.ViewportDelta.Y != 0)
        {
            if (_follow)
            {
                Dispatcher.UIThread.Post(() => _scroll.ScrollToEnd(), DispatcherPriority.Background);
            }
        }

        if (e.OffsetDelta.Y != 0 || e.ExtentDelta.Y != 0)
        {
            _follow = _scroll.Offset.Y + _scroll.Viewport.Height >= _scroll.Extent.Height - 48;
        }
    }
}
