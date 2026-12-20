using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DshUiClone.Core.Abstractions;
using DshUiClone.Core.Models;
using DshUiClone.Services;

namespace DshUiClone.ViewModels;

/// <summary>
/// 轨迹页 VM：读取当前会话节点快照，合成系统提示词 / 上下文注入项，
/// 按「一轮 = 一次用户提问 + 其后的响应」分组，提供统计、搜索过滤、展开与响应式列宽。
/// </summary>
public partial class TraceViewModel : ViewModelBase
{
    private readonly IHarnessBackend _backend;
    private readonly ChatViewModel _chat;
    private readonly SettingsCoordinator _settings;
    private readonly IClipboardService _clipboard;

    /// <summary>未过滤的全部轮次（搜索时在其上重建显示集合）。</summary>
    private List<TraceTurnViewModel> _allTurns = [];

    /// <summary>当前显示的轮次（可能经搜索过滤）。</summary>
    public ObservableCollection<TraceTurnViewModel> Turns { get; } = [];

    /// <summary>当前会话标题（无会话为 null）。</summary>
    [ObservableProperty]
    private string? _sessionTitle;

    /// <summary>是否正在加载轨迹。</summary>
    [ObservableProperty]
    private bool _isLoading;

    /// <summary>是否空态（无会话或无条目）。</summary>
    [ObservableProperty]
    private bool _isEmpty = true;

    /// <summary>顶部错误条文案。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _errorMessage;

    /// <summary>搜索关键词。</summary>
    [ObservableProperty]
    private string _searchText = string.Empty;

    /// <summary>轮次数。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatsText))]
    private int _turnCount;

    /// <summary>工具调用数。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatsText))]
    private int _toolCallCount;

    /// <summary>「输出」占比（0–1，用于顶部占比条）。</summary>
    [ObservableProperty]
    private double _outputShare = 1;

    /// <summary>「工具」占比（0–1）。</summary>
    [ObservableProperty]
    private double _toolShare;

    /// <summary>轨迹列宽（由 TraceView.SizeChanged 下发）。</summary>
    [ObservableProperty]
    private double _contentWidth = 880;

    /// <summary>占比条「输出」段宽度。</summary>
    [ObservableProperty]
    private double _outputBarWidth = 880;

