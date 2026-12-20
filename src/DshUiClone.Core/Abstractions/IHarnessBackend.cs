using DshUiClone.Core.Events;
using DshUiClone.Core.Models;

namespace DshUiClone.Core.Abstractions;

/// <summary>
/// 本地 UI 与逻辑层之间的唯一契约（进程内调用，无序列化、无端口）。
/// UI 只依赖本接口、DTO 与事件记录；换实现（真实后端 / 另一套 mock）时零改动 UI。
/// </summary>
public interface IHarnessBackend
{
    /// <summary>首屏一次性拉取：用户、工作区、模型、设置、活动工作区。</summary>
    Task<BootstrapDto> GetBootstrapAsync(CancellationToken ct = default);

    /// <summary>列出会话（workspaceId 为 null 时用默认工作区），按 UpdatedAt 倒序。</summary>
    Task<IReadOnlyList<SessionDto>> ListSessionsAsync(string? workspaceId = null, CancellationToken ct = default);

    /// <summary>新建会话；title 为空时用默认占位标题。</summary>
    Task<SessionDto> CreateSessionAsync(string? workspaceId = null, string? title = null, CancellationToken ct = default);

    /// <summary>打开会话：会话摘要 + 当前累计节点快照（流式中途返回部分文本）。</summary>
    Task<SessionDetailDto> GetSessionAsync(string sessionId, CancellationToken ct = default);

    /// <summary>重命名会话；标题为空或超过 200 字视为 BadRequest。</summary>
    Task<SessionDto> RenameSessionAsync(string sessionId, string title, CancellationToken ct = default);

    /// <summary>删除会话；运行中的轮次会被取消。</summary>
    Task DeleteSessionAsync(string sessionId, CancellationToken ct = default);

    /// <summary>
    /// 发送消息并开启一轮：立即返回轮次句柄，脚本在后台流式产出事件。
    /// 调用方拿到句柄后即可把 UserNode 落到列表，再订阅事件流，不会漏掉 turn.start。
    /// </summary>
    Task<TurnHandleDto> SendMessageAsync(string sessionId, string text, string? modelId = null, CancellationToken ct = default);

    /// <summary>
    /// 订阅一轮的事件流（由内部 Channel 驱动）。
    /// turnId 为 null 表示订阅该会话"当前进行中的轮次"，若没有进行中轮次则返回空流并正常结束（不抛异常）。
    /// 同一会话同一时刻只保留一个活动订阅：重复订阅会先取消前一个。ct 必须被尊重：取消即结束枚举。
    /// </summary>
    IAsyncEnumerable<BackendEvent> SubscribeEventsAsync(string sessionId, string? turnId = null, CancellationToken ct = default);

    /// <summary>停止生成（幂等：轮次已结束时静默成功）；脚本补发 turn.end(Stopped)。</summary>
    Task StopTurnAsync(string turnId, CancellationToken ct = default);

    /// <summary>提交审批决定；已处理 / 已超时 → ApprovalClosed，未知审批 → NotFound。</summary>
    Task ResolveApprovalAsync(string turnId, string approvalId, ApprovalDecision decision, CancellationToken ct = default);

    /// <summary>读取当前设置。</summary>
    Task<SettingsDto> GetSettingsAsync(CancellationToken ct = default);

    /// <summary>更新设置（校验：字号 10–22、模型存在、主题为合法枚举值）。</summary>
    Task<SettingsDto> UpdateSettingsAsync(SettingsPatch patch, CancellationToken ct = default);
}
