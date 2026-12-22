using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using HmiBuilder.ViewModels;

namespace HmiBuilder.Views;

/// <summary>
/// 输入卡 code-behind：仅处理 Enter 发送 / Shift+Enter 换行（隧道阶段拦截，避免 TextBox 先插入换行）。
/// </summary>
public partial class ComposerView : UserControl
{
    /// <summary>构造。</summary>
    public ComposerView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            return;
        }

        if (DataContext is ComposerViewModel composer && composer.PrimaryActionCommand.CanExecute(null))
        {
            e.Handled = true;
            composer.PrimaryActionCommand.Execute(null);
        }
    }
}
