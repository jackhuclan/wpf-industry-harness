using System.Collections.Concurrent;
using DshUiClone.Core.Hmi.Plugins;
using NuGet.Common;
using NuGet.Configuration;
using NuGet.Protocol;
using NuGet.Protocol.Core.Types;

namespace DshUiClone.Core.Hmi.Assembly;

/// <summary>
/// NuGet 源配置：源地址 + 可选 API Key（私有源凭据）。
/// 凭据不硬编码、不入源码，由调用方从环境变量/本地配置注入。
/// </summary>
public sealed record NuGetSourceConfig(string SourceUrl, string? ApiKey = null);

/// <summary>
/// NuGet 多源插件解析器（决策 D21/D22/D23）：从多个可配置的 NuGet 源
/// （默认 api.nuget.org + 用户自定义私有源）查询并下载插件包，落地 plugins 目录。
///
/// 原则（决策 D22）：用 NuGet 官方库（NuGet.Protocol / NuGet.Packaging），
/// 不自研 NuGet 客户端，不手写下载解包。
/// </summary>
public sealed class NuGetPluginResolver : IPluginResolver
{
    private readonly IReadOnlyList<NuGetSourceConfig> _sources;
    private readonly string _targetDirectory;
    private readonly ILogger _logger;
    private readonly ConcurrentDictionary<string, PackageSource> _sourceCache = new();

    /// <summary>
    /// 构造 NuGet 解析器。
    /// </summary>
    /// <param name="sources">NuGet 源配置列表。为空则用默认公共源。</param>
    /// <param name="targetDirectory">插件包落地目录（plugins 目录）。</param>
    /// <param name="logger">日志器（可选）。</param>
    public NuGetPluginResolver(IEnumerable<NuGetSourceConfig>? sources, string targetDirectory, ILogger? logger = null)
    {
        _sources = sources?.ToList() ?? [new NuGetSourceConfig(NuGetConstants.V3FeedUrl)];
        _targetDirectory = targetDirectory;
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>
    /// 兼容旧构造：仅源地址（无凭据）。
    /// </summary>
    public NuGetPluginResolver(IEnumerable<string>? sources, string targetDirectory, ILogger? logger = null)
        : this(sources?.Select(s => new NuGetSourceConfig(s)), targetDirectory, logger)
    {
    }

    /// <inheritdoc />
    public async Task<ResolvedPlugin?> ResolveAsync(string pluginId, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(_targetDirectory);

        foreach (NuGetSourceConfig sourceConfig in _sources)
        {
            PackageSource source = _sourceCache.GetOrAdd(sourceConfig.SourceUrl, static url => new PackageSource(url));

            // 本机/内网私有源常用 HTTP（如 localhost:5000），NuGet 默认要求 HTTPS，
            // 对 HTTP 源显式放行（仅限明确配置的私有源）。
            if (sourceConfig.SourceUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                source.AllowInsecureConnections = true;
            }

            // 私有源凭据：API Key 作为用户名 + 密码（BaGet/NuGet.Server 常用约定）。
            if (!string.IsNullOrEmpty(sourceConfig.ApiKey))
            {
                source.Credentials = new PackageSourceCredential(
                    sourceConfig.SourceUrl,
                    "apiKey",
                    sourceConfig.ApiKey,
                    isPasswordClearText: true,
                    validAuthenticationTypesText: null);
            }

            SourceRepository repository = Repository.Factory.GetCoreV3(source);

            ResolvedPlugin? resolved = await TryResolveFromSourceAsync(repository, pluginId, cancellationToken);
            if (resolved is not null)
            {
                return resolved;
            }
        }

        return null;
    }

    private async Task<ResolvedPlugin?> TryResolveFromSourceAsync(SourceRepository repository, string pluginId, CancellationToken cancellationToken)
    {
        try
        {
            // 1. 查询包（按包 ID）。
            PackageMetadataResource metadata = await repository.GetResourceAsync<PackageMetadataResource>(cancellationToken);
            IPackageSearchMetadata? package = await FindPackageAsync(metadata, pluginId, cancellationToken);
            if (package is null)
            {
                return null;
            }

            // 2. 下载包到目标目录。
            DownloadResource download = await repository.GetResourceAsync<DownloadResource>(cancellationToken);
            string packageFileName = $"{package.Identity.Id}.{package.Identity.Version}.nupkg";
            string packagePath = Path.Combine(_targetDirectory, packageFileName);

            DownloadResourceResult result = await download.GetDownloadResourceResultAsync(
                package.Identity,
                new PackageDownloadContext(new SourceCacheContext()),
                _targetDirectory,
                _logger,
                cancellationToken);

            using (result)
            using (Stream packageStream = result.PackageStream)
            using (FileStream fileStream = File.Create(packagePath))
            {
                await packageStream.CopyToAsync(fileStream, cancellationToken);
            }

            // 3. 从 .nupkg 读取 manifest（插件五件套的 manifest.json）。
            IPluginManifest? manifest = ExtractManifestFromNupkg(packagePath);
            if (manifest is null)
            {
                return null;
            }

            return new ResolvedPlugin(packagePath, manifest);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 单个源失败不阻断，尝试下一个源。
            _logger.LogWarning($"从源 {repository.PackageSource.Source} 解析插件 {pluginId} 失败：{ex.Message}");
            return null;
        }
    }

    /// <summary>按包 ID 查找包（优先取最新稳定版本）。</summary>
    private static async Task<IPackageSearchMetadata?> FindPackageAsync(PackageMetadataResource metadata, string pluginId, CancellationToken cancellationToken)
    {
        IEnumerable<IPackageSearchMetadata> packages = await metadata.GetMetadataAsync(
            pluginId,
            includePrerelease: false,
            includeUnlisted: false,
            new SourceCacheContext(),
            NullLogger.Instance,
            cancellationToken);

        return packages
            .Where(p => string.Equals(p.Identity.Id, pluginId, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => p.Identity.Version)
            .FirstOrDefault();
    }

    /// <summary>从 .nupkg 内提取 manifest.json（插件五件套的灵魂）。</summary>
    private static IPluginManifest? ExtractManifestFromNupkg(string packagePath)
    {
        using var archive = new NuGet.Packaging.PackageArchiveReader(packagePath);
        foreach (string file in archive.GetFiles())
        {
            if (file.EndsWith("manifest.json", StringComparison.OrdinalIgnoreCase))
            {
                using Stream stream = archive.GetStream(file);
                using var reader = new StreamReader(stream);
                return PluginManifest.FromJson(reader.ReadToEnd());
            }
        }

        return null;
    }
}
