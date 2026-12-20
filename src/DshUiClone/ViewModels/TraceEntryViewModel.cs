using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DshUiClone.Core.Models;
using DshUiClone.Services;

namespace DshUiClone.ViewModels;

/// <summary>轨迹条目的角色标签（决定徽章着色与语义）。</summary>
public enum TraceBadge
{
    System,
    User,
    Context,
    Assistant,
    Reasoning,
    Tool,
    Approval,
    Error,
}

/// <summary>
/// 轨迹中的单条记录：角色徽章 + 文本 + 时间 + 状态 + 可选补充信息（工具输出 / 审批命令）。
/// 数据与 <see cref="ChatNodeDto"/> 对齐；系统提示词与上下文注入为轨迹层合成项（后端契约无对应节点）。
/// </summary>
public partial class TraceEntryViewModel : ViewModelBase
{
    private readonly Func<string, Task>? _copyAsync;

    /// <summary>条目 Id（与后端节点 Id 对应；合成项有固定前缀）。</summary>
    public string Id { get; }

    /// <summary>角色标签枚举。</summary>
    public TraceBadge BadgeKind { get; }

    /// <summary>徽章显示文本。</summary>
    public string Badge { get; }

    /// <summary>创建时间。</summary>
    public DateTimeOffset CreatedAt { get; }

    /// <summary>行尾时间文本（HH:mm:ss）。</summary>
    public string TimeText => CreatedAt.ToLocalTime().ToString("HH:mm:ss");

    /// <summary>节点执行状态（工具 / 审批节点有值）。</summary>
    public NodeStatus? Status { get; }

    /// <summary>补充信息（工具输出 / 审批命令等，可选）。</summary>
    public string? Detail { get; }

    public bool IsSystem => BadgeKind == TraceBadge.System;
    public bool IsUser => BadgeKind == TraceBadge.User;
    public bool IsContext => BadgeKind == TraceBadge.Context;
    public bool IsAssistant => BadgeKind == TraceBadge.Assistant;
    public bool IsReasoning => BadgeKind == TraceBadge.Reasoning;
    public bool IsTool => BadgeKind == TraceBadge.Tool;
    public bool IsApproval => BadgeKind == TraceBadge.Approval;
    public bool IsError => BadgeKind == TraceBadge.Error;
    public bool HasDetail => !string.IsNullOrWhiteSpace(Detail);

    /// <summary>正文是否超过单行预览阈值（决定是否显示展开按钮）。</summary>
    public bool IsLongText => !string.IsNullOrEmpty(Text)
        && (Text.Length > 72 || Text.Contains('\n') || Text.Contains('\r'));

    /// <summary>是否展开全文（长文本默认折叠为单行预览）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToggleLabel))]
    private bool _isExpanded;

    /// <summary>展开 / 折叠按钮文案。</summary>
    public string ToggleLabel => IsExpanded ? Copy.TraceCollapse : Copy.TraceExpand;

    /// <summary>条目正文。</summary>
    [ObservableProperty]
    private string _text;

    /// <summary>当前轨迹列宽（由 TraceViewModel 统一下发）。</summary>
    [ObservableProperty]
    private double _containerWidth = 720;

    /// <summary>构造。</summary>
    public TraceEntryViewModel(
        string id,
        TraceBadge badgeKind,
        string badge,
        string text,
        DateTimeOffset createdAt,
        NodeStatus? status = null,
        string? detail = null,
        Func<string, Task>? copyAsync = null)
    {
        Id = id;
        BadgeKind = badgeKind;
        Badge = badge;
        _text = text;
        CreatedAt = createdAt;
        Status = status;
        Detail = detail;
        _copyAsync = copyAsync;
    }

    /// <summary>展开 / 折叠全文。</summary>
    [RelayCommand]
    private void Toggle() => IsExpanded = !IsExpanded;

    /// <summary>复制正文（复用剪贴板服务）。</summary>
    [RelayCommand]
    private async Task CopyAsync()
    {
        if (_copyAsync is not null)
        {
            await _copyAsync(Text);
        }
    }
}
