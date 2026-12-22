namespace HmiBuilder.Core.Models;

/// <summary>工作区（演示数据仅一个默认工作区）。</summary>
public sealed record WorkspaceDto(string Id, string Name, string Path);

/// <summary>会话摘要。</summary>
public sealed record SessionDto(string Id, string Title, string WorkspaceId, SessionStatus Status, DateTimeOffset UpdatedAt);

/// <summary>可选模型。</summary>
public sealed record ModelDto(string Id, string Label, string Provider, bool Reasoning);

/// <summary>外观与模型设置（进程内后端与本地 settings.json 共用）。</summary>
public sealed record SettingsDto(ThemeMode Theme, int ContentFontSize, string ModelId);

/// <summary>设置增量补丁（null 字段表示不修改）。</summary>
public sealed record SettingsPatch(ThemeMode? Theme = null, int? ContentFontSize = null, string? ModelId = null);

/// <summary>工具调用元信息。</summary>
public sealed record ToolInfoDto(string Name, string Title, string? ArgsPreview);

/// <summary>审批请求与决议。</summary>
public sealed record ApprovalDto(string ApprovalId, string Headline, string? Description,
    string? Command, ApprovalRisk Risk, ApprovalDecision? Decision);

/// <summary>错误信息（错误行或错误事件使用）。</summary>
public sealed record ErrorInfoDto(string Title, string Message, string? Code);

/// <summary>单轮 token 用量（来自 provider usage；流式结束后可得）。</summary>
public sealed record TokenUsageDto(int InputTokens, int OutputTokens, int TotalTokens);

/// <summary>会话流中的单个节点（同一 DTO 供快照与事件引用）。</summary>
public sealed record ChatNodeDto
{
    public required string Id { get; init; }
    public required NodeRole Role { get; init; }
    public required NodeKind Kind { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public string? Text { get; init; }
    public NodeStatus? Status { get; init; }
    public ToolInfoDto? Tool { get; init; }
    public ApprovalDto? Approval { get; init; }
    public ErrorInfoDto? Error { get; init; }

    /// <summary>单轮 token 用量（仅助手正文节点；流式结束后可得）。</summary>
    public TokenUsageDto? Usage { get; init; }

    /// <summary>单轮耗时毫秒（仅助手正文节点；流式结束后可得）。</summary>
    public int? DurationMs { get; init; }
}

/// <summary>首屏一次性数据。</summary>
public sealed record BootstrapDto(string UserName, IReadOnlyList<WorkspaceDto> Workspaces,
    IReadOnlyList<ModelDto> Models, SettingsDto Settings, string ActiveWorkspaceId);

/// <summary>会话详情（会话摘要 + 节点快照）。</summary>
public sealed record SessionDetailDto(SessionDto Session, IReadOnlyList<ChatNodeDto> Nodes);

/// <summary>发送消息后的轮次句柄。</summary>
public sealed record TurnHandleDto(string TurnId, ChatNodeDto UserNode);

/// <summary>
/// 服务商（provider）配置条目。ApiKey 仅在新增/修改时由调用方传入，读取时一律置空，避免密钥随列表外泄。
/// </summary>
public sealed record ProviderDto(string Id, string Name, string? BaseUrl, string? DefaultModelId, bool IsCurrent);

/// <summary>
/// 服务商配置的写入载荷（新增/修改）。ApiKey 为明文，仅在落盘时出现，绝不写日志、绝不随列表返回。
/// </summary>
public sealed record ProviderUpsertDto(string Id, string Name, string? BaseUrl, string? DefaultModelId, string? ApiKey);

/// <summary>服务商配置集合快照（读取时不含任何 ApiKey 明文）。</summary>
public sealed record ProviderConfigDto(IReadOnlyList<ProviderDto> Providers, string ActiveProviderId);
