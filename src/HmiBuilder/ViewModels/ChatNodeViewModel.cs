using Avalonia;
using HmiBuilder.Core.Models;

namespace HmiBuilder.ViewModels;

/// <summary>
/// 聊天节点 VM 基类：节点 Id / 类别 / 时间 / 流内边距 / 列宽（子类按列宽计算气泡或内容宽度）。
/// </summary>
public abstract class ChatNodeViewModel : ViewModelBase
{
    private double _containerWidth;

    /// <summary>节点 Id（与后端事件 NodeId 对应）。</summary>
    public string Id { get; }

    /// <summary>节点类别。</summary>
    public NodeKind Kind { get; }

    /// <summary>创建时间。</summary>
    public DateTimeOffset CreatedAt { get; }

    /// <summary>消息时间文本（本地时区 HH:mm，12/18 元信息行使用）。</summary>
    public string TimeText => CreatedAt.ToLocalTime().ToString("HH:mm");

    /// <summary>流内边距（由具体节点类型给出；模板绑定到根容器）。</summary>
    public Thickness Margin { get; protected set; }

    /// <summary>当前聊天列宽（由 ChatViewModel.SetColumnWidth 统一下发）。</summary>
    public double ContainerWidth
    {
        get => _containerWidth;
        set
        {
            if (SetProperty(ref _containerWidth, value))
            {
                OnContainerWidthChanged(value);
            }
        }
    }

    /// <summary>构造。</summary>
    protected ChatNodeViewModel(string id, NodeKind kind, DateTimeOffset createdAt, Thickness margin = default)
    {
        Id = id;
        Kind = kind;
        CreatedAt = createdAt;
        Margin = margin;
    }

    /// <summary>列宽变化通知（子类按需重算派生宽度）。</summary>
    protected virtual void OnContainerWidthChanged(double width)
    {
    }
}
