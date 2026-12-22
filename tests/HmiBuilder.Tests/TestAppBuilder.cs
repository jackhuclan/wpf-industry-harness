using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;

[assembly: AvaloniaTestApplication(typeof(HmiBuilder.Tests.TestAppBuilder))]

namespace HmiBuilder.Tests;

/// <summary>Headless 测试用 AppBuilder：纯 headless 绘制（无显示器环境可跑）。</summary>
public static class TestAppBuilder
{
    /// <summary>构建测试用 Avalonia 应用。</summary>
    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<App>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = true });
    }
}
