using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using HmiBuilder.Core.Models;
using HmiBuilder.Services;
using HmiBuilder.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace HmiBuilder;

/// <summary>
/// 应用组合根：Bootstrapper 建容器 → 先读本地设置并应用主题（等价源站内联脚本防闪白）→ 建主窗 → 启动初始化。
/// </summary>
public partial class App : Application
{
    /// <inheritdoc />
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    /// <inheritdoc />
    public override void OnFrameworkInitializationCompleted()
    {
        // Headless 测试下 ApplicationLifetime 为 null：不自动建窗，测试自行构造 MainWindow。
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            ServiceProvider provider = Bootstrapper.Build();
            ISettingsStore store = provider.GetRequiredService<ISettingsStore>();
            SettingsDto? local = store.Load();
            provider.GetRequiredService<IThemeService>().Apply(local ?? SettingsCoordinator.DefaultSettings);
            provider.GetRequiredService<ProviderCoordinator>().InitializeAsync();
            ShellViewModel shell = provider.GetRequiredService<ShellViewModel>();
            var window = new MainWindow { DataContext = shell };
            desktop.MainWindow = window;
            window.Show();
            _ = shell.InitializeAsync();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
