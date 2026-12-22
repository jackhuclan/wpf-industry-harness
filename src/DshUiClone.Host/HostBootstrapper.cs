using DshUiClone.Core.Hmi.Bus;
using DshUiClone.Core.Hmi.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace DshUiClone.Host;

/// <summary>
/// 宿主骨架组合根：内置事件总线单例，加载插件，构建服务容器。
/// 这是「生成的 HMI 应用」的骨架（决策 D2/D3：固定宿主骨架，Agent 只生成装配代码）。
/// 阶段 1 手写装配；阶段 3 起由装配引擎生成等价代码。
/// </summary>
public static class HostBootstrapper
{
    /// <summary>
    /// 构建宿主服务容器。
    /// </summary>
    /// <param name="pluginAssemblyPaths">插件程序集绝对路径（阶段 1 手写传入；阶段 2 起由依赖求解器产出）。</param>
    /// <returns>已加载插件、可用的服务容器。</returns>
    public static HostAssembly Build(IEnumerable<string>? pluginAssemblyPaths = null)
    {
        var services = new ServiceCollection();

        // 中央内存事件总线（决策 D6）：宿主单例，所有插件共享。
        services.AddSingleton<IEventBus, InMemoryEventBus>();

        IReadOnlyList<IPluginManifest> manifests = PluginLoader.LoadPlugins(
            services, pluginAssemblyPaths ?? Array.Empty<string>());

        ServiceProvider provider = services.BuildServiceProvider();
        return new HostAssembly(provider, manifests);
    }
}

/// <summary>
/// 装配结果：服务容器 + 已加载插件清单。
/// </summary>
public sealed record HostAssembly(ServiceProvider Provider, IReadOnlyList<IPluginManifest> Manifests) : IDisposable
{
    /// <summary>释放服务容器。</summary>
    public void Dispose() => Provider.Dispose();
}
