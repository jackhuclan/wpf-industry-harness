using Avalonia.Controls;
using HmiBuilder.ViewModels;

namespace HmiBuilder;

/// <summary>主窗口：仅把尺寸变化转给 ShellViewModel 计算响应式档位（无业务分支）。</summary>
public partial class MainWindow : Window
{
    /// <summary>构造。</summary>
    public MainWindow()
    {
        InitializeComponent();
        SizeChanged += OnSizeChanged;
    }

    /// <inheritdoc />
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        NotifyWidth(Bounds.Width);
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        NotifyWidth(Bounds.Width);
    }

    private void OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        NotifyWidth(e.NewSize.Width);
    }

    private void NotifyWidth(double width)
    {
        if (width > 0 && DataContext is ShellViewModel shell)
        {
            shell.OnWindowWidthChanged(width);
        }
    }
}
