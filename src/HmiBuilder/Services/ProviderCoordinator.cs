using HmiBuilder.Core.Abstractions;
using HmiBuilder.Core.Models;
using HmiBuilder.Core.Providers;

namespace HmiBuilder.Services;

/// <summary>
/// 服务商配置协调器：把「校验 → 注册表变更 → 落盘 → 事件通知」收在一处，供设置页与启动回灌共用。
/// 与 <see cref="SettingsCoordinator"/> 对称；密钥仅在此经注册表与存储流转，绝不进入事件或日志。
/// </summary>
public sealed class ProviderCoordinator
{
    private readonly ProviderRegistry _registry;
    private readonly IProviderStore _store;

    /// <summary>构造。</summary>
    public ProviderCoordinator(ProviderRegistry registry, IProviderStore store)
    {
        _registry = registry;
        _store = store;
    }

    /// <summary>当前 provider 配置快照（不含 ApiKey）。</summary>
    public ProviderConfigDto Current { get; private set; } = Empty();

    /// <summary>provider 配置变更后触发（供设置页刷新）。</summary>
    public event EventHandler? Changed;

    /// <summary>启动初始化：本地 providers.json 非空时回灌注册表并落盘；为空则用注册表内置默认。</summary>
    public Task InitializeAsync()
    {
        (IReadOnlyList<ProviderPersistedEntry> Entries, string ActiveProviderId)? local = _store.Load();
        if (local is not null && local.Value.Entries.Count > 0)
        {
            _registry.Load(local.Value.Entries, local.Value.ActiveProviderId);
        }

        Current = _registry.GetProvidersAsync().GetAwaiter().GetResult();
        Persist();
        Changed?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    /// <summary>新增 provider。</summary>
    public async Task<ProviderConfigDto> AddAsync(ProviderUpsertDto provider)
    {
        Current = await _registry.AddProviderAsync(provider);
        Persist();
        Changed?.Invoke(this, EventArgs.Empty);
        return Current;
    }

    /// <summary>修改 provider。</summary>
    public async Task<ProviderConfigDto> UpdateAsync(ProviderUpsertDto provider)
    {
        Current = await _registry.UpdateProviderAsync(provider);
        Persist();
        Changed?.Invoke(this, EventArgs.Empty);
        return Current;
    }

    /// <summary>删除 provider。</summary>
    public async Task<ProviderConfigDto> RemoveAsync(string providerId)
    {
        Current = await _registry.RemoveProviderAsync(providerId);
        Persist();
        Changed?.Invoke(this, EventArgs.Empty);
        return Current;
    }

    /// <summary>切换当前生效 provider。</summary>
    public async Task<ProviderConfigDto> SetActiveAsync(string providerId)
    {
        Current = await _registry.SetActiveProviderAsync(providerId);
        Persist();
        Changed?.Invoke(this, EventArgs.Empty);
        return Current;
    }

    private void Persist()
    {
        (IReadOnlyList<ProviderPersistedEntry> entries, string activeId) = _registry.Export();
        _store.Save(entries, activeId);
    }

    private static ProviderConfigDto Empty()
    {
        return new ProviderConfigDto([], ProviderRegistry.BuiltInProviderId);
    }
}
