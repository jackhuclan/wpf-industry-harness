using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using DshUiClone.Core.Abstractions;
using DshUiClone.Core.DeepSeek;
using DshUiClone.Core.Mock;
using DshUiClone.Services;
using DshUiClone.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace DshUiClone;

/// <summary>
/// 组合根：唯一出现 <see cref="ScriptedHarnessBackend"/> 具体类型的地方；全部 Singleton。
/// 可选参数用于测试注入（时间 / 节奏 / 设置存储 / 剪贴板）。
/// </summary>
public static class Bootstrapper
{
    /// <summary>构建服务提供者。</summary>
    public static ServiceProvider Build(
        TimeProvider? time = null,
        ScriptedBackendOptions? options = null,
        ISettingsStore? store = null,
        IClipboardService? clipboard = null)
    {
        TimeProvider timeProvider = time ?? TimeProvider.System;
        ScriptedBackendOptions backendOptions = options ?? new ScriptedBackendOptions();
        ISettingsStore settingsStore = store ?? new JsonSettingsStore();
        IClipboardService clipboardService = clipboard ?? new ClipboardService(
            () => (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow);

        var services = new ServiceCollection();
        services.AddSingleton(timeProvider);
        services.AddSingleton(backendOptions);
        services.AddSingleton<IHarnessBackend>(_ => options is null
            ? new DeepSeekHarnessBackend(timeProvider)
            : new ScriptedHarnessBackend(timeProvider, backendOptions));
        services.AddSingleton<ISettingsStore>(settingsStore);
        services.AddSingleton<IClipboardService>(clipboardService);
        services.AddSingleton<IThemeService, ThemeService>();
        services.AddSingleton(sp => new SettingsCoordinator(
            sp.GetRequiredService<IHarnessBackend>(),
            sp.GetRequiredService<IThemeService>(),
            sp.GetRequiredService<ISettingsStore>()));
        services.AddSingleton(sp => new SidebarViewModel(sp.GetRequiredService<IHarnessBackend>()));
        services.AddSingleton(sp => new ChatViewModel(
            sp.GetRequiredService<IHarnessBackend>(),
            sp.GetRequiredService<SettingsCoordinator>(),
            sp.GetRequiredService<IClipboardService>()));
        services.AddSingleton(sp => new SettingsViewModel(
            sp.GetRequiredService<SettingsCoordinator>(),
            sp.GetRequiredService<IHarnessBackend>()));
        services.AddSingleton(sp => new TraceViewModel(
            sp.GetRequiredService<IHarnessBackend>(),
            sp.GetRequiredService<ChatViewModel>(),
            sp.GetRequiredService<SettingsCoordinator>(),
            sp.GetRequiredService<IClipboardService>()));
        services.AddSingleton(sp => new ShellViewModel(
            sp.GetRequiredService<IHarnessBackend>(),
            sp.GetRequiredService<SettingsCoordinator>(),
            sp.GetRequiredService<SidebarViewModel>(),
            sp.GetRequiredService<ChatViewModel>(),
            sp.GetRequiredService<SettingsViewModel>(),
            sp.GetRequiredService<ISettingsStore>(),
            sp.GetRequiredService<TraceViewModel>()));
        return services.BuildServiceProvider();
    }
}
