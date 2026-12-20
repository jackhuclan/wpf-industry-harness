using System.Threading.Channels;
using DshUiClone.Core.Events;
using DshUiClone.Core.Models;

namespace DshUiClone.Core.DeepSeek;

/// <summary>单个会话的内存状态（真实 DeepSeek 后端）。</summary>
internal sealed class DeepSeekSessionState
{
    public required string Id { get; init; }

    public string Title { get; set; } = "新会话";

    public required string WorkspaceId { get; init; }

    public SessionStatus Status { get; set; } = SessionStatus.Idle;

    public DateTimeOffset UpdatedAt { get; set; }

    public List<ChatNodeDto> Nodes { get; } = [];

    public DeepSeekTurnState? CurrentTurn { get; set; }
}

/// <summary>单轮状态：事件通道、停止信号与执行器。</summary>
internal sealed class DeepSeekTurnState
{
    public required string TurnId { get; init; }

    public required string AssistantNodeId { get; init; }

    public required string ModelId { get; init; }

    public required Channel<BackendEvent> Channel { get; init; }

    public required CancellationTokenSource StopCts { get; init; }

    public required DeepSeekTurnRunner Runner { get; init; }

    public Task RunTask { get; set; } = Task.CompletedTask;
}
