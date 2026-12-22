using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace DshUiClone.Host;

/// <summary>宿主最小占位窗口（阶段 1 仅验证闭环；阶段 4 起替换为工业主题界面）。</summary>
public sealed class MainWindow : Window
{
    public MainWindow()
    {
        Title = "HMI Host";
        Width = 800;
        Height = 500;
        Content = new TextBlock
        {
            Text = "HMI Host —— 阶段 1 占位窗口",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 16,
        };
    }
}
