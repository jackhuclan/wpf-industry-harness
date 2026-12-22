using NuGet.Common;
using NuGet.Configuration;
using NuGet.Packaging;
using NuGet.Packaging.Core;
using NuGet.Protocol;
using NuGet.Protocol.Core.Types;
using NuGet.Versioning;

namespace DshUiClone.Core.Hmi.Assembly;

/// <summary>
/// 一个可配置的 NuGet 源（含唯一标识与启用开关）。
/// 用于「源管理」界面：新增 / 编辑 / 删除 / 启用禁用。
/// </summary>
/// <param name="Id">源唯一标识（新增时由调用方生成）。</param>
/// <param name="Name">源显示名称。</param>
/// <param name="SourceUrl">源服务索引地址（V3，如 https://api.nuget.org/v3/index.json）。</param>
/// <param name="ApiKey">私有源 API Key（可选；凭据不写源码，仅存于本地配置）。</param>
/// <param name="Enabled">是否启用（禁用后搜索与下载跳过该源）。</param>
public sealed record NuGetSource(
    string Id,
    string Name,
    string SourceUrl,
    string? ApiKey = null,
    bool Enabled = true);

/// <summary>
/// NuGet 源管理服务：负责源配置的增删改查与启用禁用，并把结果持久化。
/// 持久化委托给 <see cref="INuGetSourceStore"/>，本类只负责领域逻辑与校验。
/// </summary>
public sealed class NuGetSourceManager
{
    private readonly INuGetSourceStore _store;

    /// <summary>构造源管理器。</summary>
    /// <param name="store">源配置持久化实现。</param>
    public NuGetSourceManager(INuGetSourceStore store)
    {
        _store = store;
    }

    /// <summary>列出全部源（保持持久化顺序）。</summary>
    public IReadOnlyList<NuGetSource> List() => _store.Load();

    /// <summary>新增源（持久化并返回生成 Id 的完整源）。</summary>
    /// <param name="name">源名称（空则取地址）。</param>
    /// <param name="sourceUrl">源服务索引地址。</param>
    /// <param name="apiKey">可选私有源 API Key。</param>
    /// <param name="enabled">初始启用状态（默认启用）。</param>
    /// <exception cref="ArgumentException">地址非法或名称/地址与既有源冲突。</exception>
    public NuGetSource Add(string name, string sourceUrl, string? apiKey = null, bool enabled = true)
    {
        ValidateSource(name, sourceUrl);

        IReadOnlyList<NuGetSource> existing = _store.Load();
        EnsureNoConflict(existing, name, sourceUrl, excludeId: null);

        string id = NewId(existing);
        var source = new NuGetSource(id, NormalizeName(name, sourceUrl), sourceUrl.Trim(), NormalizeApiKey(apiKey), enabled);
        _store.Save(existing.Append(source).ToList());
        return source;
    }

    /// <summary>编辑既有源（按 Id 定位；地址/名称/凭据/启用态均可改）。</summary>
    /// <param name="id">目标源 Id。</param>
    /// <param name="name">新名称。</param>
    /// <param name="sourceUrl">新地址。</param>
    /// <param name="apiKey">新 API Key（null 表示保留原值；空字符串表示清除凭据）。</param>
    /// <param name="enabled">新启用态。</param>
    /// <exception cref="KeyNotFoundException">源 Id 不存在。</exception>
    /// <exception cref="ArgumentException">地址非法或与其它源冲突。</exception>
    public NuGetSource Edit(string id, string name, string sourceUrl, string? apiKey = null, bool? enabled = null)
    {
        ValidateSource(name, sourceUrl);

        List<NuGetSource> list = _store.Load().ToList();
        int index = list.FindIndex(s => string.Equals(s.Id, id, StringComparison.Ordinal));
        if (index < 0)
        {
            throw new KeyNotFoundException($"NuGet 源不存在：{id}");
        }

        EnsureNoConflict(list, name, sourceUrl, excludeId: id);

        NuGetSource old = list[index];
        string? effectiveApiKey = apiKey ?? old.ApiKey;
        var updated = new NuGetSource(id, NormalizeName(name, sourceUrl), sourceUrl.Trim(), NormalizeApiKey(effectiveApiKey), enabled ?? old.Enabled);
        list[index] = updated;
        _store.Save(list);
        return updated;
    }

