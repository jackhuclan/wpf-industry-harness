using System.Reflection;
using DshUiClone.Core.Hmi.Bus;
using DshUiClone.Core.Hmi.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace DshUiClone.Host;

/// <summary>
/// 插件加载器：扫描 plugins 目录，反射加载所有实现 <see cref="IPluginBootstrapper"/> 的类型，
/// 调用其 <see cref="IPluginBootstrapper.Configure"/> 完成服务注册。
///
/// 这是「宿主骨架 + 插件」闭环的核心机制（决策 D5：exe = 宿主壳 + 外部 plugins 目录）。
/// 阶段 1 手写装配：由调用方指定插件程序集路径；阶段 2 起由依赖求解器自动下载落地。
/// </summary>
public static class PluginLoader
{
    /// <summary>
    /// 从指定插件程序集文件加载所有插件引导器，并注册其服务。
    /// 返回加载到的插件清单（用于诊断与装配校验）。
    /// </summary>
    /// <param name="services">宿主依赖注入容器。</param>
    /// <param name="assemblyPaths">插件程序集（.dll）绝对路径集合。</param>
    /// <returns>加载到的插件清单列表。</returns>
    public static IReadOnlyList<IPluginManifest> LoadPlugins(IServiceCollection services, IEnumerable<string> assemblyPaths)
    {
        var manifests = new List<IPluginManifest>();
        foreach (string path in assemblyPaths)
        {
            Assembly assembly = Assembly.LoadFrom(path);
            foreach (IPluginBootstrapper bootstrapper in DiscoverBootstrappers(assembly))
            {
                // 注册引导器，供宿主在启动后按 PluginId 检索。
                services.AddSingleton(bootstrapper);
                bootstrapper.Configure(services);

                // 尝试从程序集内嵌 manifest.json 读取清单（若有）。
                IPluginManifest? manifest = TryReadEmbeddedManifest(assembly, bootstrapper.PluginId);
                if (manifest is not null)
                {
                    manifests.Add(manifest);
                }
            }
        }

        return manifests;
    }

    /// <summary>反射发现程序集中所有可实例化的 IPluginBootstrapper 类型。</summary>
    private static IEnumerable<IPluginBootstrapper> DiscoverBootstrappers(Assembly assembly)
    {
        foreach (Type type in assembly.GetExportedTypes())
        {
            if (type.IsAbstract || type.IsInterface)
            {
                continue;
            }

            if (!typeof(IPluginBootstrapper).IsAssignableFrom(type))
            {
                continue;
            }

            if (Activator.CreateInstance(type) is not IPluginBootstrapper bootstrapper)
            {
                continue;
            }

            yield return bootstrapper;
        }
    }

    /// <summary>尝试从程序集内嵌资源读取 manifest.json（按文件名后缀匹配）。</summary>
    private static IPluginManifest? TryReadEmbeddedManifest(Assembly assembly, string pluginId)
    {
        string[] resourceNames = assembly.GetManifestResourceNames();
        string? manifestResource = resourceNames.FirstOrDefault(
            r => r.EndsWith("manifest.json", StringComparison.OrdinalIgnoreCase));

        if (manifestResource is null)
        {
            return null;
        }

        using Stream stream = assembly.GetManifestResourceStream(manifestResource)
            ?? throw new InvalidOperationException($"无法读取内嵌资源 {manifestResource}");
        using var reader = new StreamReader(stream);
        return PluginManifest.FromJson(reader.ReadToEnd());
    }
}