    /// <summary>占比条「工具」段宽度。</summary>
    [ObservableProperty]
    private double _toolBarWidth;

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);
    public bool HasSearch => !string.IsNullOrWhiteSpace(SearchText);

    /// <summary>顶部统计文本（轮次数 / 工具调用数）。</summary>
    public string StatsText => string.Format(Copy.TraceStatsFormat, TurnCount, ToolCallCount);

    /// <summary>是否有会话（决定空态提示）。</summary>
    public bool HasSession => !string.IsNullOrWhiteSpace(SessionTitle);

    /// <summary>构造。</summary>
    public TraceViewModel(
        IHarnessBackend backend,
        ChatViewModel chat,
        SettingsCoordinator settings,
        IClipboardService clipboard)
    {
        _backend = backend;
        _chat = chat;
        _settings = settings;
        _clipboard = clipboard;
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();
    partial void OnSessionTitleChanged(string? value) => OnPropertyChanged(nameof(HasSession));

    /// <summary>加载当前会话轨迹（进入轨迹页 / 手动刷新时调用）。</summary>
    [RelayCommand]
    public async Task RefreshAsync()
    {
        string? sessionId = _chat.ActiveSessionId;
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            await OnUiAsync(Clear);
            return;
        }

        await OnUiAsync(() =>
        {
            IsLoading = true;
            ErrorMessage = null;
        });

        try
        {
            SessionDetailDto detail = await _backend.GetSessionAsync(sessionId);
            await OnUiAsync(() =>
            {
                SessionTitle = string.IsNullOrWhiteSpace(detail.Session.Title) ? Copy.Unnamed : detail.Session.Title;
                BuildTurns(detail);
                ApplyFilter();
                IsEmpty = Turns.Count == 0;
                IsLoading = false;
            });
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[trace] refresh failed: {ex.Message}");
            await OnUiAsync(() =>
            {
                ErrorMessage = ex.Message;
                IsLoading = false;
            });
        }
    }

    /// <summary>清空搜索。</summary>
    [RelayCommand]
    private void ClearSearch() => SearchText = string.Empty;

    /// <summary>计算列宽并下发给所有轮次与条目（TraceView.SizeChanged 调用）。</summary>
    public void SetColumnWidth(double viewportWidth)
    {
        if (viewportWidth <= 0)
        {
            return;
        }

        double content = Math.Min(Math.Clamp(viewportWidth * 0.9, 600.0, 1120.0), Math.Max(0.0, viewportWidth - 48.0));
        ContentWidth = content;
        UpdateBarWidths();
        foreach (TraceTurnViewModel turn in Turns)
        {
            turn.ContainerWidth = content;
            foreach (TraceEntryViewModel entry in turn.Entries)
            {
                entry.ContainerWidth = content;
            }
        }
    }

    private void Clear()
    {
        _allTurns = [];
        Turns.Clear();
        SessionTitle = null;
        SearchText = string.Empty;
        TurnCount = 0;
        ToolCallCount = 0;
        OutputShare = 1;
        ToolShare = 0;
        UpdateBarWidths();
        IsEmpty = true;
        IsLoading = false;
        ErrorMessage = null;
    }

    private void BuildTurns(SessionDetailDto detail)
    {
        _allTurns = [];
        IReadOnlyList<ChatNodeDto> nodes = detail.Nodes;
        if (nodes.Count == 0)
        {
            return;
        }

        string workspace = _chat.WorkspaceName;
        string model = _settings.Current.ModelId;
        string title = string.IsNullOrWhiteSpace(detail.Session.Title) ? Copy.Unnamed : detail.Session.Title;
        int toolCalls = 0;
        long outputChars = 0;
        long toolChars = 0;

        TraceTurnViewModel? current = null;
        bool firstUser = true;

        foreach (ChatNodeDto node in nodes)
        {
            if (node.Role == NodeRole.User)
            {
                current = new TraceTurnViewModel(_allTurns.Count, string.Format(Copy.TraceRoundFormat, _allTurns.Count))
                {
                    ContainerWidth = ContentWidth,
                };

                if (firstUser)
                {
                    // 会话起点：系统提示词（合成项，后端契约无对应节点）。
                    current.Entries.Add(new TraceEntryViewModel(
                        "trace_system",
                        TraceBadge.System,
                        Copy.TraceRoleSystem,
                        Copy.SystemPromptInitial,
                        detail.Session.UpdatedAt,
                        copyAsync: CopyTextAsync)
                    {
                        ContainerWidth = ContentWidth,
                    });
                    firstUser = false;
                }

                current.Entries.Add(new TraceEntryViewModel(
                    node.Id,
                    TraceBadge.User,
                    Copy.TraceRoleUser,
                    node.Text ?? string.Empty,
                    node.CreatedAt,
                    node.Status,
                    copyAsync: CopyTextAsync)
                {
                    ContainerWidth = ContentWidth,
                });

                // 用户消息后注入轨迹上下文（合成项）。
                AddContextEntries(current, detail.Session.UpdatedAt, title, workspace, model);
                _allTurns.Add(current);
                outputChars += (node.Text?.Length ?? 0);
                continue;
            }

            current ??= NewImplicitTurn();

            (TraceBadge badge, string badgeText, string text, string? detailText) = MapNode(node);
            if (node.Kind == NodeKind.Tool)
            {
                toolCalls++;
                toolChars += text.Length + (detailText?.Length ?? 0);
            }
            else
            {
                outputChars += text.Length + (detailText?.Length ?? 0);
            }

            current.Entries.Add(new TraceEntryViewModel(
                node.Id,
                badge,
                badgeText,
                text,
                node.CreatedAt,
                node.Status,
                detailText,
                CopyTextAsync)
            {
                ContainerWidth = ContentWidth,
            });
        }

        TurnCount = _allTurns.Count;
        ToolCallCount = toolCalls;
        long total = outputChars + toolChars;
        ToolShare = total == 0 ? 0 : (double)toolChars / total;
        OutputShare = 1 - ToolShare;
        UpdateBarWidths();
    }

    private void UpdateBarWidths()
    {
        OutputBarWidth = ContentWidth * OutputShare;
        ToolBarWidth = ContentWidth * ToolShare;
    }

    private TraceTurnViewModel NewImplicitTurn()
    {
        var turn = new TraceTurnViewModel(_allTurns.Count, string.Format(Copy.TraceRoundFormat, _allTurns.Count))
        {
            ContainerWidth = ContentWidth,
        };
        _allTurns.Add(turn);
        return turn;
    }

    private void AddContextEntries(TraceTurnViewModel turn, DateTimeOffset time, string title, string workspace, string model)
    {
        turn.Entries.Add(new TraceEntryViewModel(
            $"trace_ctx_session_{turn.Index}",
            TraceBadge.Context,
            Copy.TraceRoleContext,
            string.Format(Copy.ContextSessionReminderFormat, title, workspace, model),
            time,
            copyAsync: CopyTextAsync)
        {
            ContainerWidth = ContentWidth,
        });
        turn.Entries.Add(new TraceEntryViewModel(
            $"trace_ctx_skills_{turn.Index}",
            TraceBadge.Context,
            Copy.TraceRoleContext,
            Copy.ContextSkillsReminder,
            time,
            copyAsync: CopyTextAsync)
        {
            ContainerWidth = ContentWidth,
        });
    }

    private static (TraceBadge Badge, string BadgeText, string Text, string? Detail) MapNode(ChatNodeDto node)
    {
        return node.Kind switch
        {
            NodeKind.Reasoning => (TraceBadge.Reasoning, Copy.TraceRoleReasoning, node.Text ?? string.Empty, null),
            NodeKind.Tool => (TraceBadge.Tool, Copy.TraceTool, node.Tool?.Title ?? Copy.TraceTool, node.Text),
            NodeKind.Approval => (TraceBadge.Approval, Copy.TraceRoleApproval,
                node.Approval?.Headline ?? Copy.TraceRoleApproval, node.Approval?.Command),
            NodeKind.Error => (TraceBadge.Error, Copy.TraceRoleError,
                node.Error?.Message ?? Copy.TraceRoleError, node.Error?.Code),
            _ => (TraceBadge.Assistant, Copy.TraceRoleAssistant, node.Text ?? string.Empty, null),
        };
    }

    private void ApplyFilter()
    {
        Turns.Clear();
        string keyword = SearchText?.Trim() ?? string.Empty;

        if (keyword.Length == 0)
        {
            foreach (TraceTurnViewModel turn in _allTurns)
            {
                Turns.Add(turn);
            }

            SetColumnWidth(ContentWidth);
            return;
        }

        foreach (TraceTurnViewModel source in _allTurns)
        {
            List<TraceEntryViewModel> matched = source.Entries
                .Where(e => Contains(e.Text, keyword)
                            || Contains(e.Badge, keyword)
                            || (e.Detail is not null && Contains(e.Detail, keyword)))
                .ToList();

            if (matched.Count == 0)
            {
                continue;
            }

            var turn = new TraceTurnViewModel(source.Index, source.Title)
            {
                ContainerWidth = ContentWidth,
                IsExpanded = true,
            };
            foreach (TraceEntryViewModel entry in matched)
            {
                entry.ContainerWidth = ContentWidth;
                turn.Entries.Add(entry);
            }

            Turns.Add(turn);
        }

        SetColumnWidth(ContentWidth);
    }

    private static bool Contains(string text, string keyword)
    {
        return text.Contains(keyword, StringComparison.OrdinalIgnoreCase);
    }

    private async Task CopyTextAsync(string text)
    {
        await _clipboard.SetTextAsync(text);
    }
}
