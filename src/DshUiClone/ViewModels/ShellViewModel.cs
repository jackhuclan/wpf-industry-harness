using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DshUiClone.Core.Abstractions;
using DshUiClone.Core.Errors;
using DshUiClone.Core.Models;
using DshUiClone.Services;

namespace DshUiClone.ViewModels;

/// <summary>响应式三档（窗口宽度）：≥1024 展开、<1024 收轨、<768 抽屉。</summary>
public enum LayoutTier
{
    Wide,
    Rail,
    Mobile,
}

/// <summary>
/// 壳层 VM：响应式布局（Tier / 侧栏宽度 / 抽屉）、主视图切换（聊天 ↔ 设置）、窗口标题与初始化。
/// </summary>
public partial class ShellViewModel : ViewModelBase
{
    private readonly IHarnessBackend _backend;
    private readonly SettingsCoordinator _coordinator;
    private readonly SidebarViewModel _sidebar;
    private readonly ChatViewModel? _chat;
    private readonly SettingsViewModel? _settingsVm;
    private readonly NuGetManagerViewModel? _nugetVm;
    private readonly TraceViewModel? _trace;
    private readonly ISettingsStore? _store;
    private readonly HmiTemplatePickerViewModel? _templatePicker;

    /// <summary>数据是否已就绪。</summary>
    [ObservableProperty]
    private bool _isReady;

    /// <summary>顶部错误条文案（未预期异常）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _errorMessage;

    /// <summary>当前响应式档位。</summary>
    [ObservableProperty]
    private LayoutTier _tier = LayoutTier.Wide;

    /// <summary>是否收成图标轨。</summary>
    [ObservableProperty]
    private bool _isRail;

    /// <summary>是否抽屉模式（<768）。</summary>
    [ObservableProperty]
    private bool _isMobile;

    /// <summary>侧栏是否在主网格占位（抽屉模式下不占位）。</summary>
    [ObservableProperty]
    private bool _isSidebarInFlow = true;

    /// <summary>侧栏列宽（280 / 56 / 0）。</summary>
    [ObservableProperty]
    private double _sidebarWidth = 280;

    /// <summary>窄屏抽屉是否打开。</summary>
    [ObservableProperty]
    private bool _isDrawerOpen;

    /// <summary>模板选择弹窗是否打开。</summary>
    [ObservableProperty]
    private bool _isTemplatePickerOpen;

    /// <summary>当前主视图（ChatViewModel / TraceViewModel / SettingsViewModel）。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChatActive))]
    [NotifyPropertyChangedFor(nameof(IsTraceActive))]
    [NotifyPropertyChangedFor(nameof(IsConversationView))]
    private object? _currentView;

    /// <summary>窗口标题（随会话标题变化）。</summary>
    [ObservableProperty]
    private string _windowTitle = Copy.AppName;

    /// <summary>是否有顶部错误。</summary>
    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    /// <summary>当前是否在对话视图（顶部 tab 选中态）。</summary>
    public bool IsChatActive => CurrentView is ChatViewModel;

    /// <summary>当前是否在轨迹视图（顶部 tab 选中态）。</summary>
    public bool IsTraceActive => CurrentView is TraceViewModel;

    /// <summary>是否显示顶部对话/轨迹 tab（设置页隐藏）。</summary>
    public bool IsConversationView => CurrentView is ChatViewModel or TraceViewModel;

    /// <summary>侧边栏 VM。</summary>
    public SidebarViewModel Sidebar => _sidebar;

    /// <summary>聊天 VM（T04 起非空）。</summary>
    public ChatViewModel? Chat => _chat;

    /// <summary>设置页 VM（T05 起非空）。</summary>
    public SettingsViewModel? Settings => _settingsVm;

    /// <summary>NuGet 包管理页 VM。</summary>
    public NuGetManagerViewModel? NuGetManager => _nugetVm;

    /// <summary>轨迹页 VM。</summary>
    public TraceViewModel? Trace => _trace;

    /// <summary>模板选择弹窗 VM。</summary>
    public HmiTemplatePickerViewModel? TemplatePicker => _templatePicker;

