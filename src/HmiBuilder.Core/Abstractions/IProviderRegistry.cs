using HmiBuilder.Core.Models;

namespace HmiBuilder.Core.Abstractions;

/// <summary>
/// 服务商（provider）配置的运行时契约：查看、新增、修改、删除、切换当前 provider 与解析调用凭据。
/// 与 <see cref="IHarnessBackend"/> 分离，供设置页与真实后端共用；API Key 明文只在写入与解析时出现，绝不通过列表接口返回。
/// </summary>
public interface IProviderRegistry
{
    /// <summary>列出全部 provider 与当前生效 provider（不含任何 ApiKey 明文）。</summary>
    Task<ProviderConfigDto> GetProvidersAsync(CancellationToken ct = default);

    /// <summary>新增 provider；Id 必填且不得重复。ApiKey 由调用方传入一次。</summary>
    Task<ProviderConfigDto> AddProviderAsync(ProviderUpsertDto provider, CancellationToken ct = default);

    /// <summary>修改已有 provider（含更新 ApiKey；ApiKey 传 null 表示保持不变）。</summary>
    Task<ProviderConfigDto> UpdateProviderAsync(ProviderUpsertDto provider, CancellationToken ct = default);

    /// <summary>删除 provider；当前生效 provider 不可删除。</summary>
    Task<ProviderConfigDto> RemoveProviderAsync(string providerId, CancellationToken ct = default);

    /// <summary>切换当前生效 provider。</summary>
    Task<ProviderConfigDto> SetActiveProviderAsync(string providerId, CancellationToken ct = default);

    /// <summary>
    /// 解析当前生效 provider 的调用凭据（ApiKey 与 BaseUrl）；未配置 ApiKey 时回退环境变量，仍无则返回 null。
    /// 供真实后端在发送消息时调用，确保使用最新配置。
    /// </summary>
    Task<ProviderCredential?> ResolveActiveCredentialAsync(CancellationToken ct = default);
}

/// <summary>provider 的调用凭据（解析后的运行时值，不含任何派生之外的敏感信息）。</summary>
public sealed record ProviderCredential(string ProviderId, string BaseUrl, string ApiKey);
