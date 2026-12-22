using Avalonia.Controls;

namespace HmiBuilder.Host;

/// <summary>
/// 宿主主窗口：阶段 4 工业主题（浅色专业风，深色可切换）。
/// 界面在 MainWindow.axaml 中，用主题 tokens（{DynamicResource hmi-*}）构建。
/// </summary>
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }
}
