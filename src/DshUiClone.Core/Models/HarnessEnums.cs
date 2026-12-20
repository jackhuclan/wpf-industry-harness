namespace DshUiClone.Core.Models;

/// <summary>会话运行状态。</summary>
public enum SessionStatus
{
    Idle,
    Running,
}

/// <summary>消息节点归属角色。</summary>
public enum NodeRole
{
    User,
    Assistant,
}

/// <summary>消息节点类别（决定 UI 呈现形态）。</summary>
public enum NodeKind
{
    Text,
    Reasoning,
    Tool,
    Approval,
    Error,
}

/// <summary>工具 / 审批节点的执行状态。</summary>
public enum NodeStatus
{
    Running,
    Done,
    Error,
}

/// <summary>审批风险级别（决定提示条颜色）。</summary>
public enum ApprovalRisk
{
    Normal,
    Warn,
}

/// <summary>审批决定。</summary>
public enum ApprovalDecision
{
    Allow,
    AllowOnce,
    Deny,
}

/// <summary>一轮对话的结束状态。</summary>
public enum TurnEndStatus
{
    Done,
    Stopped,
    Error,
}

/// <summary>主题模式（System 跟随系统）。</summary>
public enum ThemeMode
{
    Light,
    Dark,
    System,
}