    /// <summary>删除源（按 Id）。不存在时静默忽略。</summary>
    public void Remove(string id)
    {
        List<NuGetSource> list = _store.Load().ToList();
        int removed = list.RemoveAll(s => string.Equals(s.Id, id, StringComparison.Ordinal));
        if (removed > 0)
        {
            _store.Save(list);
        }
    }

    /// <summary>设置源的启用状态（按 Id）。</summary>
    /// <exception cref="KeyNotFoundException">源 Id 不存在。</exception>
    public NuGetSource SetEnabled(string id, bool enabled)
    {
        List<NuGetSource> list = _store.Load().ToList();
        int index = list.FindIndex(s => string.Equals(s.Id, id, StringComparison.Ordinal));
        if (index < 0)
        {
            throw new KeyNotFoundException($"NuGet 源不存在：{id}");
        }

        NuGetSource old = list[index];
        var updated = old with { Enabled = enabled };
        list[index] = updated;
        _store.Save(list);
        return updated;
    }

    /// <summary>返回启用中的源（供搜索/下载使用）。</summary>
    public IReadOnlyList<NuGetSource> EnabledSources() => _store.Load().Where(s => s.Enabled).ToList();

    private static void ValidateSource(string name, string sourceUrl)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("源名称不能为空。", nameof(name));
        }

        if (string.IsNullOrWhiteSpace(sourceUrl) ||
            (!sourceUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
             !sourceUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException("源地址必须是合法的 http/https 服务索引地址。", nameof(sourceUrl));
        }
    }

    private static void EnsureNoConflict(IReadOnlyList<NuGetSource> existing, string name, string sourceUrl, string? excludeId)
    {
        string trimmedUrl = sourceUrl.Trim();
        string trimmedName = name.Trim();
        foreach (NuGetSource source in existing)
        {
            if (excludeId is not null && string.Equals(source.Id, excludeId, StringComparison.Ordinal))
            {
                continue;
            }

            if (string.Equals(source.SourceUrl, trimmedUrl, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"源地址已存在：{trimmedUrl}", nameof(sourceUrl));
            }

            if (string.Equals(source.Name, trimmedName, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"源名称已存在：{trimmedName}", nameof(name));
            }
        }
    }

    private static string NormalizeName(string name, string sourceUrl)
    {
        return name.Trim();
    }

    private static string? NormalizeApiKey(string? apiKey)
    {
        return string.IsNullOrWhiteSpace(apiKey) ? null : apiKey.Trim();
    }

    private static string NewId(IReadOnlyList<NuGetSource> existing)
    {
        int max = 0;
        foreach (NuGetSource source in existing)
        {
            if (source.Id.StartsWith("src-", StringComparison.Ordinal) && int.TryParse(source.Id.AsSpan(4), out int n))
            {
                max = Math.Max(max, n);
            }
        }

        return $"src-{max + 1}";
    }
}

/// <summary>
/// NuGet 源配置持久化抽象：负责源列表的读取与保存。
/// 与 <see cref="NuGetSourceManager"/> 解耦，便于测试注入内存实现。
/// </summary>
public interface INuGetSourceStore
{
    /// <summary>读取全部源；无配置时返回空列表。</summary>
    IReadOnlyList<NuGetSource> Load();

    /// <summary>保存全部源（整体覆盖）。</summary>
    void Save(IReadOnlyList<NuGetSource> sources);
}

/// <summary>
/// 包搜索结果：命中一个 NuGet 包。
/// </summary>
/// <param name="Id">包 ID。</param>
/// <param name="Version">版本（列表展示用最新稳定版）。</param>
/// <param name="Description">包描述。</param>
/// <param name="Authors">作者。</param>
/// <param name="SourceId">命中来源的 Id。</param>
public sealed record NuGetPackageInfo(
    string Id,
    string Version,
    string? Description,
    string? Authors,
    string SourceId);

