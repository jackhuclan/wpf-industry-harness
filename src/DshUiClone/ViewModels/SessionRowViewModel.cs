using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace DshUiClone.ViewModels;

/// <summary>侧栏会话行：标题 / 时间文本 / 选中态 / 选择与删除命令（命令通过构造回调注入）。</summary>
public partial class SessionRowViewModel : ViewModelBase
{
    private readonly Func<SessionRowViewModel, Task> _select;
    private readonly Func<SessionRowViewModel, Task> _delete;

    /// <summary>会话 Id。</summary>
    public string Id { get; }

    /// <summary>显示标题。</summary>
    [ObservableProperty]
    private string _title;

    /// <summary>行尾时间文本（HH:mm / 昨天 / MM/dd）。</summary>
    [ObservableProperty]
    private string _timeText;

    /// <summary>是否选中（hover 与 selected 同底）。</summary>
    [ObservableProperty]
    private bool _isSelected;

    /// <summary>构造。</summary>
    public SessionRowViewModel(string id, string title, string timeText, Func<SessionRowViewModel, Task> select, Func<SessionRowViewModel, Task> delete)
    {
        Id = id;
        _title = title;
        _timeText = timeText;
        _select = select;
        _delete = delete;
    }

    /// <summary>点击行 → 选中并切换会话。</summary>
    [RelayCommand]
    private async Task SelectAsync()
    {
        await _select(this);
    }

    /// <summary>点击删除 → 删除会话。</summary>
    [RelayCommand]
    private async Task DeleteAsync()
    {
        await _delete(this);
    }
}
