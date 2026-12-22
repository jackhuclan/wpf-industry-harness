using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace HmiBuilder.ViewModels;

/// <summary>
/// 轨迹轮次分组：第 N 轮 + 该轮下的轨迹条目集合，可折叠。
/// 轮次按用户消息切分：每个用户节点开启新一轮，其余节点归入当前轮。
/// </summary>
public partial class TraceTurnViewModel : ViewModelBase
{
    /// <summary>轮次序号（从 0 起）。</summary>
    public int Index { get; }

    /// <summary>轮次标题（第 N 轮）。</summary>
    public string Title { get; }

    /// <summary>本轮轨迹条目。</summary>
    public ObservableCollection<TraceEntryViewModel> Entries { get; } = [];

    /// <summary>是否展开本轮。</summary>
    [ObservableProperty]
    private bool _isExpanded = true;

    /// <summary>当前轨迹列宽（由 TraceViewModel 统一下发）。</summary>
    [ObservableProperty]
    private double _containerWidth = 720;

    /// <summary>构造。</summary>
    public TraceTurnViewModel(int index, string title)
    {
        Index = index;
        Title = title;
    }

    /// <summary>展开 / 折叠本轮。</summary>
    [RelayCommand]
    private void Toggle() => IsExpanded = !IsExpanded;
}