/// <summary>
/// NuGet 包管理服务：按关键字搜索、列出版本、下载指定版本的包到本地目录。
///
/// 原则（对齐决策 D22）：使用 NuGet 官方库（NuGet.Protocol / NuGet.Packaging），
/// 不自研 NuGet 客户端；网络访问全部走 NuGet.Protocol，源码不出现裸网络 API。
/// </summary>
public sealed class NuGetPackageManager
{
    private readonly NuGetSourceManager _sourceManager;
    private readonly string _targetDirectory;
    private readonly ILogger _logger;

    /// <summary>构造包管理器。</summary>
    /// <param name="sourceManager">源管理服务（决定搜索/下载走哪些源）。</param>
    /// <param name="targetDirectory">包落地目录（默认项目根 packages 目录）。</param>
    /// <param name="logger">日志器（可选）。</param>
    public NuGetPackageManager(NuGetSourceManager sourceManager, string targetDirectory, ILogger? logger = null)
    {
        _sourceManager = sourceManager;
        _targetDirectory = targetDirectory;
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>按关键字搜索包（跨启用源聚合，去重，按 Id 排序）。</summary>
    /// <param name="keyword">搜索关键字（包 ID 或描述片段）。</param>
    /// <param name="includePrerelease">是否包含预发布版本（默认否）。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task<IReadOnlyList<NuGetPackageInfo>> SearchAsync(
        string keyword,
        bool includePrerelease = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(keyword))
        {
            return [];
        }

        IReadOnlyList<NuGetSource> sources = _sourceManager.EnabledSources();
        var seen = new Dictionary<string, NuGetPackageInfo>(StringComparer.OrdinalIgnoreCase);

        foreach (NuGetSource source in sources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await SearchFromSourceAsync(source, keyword, includePrerelease, seen, cancellationToken);
        }

        return seen.Values.OrderBy(p => p.Id, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>列出指定包 ID 的全部可用版本（跨启用源聚合、去重、降序）。</summary>
    /// <param name="packageId">包 ID。</param>
    /// <param name="includePrerelease">是否包含预发布版本（默认否）。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    public async Task<IReadOnlyList<string>> ListVersionsAsync(
        string packageId,
        bool includePrerelease = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(packageId))
        {
            return [];
        }

        IReadOnlyList<NuGetSource> sources = _sourceManager.EnabledSources();
        var versions = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (NuGetSource source in sources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            SourceRepository repository = CreateRepository(source);
            PackageMetadataResource metadata = await repository.GetResourceAsync<PackageMetadataResource>(cancellationToken);
            IEnumerable<IPackageSearchMetadata> packages = await metadata.GetMetadataAsync(
                packageId,
                includePrerelease,
                includeUnlisted: false,
                new SourceCacheContext(),
                _logger,
                cancellationToken);

            foreach (IPackageSearchMetadata package in packages)
            {
                if (string.Equals(package.Identity.Id, packageId, StringComparison.OrdinalIgnoreCase))
                {
                    versions.Add(package.Identity.Version.ToNormalizedString());
                }
            }
        }

