using Avalonia;
using DshUiClone.Core.Models;

namespace DshUiClone.ViewModels;

/// <summary>错误行：红点 + 红色标题 + 灰色消息 + 右侧错误码。</summary>
public class ErrorRowViewModel : ChatNodeViewModel
{
    /// <summary>标题（默认「请求出错」）。</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>说明。</summary>
    public string Message { get; init; } = string.Empty;

    /// <summary>错误码（等宽显示）。</summary>
    public string? Code { get; init; }

    /// <summary>构造。</summary>
    public ErrorRowViewModel(string id, DateTimeOffset createdAt)
        : base(id, NodeKind.Error, createdAt, new Thickness(0, 12, 0, 12))
    {
    }
}
