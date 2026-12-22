using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DshUiClone.Core.Abstractions;
using DshUiClone.Core.Errors;
using DshUiClone.Core.Models;
using DshUiClone.Services;

namespace DshUiClone.ViewModels;

/// <summary>侧边栏 VM：会话列表、新建 / 选择 / 删除、设置入口与图标轨切换标记。</summary>
public partial class SidebarViewModel : ViewModelBase
{
    private readonly IHarnessBackend _backend;

    /// <summary>是否空列表（显示「暂无会话」）。</summary>
    [ObservableProperty]
    private bool _isEmpty = true;

    /// <summary>是否 56px 图标轨（由 Shell 按窗口宽度同步）。</summary>
    [ObservableProperty]
    private bool _isRail;

    /// <summary>会话行集合。</summary>
    public ObservableCollection<SessionRowViewModel> Sessions { get; } = [];

    /// <summary>当前选中会话 Id。</summary>
    public string? SelectedId { get; private set; }

    /// <summary>会话被选中（Shell 监听以切换聊天视图）。</summary>
    public event EventHandler<SessionRowViewModel>? SessionSelected;

    /// <summary>当前选中会话被删除（Shell 监听到回 Hero）。</summary>
    public event EventHandler<SessionRowViewModel>? SessionDeleted;

    /// <summary>点击「设置」行。</summary>
    public event EventHandler? SettingsRequested;

    /// <summary>点击「NuGet 包」行。</summary>
    public event EventHandler? NuGetRequested;

    /// <summary>列表发生增删改。</summary>
    public event EventHandler? SessionsMutated;

    /// <summary>点击品牌行「收起侧边栏」（Shell 监听并切换轨 / 抽屉）。</summary>
    public event EventHandler? CollapseRequested;

    /// <summary>构造。</summary>
    public SidebarViewModel(IHarnessBackend backend)
    {
        _backend = backend;
    }

    /// <summary>重新拉取会话列表（按 UpdatedAt 倒序）；selectedId 非空时同步选中。</summary>
    public async Task RefreshAsync(string? selectedId = null)
    {
        try
        {
            IReadOnlyList<SessionDto> list = await _backend.ListSessionsAsync();
            await OnUiAsync(() =>
            {
                if (selectedId is not null)
                {
                    SelectedId = selectedId;
                }

                Sessions.Clear();
                DateTimeOffset now = DateTimeOffset.Now;
                foreach (SessionDto session in list)
                {
                    Sessions.Add(CreateRow(session, now));
                }

                IsEmpty = Sessions.Count == 0;
                SessionsMutated?.Invoke(this, EventArgs.Empty);
            });
        }
        catch (HarnessException ex)
        {
            Trace.WriteLine($"[sidebar] refresh failed: {ex.Message}");
        }
    }

    /// <summary>新建会话并选中（502 兜底：失败只记 Trace）。</summary>
    public async Task CreateSessionAsync()
    {
        try
        {
            SessionDto session = await _backend.CreateSessionAsync();
            await OnUiAsync(() =>
            {
                foreach (SessionRowViewModel existing in Sessions)
                {
                    existing.IsSelected = false;
                }

                SelectedId = session.Id;
                SessionRowViewModel row = CreateRow(session, DateTimeOffset.Now);
                row.IsSelected = true;
                Sessions.Insert(0, row);
                IsEmpty = false;
                SessionsMutated?.Invoke(this, EventArgs.Empty);
                SessionSelected?.Invoke(this, row);
            });
        }
        catch (HarnessException ex)
        {
            Trace.WriteLine($"[sidebar] create failed: {ex.Message}");
        }
    }

    /// <summary>选中某行（先更新选中态，再通知 Shell 切换聊天）。</summary>
    public async Task SelectSessionAsync(SessionRowViewModel row)
    {
        await OnUiAsync(() =>
        {
            SelectedId = row.Id;
            foreach (SessionRowViewModel existing in Sessions)
            {
                existing.IsSelected = ReferenceEquals(existing, row);
            }

            SessionSelected?.Invoke(this, row);
        });
    }

    /// <summary>删除某行；若删掉的是当前选中会话，额外通知 SessionDeleted。</summary>
    public async Task DeleteSessionAsync(SessionRowViewModel row)
    {
        try
        {
            await _backend.DeleteSessionAsync(row.Id);
            await OnUiAsync(() =>
            {
                bool wasSelected = string.Equals(SelectedId, row.Id, StringComparison.Ordinal);
                Sessions.Remove(row);
                IsEmpty = Sessions.Count == 0;
                if (wasSelected)
                {
                    SelectedId = null;
                }

                SessionsMutated?.Invoke(this, EventArgs.Empty);
                if (wasSelected)
                {
                    SessionDeleted?.Invoke(this, row);
                }
            });
        }
        catch (HarnessException ex)
        {
            Trace.WriteLine($"[sidebar] delete failed: {ex.Message}");
        }
    }

    /// <summary>新建会话命令（侧栏按钮使用）。</summary>
    [RelayCommand]
    private async Task NewSessionAsync()
    {
        await CreateSessionAsync();
    }

    /// <summary>点击收起按钮。</summary>
    [RelayCommand]
    private void CollapseSidebar()
    {
        CollapseRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>点击设置行。</summary>
    [RelayCommand]
    private void OpenSettings()
    {
        SettingsRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>点击 NuGet 包行。</summary>
    [RelayCommand]
    private void OpenNuGet()
    {
        NuGetRequested?.Invoke(this, EventArgs.Empty);
    }

    private SessionRowViewModel CreateRow(SessionDto session, DateTimeOffset now)
    {
        string title = string.IsNullOrWhiteSpace(session.Title) ? Copy.Unnamed : session.Title;
        return new SessionRowViewModel(session.Id, title, FormatTime(session.UpdatedAt, now), SelectSessionAsync, DeleteSessionAsync)
        {
            IsSelected = string.Equals(SelectedId, session.Id, StringComparison.Ordinal),
        };
    }

    private static string FormatTime(DateTimeOffset updatedAt, DateTimeOffset now)
    {
        DateTimeOffset local = updatedAt.ToLocalTime();
        DateTimeOffset nowLocal = now.ToLocalTime();
        if (local.Date == nowLocal.Date)
        {
            return local.ToString("HH:mm");
        }

        if (local.Date == nowLocal.Date.AddDays(-1))
        {
            return Copy.Yesterday;
        }

        return local.ToString("MM/dd");
    }
}
