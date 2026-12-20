using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Fonts;

namespace DshUiClone;

/// <summary>应用入口：组装 Avalonia 平台检测、Inter 字体（拉丁）与系统 CJK 回退链。</summary>
public static class Program
{
    /// <summary>进程入口。</summary>
    [STAThread]
    public static void Main(string[] args)
    {
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    /// <summary>供运行时与 Headless 测试共用的 AppBuilder 配置。</summary>
    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .With(new FontManagerOptions
            {
                DefaultFamilyName = "fonts:Inter#Inter",
                FontFallbacks =
                [
                    new FontFallback { FontFamily = new FontFamily("PingFang SC") },
                    new FontFallback { FontFamily = new FontFamily("Microsoft YaHei") },
                    new FontFallback { FontFamily = new FontFamily("Noto Sans CJK SC") },
                ],
            })
            .LogToTrace();
    }
}
