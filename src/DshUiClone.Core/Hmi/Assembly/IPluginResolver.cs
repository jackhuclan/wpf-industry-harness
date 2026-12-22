using DshUiClone.Core.Hmi.Plugins;

namespace DshUiClone.Core.Hmi.Assembly;

/// <summary>
/// 插件解析器（决策 D22）：把「插件标识」解析为「可加载的插件程序集 + 其 manifest」。
///
/// 这是依赖求解器的抽象。阶段 2 用 <see cref="LocalFilePluginResolver"/>（本地文件解析，
/// 因为插件目前是本地工程引用）；阶段 3 接入私有 NuGet 源后，用 NuGet.Protocol 实现多源拉包。
/// 原则：不自研 NuGet 客户端（决策 D22）。
/// </summary>
public interface IPluginResolver
{
    /// <summary>
    /// 解析单个插件，返回其程序集路径与 manifest。
    /// </summary>
    /// <param name="pluginId">插件唯一标识。</param>
    /// <returns>解析结果（程序集路径 + manifest）；解析失败返回 null。</returns>
    Task<ResolvedPlugin?> ResolveAsync(string pluginId, CancellationToken cancellationToken = default);
}

/// <summary>
/// 解析结果：插件的程序集文件路径 + 其 manifest。
/// </summary>
public sealed record ResolvedPlugin(string AssemblyPath, IPluginManifest Manifest);

/// <summary>
/// 本地文件解析器：从指定目录按插件 ID 查找插件程序集（阶段 2 占位实现）。
/// </summary>
public sealed class LocalFilePluginResolver : IPluginResolver
{
    private readonly string _pluginsDirectory;
    private readonly Func<string, IPluginManifest?> _manifestLoader;

    /// <summary>
    /// 构造本地解析器。
    /// </summary>
    /// <param name="pluginsDirectory">插件程序集所在目录。</param>
    /// <param name="manifestLoader">从程序集加载 manifest 的委托（便于测试注入）。</param>
    public LocalFilePluginResolver(string pluginsDirectory, Func<string, IPluginManifest?> manifestLoader)
    {
        _pluginsDirectory = pluginsDirectory;
        _manifestLoader = manifestLoader;
    }

    /// <inheritdoc />
    public Task<ResolvedPlugin?> ResolveAsync(string pluginId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // 约定：程序集文件名与插件 ID 的点号转下划线（如 hmi.driver.modbus-tcp → Hmi.Plugin.ModbusTcp.dll 非强制，这里按 id 映射）。
        // 阶段 2 简化：按目录内所有 .dll 尝试匹配 manifest.Id。
        if (!Directory.Exists(_pluginsDirectory))
        {
            return Task.FromResult<ResolvedPlugin?>(null);
        }

        foreach (string dll in Directory.EnumerateFiles(_pluginsDirectory, "*.dll", SearchOption.TopDirectoryOnly))
        {
            IPluginManifest? manifest = _manifestLoader(dll);
            if (manifest is not null && string.Equals(manifest.Id, pluginId, StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult<ResolvedPlugin?>(new ResolvedPlugin(dll, manifest));
            }
        }

        return Task.FromResult<ResolvedPlugin?>(null);
    }
}
