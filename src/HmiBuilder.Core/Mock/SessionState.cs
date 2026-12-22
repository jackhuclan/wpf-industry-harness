using System.Threading.Channels;
using HmiBuilder.Core.Events;
using HmiBuilder.Core.Models;

namespace HmiBuilder.Core.Mock;

/// <summary>单个会话的内存状态（节点列表与当前轮次）。</summary>
internal sealed class SessionState
{
    public required string Id { get; init; }

    public string Title { get; set; } = MockSeed.DefaultTitle;

    public required string WorkspaceId { get; init; }

    public SessionStatus Status { get; set; } = SessionStatus.Idle;

    public DateTimeOffset UpdatedAt { get; set; }

    public List<ChatNodeDto> Nodes { get; } = [];

    public int TurnIndex { get; set; }

    public TurnState? CurrentTurn { get; set; }
}

/// <summary>单轮的状态：事件通道、停止信号与执行器。</summary>
internal sealed class TurnState
{
    public required string TurnId { get; init; }

    public required string AssistantNodeId { get; init; }

    public required string FirstUserText { get; init; }

    public required string ModelId { get; init; }

    public required Channel<BackendEvent> Channel { get; init; }

    public required CancellationTokenSource StopCts { get; init; }

    public required TurnRunner Runner { get; init; }

    public Task RunTask { get; set; } = Task.CompletedTask;
}
