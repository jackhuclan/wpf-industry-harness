using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DshUiClone.Core.Models;
using DshUiClone.Services;

namespace DshUiClone.ViewModels;

/// <summary>思考折叠行：过程行几何（24 高），展开后显示推理文本（13/24 secondary）。</summary>
public partial class ReasoningViewModel : ChatNodeViewModel
{
    /// <summary>思考文本（累计）。</summary>
    [ObservableProperty]
    private string _text = string.Empty;

    /// <summary>是否展开。</summary>
    [ObservableProperty]
    private bool _isExpanded;

    /// <summary>是否仍在思考（图标旋转）。</summary>
    [ObservableProperty]
    private bool _isRunning;

    /// <summary>折叠行标题。</summary>
    public string Header => Copy.Thinking;

    /// <summary>构造。</summary>
    public ReasoningViewModel(string id, DateTimeOffset createdAt)
        : base(id, NodeKind.Reasoning, createdAt, new Thickness(0, 0, 0, 4))
    {
    }

    /// <summary>展开 / 收起。</summary>
    [RelayCommand]
    private void Toggle()
    {
        IsExpanded = !IsExpanded;
    }
}