        // 版本按语义顺序降序：简单按 NuGetVersion 排序（多数场景够用）。
        return versions
            .Select(v => NuGetVersion.Parse(v))
            .OrderByDescending(v => v)
            .Select(v => v.ToNormalizedString())
            .ToList();
    }

    /// <summary>下载指定包 ID 与版本到本地目录，返回落地 .nupkg 的绝对路径。</summary>
    /// <param name="packageId">包 ID。</param>
    /// <param name="version">版本号（NuGetVersion 可解析的字符串）。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <exception cref="ArgumentException">参数非法。</exception>
    /// <exception cref="InvalidOperationException">所有启用源均未找到该包/版本。</exception>
    public async Task<string> DownloadAsync(string packageId, string version, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(packageId))
        {
            throw new ArgumentException("包 ID 不能为空。", nameof(packageId));
        }

        if (!NuGetVersion.TryParse(version, out NuGetVersion? nugetVersion))
        {
            throw new ArgumentException($"版本号非法：{version}", nameof(version));
        }

        Directory.CreateDirectory(_targetDirectory);

        var identity = new PackageIdentity(packageId, nugetVersion);
        IReadOnlyList<NuGetSource> sources = _sourceManager.EnabledSources();
        if (sources.Count == 0)
        {
            throw new InvalidOperationException("没有可用的 NuGet 源，请先在源管理中配置并启用至少一个源。");
        }

        foreach (NuGetSource source in sources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await TryDownloadFromSourceAsync(source, identity, cancellationToken) is { } path)
            {
                return path;
            }
        }

        throw new InvalidOperationException($"在所有启用的源中均未找到包 {packageId} {version}。");
    }

    private async Task SearchFromSourceAsync(
        NuGetSource source,
        string keyword,
        bool includePrerelease,
        Dictionary<string, NuGetPackageInfo> seen,
        CancellationToken cancellationToken)
    {
        try
        {
            SourceRepository repository = CreateRepository(source);
            PackageSearchResource search = await repository.GetResourceAsync<PackageSearchResource>(cancellationToken);
            SearchFilter filter = new(includePrerelease) { IncludeDelisted = false };
            IEnumerable<IPackageSearchMetadata> results = await search.SearchAsync(
                keyword,
                filter,
                skip: 0,
                take: 50,
                _logger,
                cancellationToken);

            foreach (IPackageSearchMetadata package in results)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string id = package.Identity.Id;
                // 去重：同 Id 只保留首个命中的源；优先已见（更早配置的源）。
                if (seen.ContainsKey(id))
                {
                    continue;
                }

                seen[id] = new NuGetPackageInfo(
                    id,
                    package.Identity.Version.ToNormalizedString(),
                    package.Description,
                    string.IsNullOrWhiteSpace(package.Authors) ? null : package.Authors,
                    source.Id);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // 单个源搜索失败不阻断其它源。
            _logger.LogWarning($"从源 {source.Name}（{source.SourceUrl}）搜索 {keyword} 失败：{ex.Message}");
        }
    }

    private async Task<string?> TryDownloadFromSourceAsync(NuGetSource source, PackageIdentity identity, CancellationToken cancellationToken)
    {
        try
        {
            SourceRepository repository = CreateRepository(source);

            // 校验该源确实存在该包/版本。
            PackageMetadataResource metadata = await repository.GetResourceAsync<PackageMetadataResource>(cancellationToken);
            IEnumerable<IPackageSearchMetadata> matches = await metadata.GetMetadataAsync(
                identity.Id,
                includePrerelease: true,
                includeUnlisted: true,
                new SourceCacheContext(),
                _logger,
                cancellationToken);

            if (!matches.Any(m =>
                    string.Equals(m.Identity.Id, identity.Id, StringComparison.OrdinalIgnoreCase) &&
                    m.Identity.Version == identity.Version))
            {
                return null;
            }

            // 下载包。
            DownloadResource download = await repository.GetResourceAsync<DownloadResource>(cancellationToken);
            string fileName = $"{identity.Id}.{identity.Version.ToNormalizedString()}.nupkg";
            string packagePath = Path.Combine(_targetDirectory, fileName);

            DownloadResourceResult result = await download.GetDownloadResourceResultAsync(
                identity,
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

            return packagePath;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning($"从源 {source.Name}（{source.SourceUrl}）下载 {identity.Id} {identity.Version} 失败：{ex.Message}");
            return null;
        }
    }

    private SourceRepository CreateRepository(NuGetSource source)
    {
        var packageSource = new PackageSource(source.SourceUrl);

        // 本机/内网私有源常用 HTTP，NuGet 默认要求 HTTPS，对 HTTP 源显式放行。
        if (source.SourceUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            packageSource.AllowInsecureConnections = true;
        }

        // 私有源凭据：API Key 作为用户名 + 密码（BaGet/NuGet.Server 常用约定）。
        if (!string.IsNullOrEmpty(source.ApiKey))
        {
            packageSource.Credentials = new PackageSourceCredential(
                source.SourceUrl,
                "apiKey",
                source.ApiKey,
                isPasswordClearText: true,
                validAuthenticationTypesText: null);
        }

        return Repository.Factory.GetCoreV3(packageSource);
    }
}
