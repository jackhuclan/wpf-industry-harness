using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HmiBuilder.Core.Models;

namespace HmiBuilder.ViewModels;

/// <summary>工具调用折叠行：运行中图标旋转，完成转 success 绿，失败转 error 红；展开显示参数 / 输出。</summary>
public partial class ToolCallViewModel : ChatNodeViewModel
{
    /// <summary>执行状态（驱动 IsRunning / IsDone / IsError）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRunning))]
    [NotifyPropertyChangedFor(nameof(IsDone))]
    [NotifyPropertyChangedFor(nameof(IsError))]
    private NodeStatus _status = NodeStatus.Running;

    /// <summary>工具输出（累计）。</summary>
    [ObservableProperty]
    private string _output = string.Empty;

    /// <summary>是否展开参数 / 输出。</summary>
    [ObservableProperty]
    private bool _isExpanded;

    /// <summary>工具名（read_file / run_command）。</summary>
    public string ToolName { get; }

    /// <summary>折叠行标题。</summary>
    public string Title { get; }

    /// <summary>参数预览。</summary>
    public string ArgsPreview { get; }

    /// <summary>是否运行中。</summary>
    public bool IsRunning => Status == NodeStatus.Running;

    /// <summary>是否完成。</summary>
    public bool IsDone => Status == NodeStatus.Done;

    /// <summary>是否失败。</summary>
    public bool IsError => Status == NodeStatus.Error;

    /// <summary>构造。</summary>
    public ToolCallViewModel(string id, ToolInfoDto tool, DateTimeOffset createdAt)
        : base(id, NodeKind.Tool, createdAt, new Thickness(0, 0, 0, 4))
    {
        ToolName = tool.Name;
        Title = tool.Title;
        ArgsPreview = tool.ArgsPreview ?? string.Empty;
    }

    /// <summary>展开 / 收起。</summary>
    [RelayCommand]
    private void Toggle()
    {
        IsExpanded = !IsExpanded;
    }
}
