using HmiBuilder.Core.Providers;

namespace HmiBuilder.Services;

/// <summary>服务商配置持久化抽象（providers.json，含 ApiKey 明文，落盘于平台用户目录）。</summary>
public interface IProviderStore
{
    /// <summary>加载持久化条目与生效 provider；不存在或损坏返回 null。</summary>
    (IReadOnlyList<ProviderPersistedEntry> Entries, string ActiveProviderId)? Load();

    /// <summary>保存；失败只记 Trace，不抛异常。</summary>
    void Save(IReadOnlyList<ProviderPersistedEntry> entries, string activeProviderId);
}