    /// <summary>构造（聊天 / 设置 VM 为可选参数，便于分阶段装配与测试）。</summary>
    public ShellViewModel(
        IHarnessBackend backend,
        SettingsCoordinator coordinator,
        SidebarViewModel sidebar,
        ChatViewModel? chat = null,
        SettingsViewModel? settings = null,
        ISettingsStore? store = null,
        TraceViewModel? trace = null,
        NuGetManagerViewModel? nuget = null,
        HmiTemplatePickerViewModel? templatePicker = null)
    {
        _backend = backend;
        _coordinator = coordinator;
        _sidebar = sidebar;
        _chat = chat;
        _settingsVm = settings;
        _store = store;
        _trace = trace;
        _nugetVm = nuget;
        _templatePicker = templatePicker;

        _sidebar.SessionSelected += OnSessionSelected;
        _sidebar.SessionDeleted += OnSessionDeleted;
        _sidebar.SettingsRequested += (_, _) => ShowSettingsCommand.Execute(null);
        _sidebar.NuGetRequested += (_, _) => ShowNuGetManagerCommand.Execute(null);
        _sidebar.CollapseRequested += (_, _) => ToggleSidebarCommand.Execute(null);
        if (_chat is not null)
        {
            _chat.SessionsChanged += OnChatSessionsChanged;
        }

        if (_settingsVm is not null)
        {
            _settingsVm.CloseRequested += (_, _) => ShowChatCommand.Execute(null);
            _settingsVm.TemplatePickerRequested += (_, _) => OpenTemplatePickerCommand.Execute(null);
        }

        if (_nugetVm is not null)
        {
            _nugetVm.CloseRequested += (_, _) => ShowChatCommand.Execute(null);
        }

        if (_templatePicker is not null)
        {
            _templatePicker.SelectionCompleted += OnTemplateSelectionCompleted;
        }
    }

    /// <summary>启动初始化：拉 bootstrap → 回灌本地外观设置 → 刷新侧栏 → 进入聊天视图。</summary>
    public async Task InitializeAsync()
    {
        try
        {
            ErrorMessage = null;
            BootstrapDto bootstrap = await _backend.GetBootstrapAsync();
            SettingsDto? local = _store?.Load();
            await _coordinator.InitializeAsync(local);
            await OnUiAsync(() =>
            {
                if (_chat is not null)
                {
                    _chat.WorkspaceName = bootstrap.Workspaces.FirstOrDefault()?.Name ?? Copy.Workspace;
                    _chat.Initialize(bootstrap.Models);
                }

                CurrentView = _chat;
                UpdateWindowTitle();
            });
            await _sidebar.RefreshAsync();
            await OnUiAsync(() => IsReady = true);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine($"[shell] initialize failed: {ex}");
            await OnUiAsync(() =>
            {
                ErrorMessage = ex.Message;
                IsReady = true;
            });
        }
    }

    /// <summary>窗口宽度变化：按三档重算侧栏形态（由 MainWindow.SizeChanged 调用）。</summary>
    public void OnWindowWidthChanged(double width)
    {
        if (width <= 0)
        {
            return;
        }

        if (width < 768)
        {
            Tier = LayoutTier.Mobile;
            IsMobile = true;
            IsRail = true;
            IsSidebarInFlow = false;
            SidebarWidth = 0;
            _sidebar.IsRail = false;
            IsDrawerOpen = false;
        }
        else if (width < 1024)
        {
            Tier = LayoutTier.Rail;
            IsMobile = false;
            IsRail = true;
            IsSidebarInFlow = true;
            SidebarWidth = 56;
            _sidebar.IsRail = true;
            IsDrawerOpen = false;
        }
        else
        {
            Tier = LayoutTier.Wide;
            IsMobile = false;
            IsRail = false;
            IsSidebarInFlow = true;
            SidebarWidth = 280;
            _sidebar.IsRail = false;
            IsDrawerOpen = false;
        }
    }

    /// <summary>返回聊天视图。</summary>
    [RelayCommand]
    private void ShowChat()
    {
        if (_chat is not null)
        {
            CurrentView = _chat;
        }

        UpdateWindowTitle();
    }

    /// <summary>切换到轨迹页（刷新当前会话轨迹）。</summary>
    [RelayCommand]
    private async Task ShowTraceAsync()
    {
        if (_trace is null)
        {
            return;
        }

        IsDrawerOpen = false;
        CurrentView = _trace;
        await _trace.RefreshAsync();
        UpdateWindowTitle();
    }

