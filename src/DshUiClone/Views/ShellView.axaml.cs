using Avalonia.Controls;
using Avalonia.Input;
using DshUiClone.ViewModels;

namespace DshUiClone.Views;

/// <summary>壳视图 code-behind：仅处理遮罩点击关闭抽屉（无业务逻辑）。</summary>
public partial class ShellView : UserControl
{
    /// <summary>构造。</summary>
    public ShellView()
    {
        InitializeComponent();
    }

    private void OnMaskPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is ShellViewModel shell)
        {
            shell.IsDrawerOpen = false;
        }
    }
}
