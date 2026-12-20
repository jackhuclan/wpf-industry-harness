using Avalonia;
using Avalonia.Styling;
using Avalonia.Threading;
using DshUiClone.Core.Models;

namespace DshUiClone.Services;

/// <summary>
/// 主题服务：切换 Application.RequestedThemeVariant，并用 C# 算术写入 5 个字号资源
/// （Avalonia 无 CSS calc；公式见 ARCHITECTURE §3.6）。
/// </summary>
public sealed class ThemeService : IThemeService
{
    /// <inheritdoc />
    public ThemeVariant Resolve(ThemeMode mode)
    {
        return mode switch
        {
            ThemeMode.Light => ThemeVariant.Light,
            ThemeMode.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default,
        };
    }

    /// <inheritdoc />
    public void Apply(SettingsDto settings)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => Apply(settings));
            return;
        }

        Application? app = Application.Current;
        if (app is null)
        {
            return;
        }

        app.RequestedThemeVariant = Resolve(settings.Theme);

        int size = Math.Clamp(settings.ContentFontSize, 10, 22);
        double delta = size - 14;
        app.Resources["dsh-content-font-size"] = (double)size;
        app.Resources["dsh-body-line-height"] = 24.0 + delta;
        app.Resources["dsh-secondary-font-size"] = (double)Math.Min(size - 1, Math.Max(13, size - 2));
        app.Resources["dsh-secondary-line-height"] = 18.0 + delta;
        app.Resources["dsh-code-font-size"] = 11.0;
    }
}
