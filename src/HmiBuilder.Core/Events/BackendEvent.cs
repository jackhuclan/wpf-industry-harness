using HmiBuilder.Core.Models;

namespace HmiBuilder.Core.Events;

/// <summary>进程内后端事件基类（Type 与源应用事件名一一对应）。</summary>
public abstract record BackendEvent(string Type);

/// <summary>一轮开始：助手锚点节点已创建。</summary>
public sealed record TurnStartEvent(string TurnId, string AssistantNodeId) : BackendEvent("turn.start");

/// <summary>思考块开始。</summary>
public sealed record ReasoningStartEvent(string NodeId) : BackendEvent("reasoning.start");

/// <summary>思考文本增量。</summary>
public sealed record ReasoningDeltaEvent(string NodeId, string Text) : BackendEvent("reasoning.delta");

/// <summary>助手正文增量。</summary>
public sealed record TextDeltaEvent(string NodeId, string Text) : BackendEvent("text.delta");

/// <summary>工具调用开始。</summary>
public sealed record ToolStartEvent(string NodeId, ToolInfoDto Tool) : BackendEvent("tool.start");

/// <summary>工具输出增量。</summary>
public sealed record ToolDeltaEvent(string NodeId, string Text) : BackendEvent("tool.delta");

/// <summary>工具调用结束。</summary>
public sealed record ToolEndEvent(string NodeId, NodeStatus Status, string? Output) : BackendEvent("tool.end");

/// <summary>审批请求（审批卡出现）。</summary>
public sealed record ApprovalRequestEvent(string NodeId, ApprovalDto Approval) : BackendEvent("approval.request");

/// <summary>审批决议（允许 / 拒绝 / 超时视为拒绝）。</summary>
public sealed record ApprovalResolvedEvent(string NodeId, string ApprovalId, ApprovalDecision Decision) : BackendEvent("approval.resolved");

/// <summary>一轮结束。</summary>
public sealed record TurnEndEvent(string TurnId, TurnEndStatus Status, int DurationMs, TokenUsageDto? Usage = null) : BackendEvent("turn.end");

/// <summary>运行期错误事件（脚本失败等，不抛异常）。</summary>
public sealed record ErrorEvent(string? NodeId, string Code, string Message) : BackendEvent("error");
