using HmiBuilder.Core.Abstractions;
using HmiBuilder.Core.DeepSeek;
using HmiBuilder.Core.Errors;
using HmiBuilder.Core.Models;

namespace HmiBuilder.Core.Providers;

/// <summary>
/// 服务商（provider）配置的进程内注册表：内存字典 + 校验 + 内置 DeepSeek 默认 provider 回退。
/// 持久化由 App 层 <c>IProviderStore</c> 负责（加载/落盘），本类只管运行时状态与凭据解析。
/// API Key 明文仅经 <see cref="ProviderUpsertDto.ApiKey"/> 进入、经 <see cref="ProviderCredential.ApiKey"/> 流出，
/// 列表与快照接口一律不返回明文。
/// </summary>
public sealed class ProviderRegistry : IProviderRegistry
{
    /// <summary>内置 DeepSeek 默认 provider Id（未配置任何 provider 时的回退）。</summary>
    public const string BuiltInProviderId = "deepseek";

    /// <summary>默认服务商 OpenAI 兼容接口地址（内网 DeepSeek V4.1 Flash；与 DeepSeekOptions.DefaultBaseUrl 一致）。</summary>
    public const string DeepSeekBaseUrl = "http://192.168.3.184:3001/v1";

    private readonly object _gate = new();
    private readonly Dictionary<string, ProviderEntry> _providers = new(StringComparer.Ordinal);
    private readonly Func<string?>? _envKeyProvider;
    private string _activeId = BuiltInProviderId;

    /// <summary>构造：注册内置默认 provider（无 ApiKey，运行时回退环境变量/安全文件）。</summary>
    /// <param name="envKeyProvider">内置 provider 缺 Key 时的回退来源；null 表示回退环境变量/安全文件（生产行为）。</param>
    public ProviderRegistry(Func<string?>? envKeyProvider = null)
    {
        _envKeyProvider = envKeyProvider;
        _providers[BuiltInProviderId] = new ProviderEntry
        {
            Id = BuiltInProviderId,
            Name = "DeepSeek-V4.1-Flash",
            BaseUrl = DeepSeekBaseUrl,
            DefaultModelId = "deepseek-v4.1-flash",
            ApiKey = null,
        };
    }

    /// <inheritdoc />
    public Task<ProviderConfigDto> GetProvidersAsync(CancellationToken ct = default)
    {
        lock (_gate)
        {
            return Task.FromResult(Snapshot());
        }
    }

    /// <inheritdoc />
    public Task<ProviderConfigDto> AddProviderAsync(ProviderUpsertDto provider, CancellationToken ct = default)
    {
        ValidateUpsert(provider);
        lock (_gate)
        {
            if (_providers.ContainsKey(provider.Id))
            {
                throw new HarnessException(HarnessErrorCode.BadRequest, $"服务商已存在：{provider.Id}");
            }

            _providers[provider.Id] = new ProviderEntry
            {
                Id = provider.Id,
                Name = provider.Name,
                BaseUrl = NormalizeBaseUrl(provider.BaseUrl),
                DefaultModelId = NormalizeModel(provider.DefaultModelId),
                ApiKey = NormalizeKey(provider.ApiKey),
            };
            return Task.FromResult(Snapshot());
        }
    }

    /// <inheritdoc />
    public Task<ProviderConfigDto> UpdateProviderAsync(ProviderUpsertDto provider, CancellationToken ct = default)
    {
        ValidateUpsert(provider);
        lock (_gate)
        {
            if (!_providers.TryGetValue(provider.Id, out ProviderEntry? entry))
            {
                throw new HarnessException(HarnessErrorCode.NotFound, $"服务商不存在：{provider.Id}");
            }

            entry.Name = provider.Name;
            entry.BaseUrl = NormalizeBaseUrl(provider.BaseUrl);
            entry.DefaultModelId = NormalizeModel(provider.DefaultModelId);
            if (provider.ApiKey is not null)
            {
                // null 表示保留原 Key；空串表示清空。
                entry.ApiKey = NormalizeKey(provider.ApiKey);
            }

            return Task.FromResult(Snapshot());
        }
    }

    /// <inheritdoc />
    public Task<ProviderConfigDto> RemoveProviderAsync(string providerId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(providerId))
        {
            throw new HarnessException(HarnessErrorCode.BadRequest, "服务商 Id 不能为空");
        }

