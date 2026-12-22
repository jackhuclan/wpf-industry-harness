using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Fonts;

namespace DshUiClone.Host;

/// <summary>宿主应用入口。</summary>
public static class Program
{
    /// <summary>进程入口。</summary>
    [STAThread]
    public static void Main(string[] args)
    {
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    /// <summary>供运行时与测试共用的 AppBuilder 配置。</summary>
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
                    new FontFallback { FontFamily = new FontFamily("Microsoft YaHei") },
                    new FontFallback { FontFamily = new FontFamily("Noto Sans CJK SC") },
                ],
            })
            .LogToTrace();
    }
}
