using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using DshUiClone.Core.Abstractions;
using DshUiClone.Core.DeepSeek;
using DshUiClone.Core.Hmi.Assembly;
using DshUiClone.Core.Hmi.Templates;
using DshUiClone.Core.Mock;
using DshUiClone.Core.Providers;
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
        IClipboardService? clipboard = null,
        INuGetSourceStore? nugetSourceStore = null,
        IProviderStore? providerStore = null)
    {
        TimeProvider timeProvider = time ?? TimeProvider.System;
        ScriptedBackendOptions backendOptions = options ?? new ScriptedBackendOptions();
        ISettingsStore settingsStore = store ?? new JsonSettingsStore();
        IClipboardService clipboardService = clipboard ?? new ClipboardService(
            () => (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow);
        INuGetSourceStore sourceStore = nugetSourceStore ?? new JsonNuGetSourceStore();
        IProviderStore providersStore = providerStore ?? new JsonProviderStore();

        var services = new ServiceCollection();
        services.AddSingleton(timeProvider);
        services.AddSingleton(backendOptions);
        services.AddSingleton<ProviderRegistry>();
        services.AddSingleton<IProviderRegistry>(sp => sp.GetRequiredService<ProviderRegistry>());
        services.AddSingleton<IProviderStore>(providersStore);
        services.AddSingleton<IHarnessBackend>(sp => options is null
            ? new DeepSeekHarnessBackend(timeProvider, providerRegistry: sp.GetRequiredService<IProviderRegistry>())
            : new ScriptedHarnessBackend(timeProvider, backendOptions));
        services.AddSingleton<ISettingsStore>(settingsStore);
        services.AddSingleton<IClipboardService>(clipboardService);
        services.AddSingleton<IThemeService, ThemeService>();
        services.AddSingleton(sp => new SettingsCoordinator(
            sp.GetRequiredService<IHarnessBackend>(),
            sp.GetRequiredService<IThemeService>(),
            sp.GetRequiredService<ISettingsStore>()));
        services.AddSingleton(sp => new ProviderCoordinator(
            sp.GetRequiredService<ProviderRegistry>(),
            sp.GetRequiredService<IProviderStore>()));
        services.AddSingleton(sp => new SidebarViewModel(sp.GetRequiredService<IHarnessBackend>()));
        services.AddSingleton(sp => new ChatViewModel(
            sp.GetRequiredService<IHarnessBackend>(),
            sp.GetRequiredService<SettingsCoordinator>(),
            sp.GetRequiredService<IClipboardService>()));
        services.AddSingleton(sp => new SettingsViewModel(
            sp.GetRequiredService<SettingsCoordinator>(),
            sp.GetRequiredService<IHarnessBackend>(),
            sp.GetRequiredService<ProviderCoordinator>()));
        services.AddSingleton<INuGetSourceStore>(sourceStore);
        services.AddSingleton(sp => new NuGetSourceManager(sp.GetRequiredService<INuGetSourceStore>()));
        services.AddSingleton(sp => new NuGetPackageManager(
            sp.GetRequiredService<NuGetSourceManager>(),
            JsonNuGetSourceStore.ResolveDefaultDirectory()));
        services.AddSingleton(sp => new NuGetManagerViewModel(
            sp.GetRequiredService<NuGetSourceManager>(),
            sp.GetRequiredService<NuGetPackageManager>(),
            sp.GetRequiredService<INuGetSourceStore>()));
        services.AddSingleton(sp => new TraceViewModel(
            sp.GetRequiredService<IHarnessBackend>(),
            sp.GetRequiredService<ChatViewModel>(),
            sp.GetRequiredService<SettingsCoordinator>(),
            sp.GetRequiredService<IClipboardService>()));
        services.AddSingleton<ITemplateAssetResolver>(sp => new TemplateAssetResolver());
        services.AddSingleton(sp => BuildTemplateCatalog());
        services.AddSingleton(sp => new HmiTemplatePickerViewModel(
            sp.GetRequiredService<HmiTemplateCatalog>(),
            TemplateBitmapLoader.Create(sp.GetRequiredService<ITemplateAssetResolver>())));
        services.AddSingleton(sp => new ShellViewModel(
            sp.GetRequiredService<IHarnessBackend>(),
            sp.GetRequiredService<SettingsCoordinator>(),
            sp.GetRequiredService<SidebarViewModel>(),
            sp.GetRequiredService<ChatViewModel>(),
            sp.GetRequiredService<SettingsViewModel>(),
            sp.GetRequiredService<ISettingsStore>(),
            sp.GetRequiredService<TraceViewModel>(),
            sp.GetRequiredService<NuGetManagerViewModel>(),
            sp.GetRequiredService<HmiTemplatePickerViewModel>()));
        return services.BuildServiceProvider();
    }

    /// <summary>
    /// 加载模板库：从 templates/hmi-templates/manifest.json 反序列化。
    /// 文件缺失或损坏时回退到空目录（应用仍可运行，模板分区显示「暂无可用模板」）。
    /// </summary>
    private static HmiTemplateCatalog BuildTemplateCatalog()
    {
        try
        {
            string manifestPath = Path.Combine(TemplateAssetResolver.ResolveDefaultAssetsRoot(), "manifest.json");
            return TemplateManifestLoader.LoadCatalogFromFile(manifestPath);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine($"[templates] load failed: {ex.Message}");
            return new HmiTemplateCatalog(Array.Empty<IHmiTemplate>());
        }
    }
}