        lock (_gate)
        {
            if (!_providers.ContainsKey(providerId))
            {
                throw new HarnessException(HarnessErrorCode.NotFound, $"服务商不存在：{providerId}");
            }

            if (string.Equals(providerId, _activeId, StringComparison.Ordinal))
            {
                throw new HarnessException(HarnessErrorCode.BadRequest, "当前生效的服务商不可删除，请先切换到其他服务商");
            }

            if (string.Equals(providerId, BuiltInProviderId, StringComparison.Ordinal))
            {
                throw new HarnessException(HarnessErrorCode.BadRequest, "内置 DeepSeek 服务商不可删除");
            }

            _providers.Remove(providerId);
            return Task.FromResult(Snapshot());
        }
    }

    /// <inheritdoc />
    public Task<ProviderConfigDto> SetActiveProviderAsync(string providerId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(providerId))
        {
            throw new HarnessException(HarnessErrorCode.BadRequest, "服务商 Id 不能为空");
        }

        lock (_gate)
        {
            if (!_providers.ContainsKey(providerId))
            {
                throw new HarnessException(HarnessErrorCode.NotFound, $"服务商不存在：{providerId}");
            }

            _activeId = providerId;
            return Task.FromResult(Snapshot());
        }
    }

    /// <inheritdoc />
    public Task<ProviderCredential?> ResolveActiveCredentialAsync(CancellationToken ct = default)
    {
        lock (_gate)
        {
            ProviderEntry entry = _providers[_activeId];
            string? apiKey = entry.ApiKey;
            if (string.IsNullOrWhiteSpace(apiKey) && string.Equals(entry.Id, BuiltInProviderId, StringComparison.Ordinal))
            {
                // 内置 provider 未存 Key 时回退环境变量/安全文件（兼容既有 DEEPSEEK_API_KEY 语义）。
                apiKey = (_envKeyProvider ?? DeepSeekCredentialStore.LoadApiKey)();
            }

            if (string.IsNullOrWhiteSpace(apiKey))
            {
                return Task.FromResult<ProviderCredential?>(null);
            }

            return Task.FromResult<ProviderCredential?>(
                new ProviderCredential(entry.Id, entry.BaseUrl ?? DeepSeekBaseUrl, apiKey.Trim()));
        }
    }

    /// <summary>合并外部（持久化）加载的 provider 快照；用于启动时把 providers.json 回灌到注册表。</summary>
    public void Load(IEnumerable<ProviderPersistedEntry> entries, string activeProviderId)
    {
        lock (_gate)
        {
            foreach (ProviderPersistedEntry entry in entries)
            {
                if (string.IsNullOrWhiteSpace(entry.Id) || string.IsNullOrWhiteSpace(entry.Name))
                {
                    continue;
                }

                _providers[entry.Id] = new ProviderEntry
                {
                    Id = entry.Id,
                    Name = entry.Name,
                    BaseUrl = NormalizeBaseUrl(entry.BaseUrl),
                    DefaultModelId = NormalizeModel(entry.DefaultModelId),
                    ApiKey = NormalizeKey(entry.ApiKey),
                };
            }

            if (!string.IsNullOrWhiteSpace(activeProviderId) && _providers.ContainsKey(activeProviderId))
            {
                _activeId = activeProviderId;
            }
        }
    }

    /// <summary>导出当前状态供持久化（含 ApiKey 明文，仅落盘用途，调用方须确保不写入日志）。</summary>
    public (IReadOnlyList<ProviderPersistedEntry> Entries, string ActiveProviderId) Export()
    {
        lock (_gate)
        {
            var entries = _providers.Values
                .Select(e => new ProviderPersistedEntry(e.Id, e.Name, e.BaseUrl, e.DefaultModelId, e.ApiKey))
                .ToList();
            return (entries, _activeId);
        }
    }

    private ProviderConfigDto Snapshot()
    {
        var providers = _providers.Values
            .Select(e => new ProviderDto(e.Id, e.Name, e.BaseUrl, e.DefaultModelId, string.Equals(e.Id, _activeId, StringComparison.Ordinal)))
            .OrderBy(e => e.Id, StringComparer.Ordinal)
            .ToList();
        return new ProviderConfigDto(providers, _activeId);
    }

    private static void ValidateUpsert(ProviderUpsertDto provider)
    {
        if (string.IsNullOrWhiteSpace(provider.Id))
        {
            throw new HarnessException(HarnessErrorCode.BadRequest, "服务商 Id 不能为空");
        }

        if (string.IsNullOrWhiteSpace(provider.Name))
        {
            throw new HarnessException(HarnessErrorCode.BadRequest, "服务商名称不能为空");
        }
    }

    private static string? NormalizeBaseUrl(string? baseUrl)
    {
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            return null;
        }

        string trimmed = baseUrl.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            throw new HarnessException(HarnessErrorCode.BadRequest, $"接口地址非法（需为 http/https URL）：{trimmed}");
        }

        return trimmed.TrimEnd('/');
    }

    private static string? NormalizeModel(string? modelId)
    {
        return string.IsNullOrWhiteSpace(modelId) ? null : modelId.Trim();
    }

    private static string? NormalizeKey(string? apiKey)
    {
        return string.IsNullOrWhiteSpace(apiKey) ? null : apiKey.Trim();
    }

    private sealed class ProviderEntry
    {
        public required string Id { get; init; }

        public required string Name { get; set; }

        public string? BaseUrl { get; set; }

        public string? DefaultModelId { get; set; }

        public string? ApiKey { get; set; }
    }
}

/// <summary>provider 持久化条目（含 ApiKey 明文，仅用于落盘/加载，严禁日志输出）。</summary>
public sealed record ProviderPersistedEntry(string Id, string Name, string? BaseUrl, string? DefaultModelId, string? ApiKey);