    /// <summary>切换到设置页。</summary>
    [RelayCommand]
    private void ShowSettings()
    {
        if (_settingsVm is null)
        {
            return;
        }

        IsDrawerOpen = false;
        CurrentView = _settingsVm;
        _ = _settingsVm.RefreshAsync();
    }

    /// <summary>切换到 NuGet 包管理页。</summary>
    [RelayCommand]
    private void ShowNuGetManager()
    {
        if (_nugetVm is null)
        {
            return;
        }

        IsDrawerOpen = false;
        CurrentView = _nugetVm;
        _ = _nugetVm.RefreshAsync();
    }

    /// <summary>新建会话（快捷键 Ctrl/Meta+N 绑定）。</summary>
    [RelayCommand]
    private async Task NewSessionAsync()
    {
        IsDrawerOpen = false;
        await _sidebar.CreateSessionAsync();
    }

    /// <summary>
    /// 打开模板选择弹窗（供设置页模板分区或 Agent 需求编排层调用）。
    /// 弹窗以模态形式覆盖在当前视图之上，客户点选后通过 <see cref="TemplateSelected"/> 事件回传模板 Id。
    /// </summary>
    [RelayCommand]
    private void OpenTemplatePicker()
    {
        if (_templatePicker is null)
        {
            return;
        }

        _templatePicker.Reload();
        IsTemplatePickerOpen = true;
    }

    /// <summary>关闭模板选择弹窗。</summary>
    [RelayCommand]
    private void CloseTemplatePicker()
    {
        IsTemplatePickerOpen = false;
    }

    /// <summary>模板选择完成事件：携带选定的模板 Id（null 表示跳过/取消，采用默认模板）。</summary>
    public event EventHandler<string?>? TemplateSelected;

    private void OnTemplateSelectionCompleted(object? sender, string? templateId)
    {
        IsTemplatePickerOpen = false;
        TemplateSelected?.Invoke(this, templateId);
    }

    /// <summary>侧栏展开 / 收轨 / 抽屉开关。</summary>
    [RelayCommand]
    private void ToggleSidebar()
    {
        if (IsMobile)
        {
            IsDrawerOpen = !IsDrawerOpen;
            return;
        }

        IsSidebarInFlow = true;
        IsRail = !IsRail;
        _sidebar.IsRail = IsRail;
        SidebarWidth = IsRail ? 56 : 280;
    }

    /// <summary>窄屏抽屉开关。</summary>
    [RelayCommand]
    private void ToggleDrawer()
    {
        IsDrawerOpen = !IsDrawerOpen;
    }

    private async void OnSessionSelected(object? sender, SessionRowViewModel row)
    {
        IsDrawerOpen = false;
        if (_chat is not null)
        {
            await _chat.SelectSessionAsync(row.Id);
        }

        UpdateWindowTitle();
    }

    private async void OnSessionDeleted(object? sender, SessionRowViewModel row)
    {
        if (_chat is not null && string.Equals(_chat.ActiveSessionId, row.Id, StringComparison.Ordinal))
        {
            await _chat.SelectSessionAsync(null);
        }

        UpdateWindowTitle();
    }

    private async void OnChatSessionsChanged(object? sender, EventArgs e)
    {
        await _sidebar.RefreshAsync(_chat?.ActiveSessionId);
        await OnUiAsync(() =>
        {
            if (_chat is not null)
            {
                SessionRowViewModel? selected = _sidebar.Sessions.FirstOrDefault(r => string.Equals(r.Id, _chat.ActiveSessionId, StringComparison.Ordinal));
                if (selected is not null && !string.IsNullOrWhiteSpace(selected.Title))
                {
                    _chat.ActiveSessionTitle = selected.Title;
                }
            }

            UpdateWindowTitle();
        });
    }

    private void UpdateWindowTitle()
    {
        if (CurrentView is TraceViewModel)
        {
            string? traceSession = _trace?.SessionTitle;
            WindowTitle = string.IsNullOrWhiteSpace(traceSession)
                ? string.Format(Copy.WindowTitleFormat, Copy.Trace, Copy.AppName)
                : string.Format(Copy.WindowTitleFormat, traceSession, Copy.AppName);
            return;
        }

        string? sessionTitle = _chat?.ActiveSessionTitle;
        WindowTitle = string.IsNullOrWhiteSpace(sessionTitle)
            ? Copy.AppName
            : string.Format(Copy.WindowTitleFormat, sessionTitle, Copy.AppName);
    }
}
