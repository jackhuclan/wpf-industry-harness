using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using HmiBuilder.Core.Abstractions;
using HmiBuilder.Core.Errors;
using HmiBuilder.Core.Events;
using HmiBuilder.Core.Models;
using HmiBuilder.Services;

namespace HmiBuilder.ViewModels;

/// <summary>
/// 聊天主逻辑：会话切换、发送 / 停止 / 重试、事件泵（UI 线程 ApplyEvent）、节点集合、列宽计算。
/// </summary>
public partial class ChatViewModel : ViewModelBase
{
    private readonly IHarnessBackend _backend;
    private readonly SettingsCoordinator _settings;
    private readonly IClipboardService _clipboard;
    private AssistantMessageViewModel? _anchor;
    private string? _activeTurnId;
    private CancellationTokenSource? _pumpCts;
    private int _pumpGeneration;

    /// <summary>当前会话的消息节点（有序渲染源）。</summary>
    public ObservableCollection<ChatNodeViewModel> Nodes { get; } = [];

    /// <summary>输入卡 VM。</summary>
    public ComposerViewModel Composer { get; }

    /// <summary>运行态 VM（计时 + shimmer）。</summary>
    public RunningStatusViewModel Running { get; } = new();

    /// <summary>当前会话 Id（null 表示无会话 → Hero）。</summary>
    [ObservableProperty]
    private string? _activeSessionId;

    /// <summary>当前会话标题。</summary>
    [ObservableProperty]
    private string? _activeSessionTitle;

    /// <summary>标题栏显示文本（无会话时为产品名）。</summary>
    [ObservableProperty]
    private string _headerTitle = Copy.AppName;

    /// <summary>当前工作区名（Hero 工作区行）。</summary>
    [ObservableProperty]
    private string _workspaceName = Copy.Workspace;

    /// <summary>是否空态（Hero）。</summary>
    [ObservableProperty]
    private bool _isEmpty = true;

    /// <summary>是否有进行中的轮次。</summary>
    [ObservableProperty]
    private bool _isRunning;

    /// <summary>是否正在提交发送。</summary>
    [ObservableProperty]
    private bool _isSending;

    /// <summary>输入卡下方行内错误提示。</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _errorMessage;

    /// <summary>是否有行内错误。</summary>
    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    /// <summary>聊天列宽（clamp(680, 64% 视口, 880) 且不超过 视口-64）。</summary>
    [ObservableProperty]
    private double _contentWidth = 880;

    /// <summary>输入卡宽度（列宽 + 32 且不超过 视口-32）。</summary>
    [ObservableProperty]
    private double _composerWidth = 912;

    /// <summary>一轮结束 / 会话标题变化后通知壳刷新侧栏与窗口标题。</summary>
    public event EventHandler? SessionsChanged;

    /// <summary>构造。</summary>
    public ChatViewModel(IHarnessBackend backend, SettingsCoordinator settings, IClipboardService clipboard)
    {
        _backend = backend;
        _settings = settings;
        _clipboard = clipboard;
        Composer = new ComposerViewModel(settings, SendAsync, StopAsync);
        _settings.Changed += (_, _) => OnUi(() => Composer.SelectedModelId = _settings.Current.ModelId);
    }

    /// <summary>初始化模型列表（bootstrap 后调用）。</summary>
    public void Initialize(IReadOnlyList<ModelDto> models)
    {
        OnUi(() =>
        {
            Composer.SelectedModelId = _settings.Current.ModelId;
            Composer.SetModels(models);
        });
    }

    partial void OnActiveSessionTitleChanged(string? value)
    {
        HeaderTitle = string.IsNullOrWhiteSpace(value) ? Copy.AppName : value;
    }

    /// <summary>计算列宽并下发给所有节点（ChatView.SizeChanged 调用）。</summary>
    public void SetColumnWidth(double viewportWidth)
    {
        if (viewportWidth <= 0)
        {
            return;
        }

        double content = Math.Min(Math.Clamp(viewportWidth * 0.64, 680.0, 880.0), Math.Max(0.0, viewportWidth - 64.0));
        double composer = Math.Min(content + 32.0, Math.Max(0.0, viewportWidth - 32.0));
        ContentWidth = content;
        ComposerWidth = composer;
        foreach (ChatNodeViewModel node in Nodes)
        {
            node.ContainerWidth = content;
        }
    }

    /// <summary>切换到指定会话（null → 回 Hero）。</summary>
    public async Task SelectSessionAsync(string? sessionId)
    {
        CancelPump();
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            await OnUiAsync(ClearToHero);
            return;
        }

        try
        {
            SessionDetailDto detail = await _backend.GetSessionAsync(sessionId);
            await OnUiAsync(() =>
            {
                ActiveSessionId = detail.Session.Id;
                ActiveSessionTitle = string.IsNullOrWhiteSpace(detail.Session.Title) ? Copy.Unnamed : detail.Session.Title;
                Nodes.Clear();
                _anchor = null;
                _activeTurnId = null;
                ErrorMessage = null;
                foreach (ChatNodeDto node in detail.Nodes)
                {
                    Nodes.Add(CreateNodeViewModel(node));
                }

                _anchor = Nodes.OfType<AssistantMessageViewModel>().LastOrDefault();
                UpdateLatestFlags();
                IsEmpty = Nodes.Count == 0;
                Composer.IsHero = IsEmpty;
                if (detail.Session.Status == SessionStatus.Running)
                {
                    IsRunning = true;
                    Composer.IsRunning = true;
                    Running.Start();
                    StartEventPump(detail.Session.Id, null);
                }
                else
                {
                    IsRunning = false;
                    Composer.IsRunning = false;
                    Running.Stop();
                }
            });
        }
        catch (HarnessException ex)
        {
            await OnUiAsync(() =>
            {
                ClearToHero();
                ErrorMessage = ex.Message;
            });
        }
    }

    /// <summary>发送消息：必要时先创建会话，随后开启事件泵。</summary>
    public async Task SendAsync(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || IsRunning || IsSending)
        {
            return;
        }

        ErrorMessage = null;
        IsSending = true;
        Composer.IsSending = true;
        try
        {
            string sessionId = ActiveSessionId ?? await EnsureSessionAsync();
            TurnHandleDto handle = await _backend.SendMessageAsync(sessionId, text, _settings.Current.ModelId);
            await OnUiAsync(() =>
            {
                var bubble = new UserMessageViewModel(handle.UserNode.Id, handle.UserNode.CreatedAt, CopyTextAsync)
                {
                    Text = text,
                    ContainerWidth = ContentWidth,
                };
                Nodes.Add(bubble);
                Composer.ClearText();
                IsEmpty = false;
                Composer.IsHero = false;
                _activeTurnId = handle.TurnId;
            });
            StartEventPump(sessionId, handle.TurnId);
        }
        catch (HarnessException ex)
        {
            ErrorMessage = ex.Message;
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            await OnUiAsync(() =>
            {
                IsSending = false;
                Composer.IsSending = false;
            });
        }
    }

    /// <summary>停止当前轮次（服务端补发 turn.end(Stopped)）。</summary>
    public async Task StopAsync()
    {
        string? turnId = _activeTurnId;
        if (turnId is null)
        {
            return;
        }

        try
        {
            await _backend.StopTurnAsync(turnId);
        }
        catch (HarnessException ex)
        {
            Trace.WriteLine($"[chat] stop ignored: {ex.Message}");
        }
    }

    /// <summary>重试：用该节点之前最近的用户消息重发。</summary>
    public async Task RetryAsync(string nodeId)
    {
        int index = -1;
        for (int i = 0; i < Nodes.Count; i++)
        {
            if (string.Equals(Nodes[i].Id, nodeId, StringComparison.Ordinal))
            {
                index = i;
                break;
            }
        }

        if (index < 0)
        {
            return;
        }

        string? text = null;
        for (int i = index; i >= 0; i--)
        {
            if (Nodes[i] is UserMessageViewModel user && !string.IsNullOrWhiteSpace(user.Text))
            {
                text = user.Text;
                break;
            }
        }

        if (text is null)
        {
            return;
        }

        await SendAsync(text);
    }

    /// <summary>应用单个后端事件（UI 线程；非 UI 线程自动 Post）。</summary>
    public void ApplyEvent(BackendEvent evt)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => ApplyEvent(evt));
            return;
        }

        switch (evt)
        {
            case TurnStartEvent e:
                var assistant = new AssistantMessageViewModel(e.AssistantNodeId, DateTimeOffset.UtcNow, CopyTextAsync, () => RetryAsync(e.AssistantNodeId))
                {
                    ContainerWidth = ContentWidth,
                };
                Nodes.Add(assistant);
                _anchor = assistant;
                _activeTurnId = e.TurnId;
                IsEmpty = false;
                Composer.IsHero = false;
                IsRunning = true;
                Composer.IsRunning = true;
                Running.Start();
                break;

            case ReasoningStartEvent e:
                InsertBeforeAnchor(new ReasoningViewModel(e.NodeId, DateTimeOffset.UtcNow)
                {
                    IsRunning = true,
                    ContainerWidth = ContentWidth,
                });
                break;

            case ReasoningDeltaEvent e:
                if (FindNode(e.NodeId) is ReasoningViewModel reasoning)
                {
                    reasoning.Text += e.Text;
                }

                break;

            case TextDeltaEvent e:
                foreach (ReasoningViewModel reasoningNode in Nodes.OfType<ReasoningViewModel>())
                {
                    reasoningNode.IsRunning = false;
                }

                if (FindNode(e.NodeId) is AssistantMessageViewModel message)
                {
                    message.Text += e.Text;
                    message.IsStreaming = true;
                }

                break;

            case ToolStartEvent e:
                InsertBeforeAnchor(new ToolCallViewModel(e.NodeId, e.Tool, DateTimeOffset.UtcNow)
                {
                    Status = NodeStatus.Running,
                    ContainerWidth = ContentWidth,
                });
                break;

            case ToolDeltaEvent e:
                if (FindNode(e.NodeId) is ToolCallViewModel tool)
                {
                    tool.Output += e.Text;
                }

                break;

            case ToolEndEvent e:
                if (FindNode(e.NodeId) is ToolCallViewModel ended)
                {
                    if (e.Output is not null)
                    {
                        ended.Output = e.Output;
                    }

                    ended.Status = e.Status;
                }

                break;

            case ApprovalRequestEvent e:
                ApprovalDto approval = e.Approval;
                InsertBeforeAnchor(new ApprovalCardViewModel(
                    e.NodeId,
                    approval,
                    DateTimeOffset.UtcNow,
                    decision => ResolveApprovalAsync(approval.ApprovalId, decision))
                {
                    ContainerWidth = ContentWidth,
                });
                break;

            case ApprovalResolvedEvent e:
                if (FindNode(e.NodeId) is ApprovalCardViewModel card)
                {
                    card.ApplyResolved(e.Decision);
                }

                break;

            case TurnEndEvent e:
                FinishTurn(e);
                break;

            case ErrorEvent e:
                if (e.NodeId is not null && Nodes.Any(n => string.Equals(n.Id, e.NodeId, StringComparison.Ordinal)))
                {
                    break;
                }

                Nodes.Add(new ErrorRowViewModel(e.NodeId ?? $"err_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}", DateTimeOffset.UtcNow)
                {
                    Title = Copy.RequestFailed,
                    Message = e.Message,
                    Code = e.Code,
                    ContainerWidth = ContentWidth,
                });
                break;
        }
    }

    private async Task<string> EnsureSessionAsync()
    {
        SessionDto session = await _backend.CreateSessionAsync();
        await OnUiAsync(() =>
        {
            ActiveSessionId = session.Id;
            ActiveSessionTitle = session.Title;
        });
        SessionsChanged?.Invoke(this, EventArgs.Empty);
        return session.Id;
    }

    private async Task ResolveApprovalAsync(string approvalId, ApprovalDecision decision)
    {
        string? turnId = _activeTurnId;
        if (turnId is null)
        {
            return;
        }

        try
        {
            await _backend.ResolveApprovalAsync(turnId, approvalId, decision);
        }
        catch (HarnessException ex)
        {
            // ApprovalClosed 表示服务端已判定（超时 / 重复点击），UI 静默保持已处理态。
            Trace.WriteLine($"[chat] approval ignored: {ex.Code} {ex.Message}");
        }
    }

    private async Task CopyTextAsync(string text)
    {
        await _clipboard.SetTextAsync(text);
    }

    private void FinishTurn(TurnEndEvent e)
    {
        IsRunning = false;
        Composer.IsRunning = false;
        Running.Stop();
        _activeTurnId = null;
        foreach (ReasoningViewModel reasoning in Nodes.OfType<ReasoningViewModel>())
        {
            reasoning.IsRunning = false;
        }

        foreach (AssistantMessageViewModel assistant in Nodes.OfType<AssistantMessageViewModel>())
        {
            assistant.IsLatest = false;
        }

        if (_anchor is not null)
        {
            _anchor.IsStreaming = false;
            _anchor.IsLatest = true;
            if (e.Status == TurnEndStatus.Stopped)
            {
                _anchor.IsInterrupted = true;
            }

            _anchor.ApplyCompletion(e.Status, e.DurationMs, e.Usage);
        }

        SessionsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void InsertBeforeAnchor(ChatNodeViewModel node)
    {
        int index = _anchor is null ? -1 : Nodes.IndexOf(_anchor);
        if (index >= 0)
        {
            Nodes.Insert(index, node);
        }
        else
        {
            Nodes.Add(node);
        }
    }

    private ChatNodeViewModel? FindNode(string nodeId)
    {
        foreach (ChatNodeViewModel node in Nodes)
        {
            if (string.Equals(node.Id, nodeId, StringComparison.Ordinal))
            {
                return node;
            }
        }

        return null;
    }

    private void UpdateLatestFlags()
    {
        foreach (AssistantMessageViewModel assistant in Nodes.OfType<AssistantMessageViewModel>())
        {
            assistant.IsLatest = false;
        }

        if (_anchor is not null)
        {
            _anchor.IsLatest = true;
        }
    }

    private ChatNodeViewModel CreateNodeViewModel(ChatNodeDto node)
    {
        if (node.Role == NodeRole.User)
        {
            return new UserMessageViewModel(node.Id, node.CreatedAt, CopyTextAsync)
            {
                Text = node.Text ?? string.Empty,
                ContainerWidth = ContentWidth,
            };
        }

        switch (node.Kind)
        {
            case NodeKind.Reasoning:
                return new ReasoningViewModel(node.Id, node.CreatedAt)
                {
                    Text = node.Text ?? string.Empty,
                    IsRunning = node.Status == NodeStatus.Running,
                    ContainerWidth = ContentWidth,
                };

            case NodeKind.Tool:
                return new ToolCallViewModel(node.Id, node.Tool ?? new ToolInfoDto("tool", Copy.Processing, null), node.CreatedAt)
                {
                    Output = node.Text ?? string.Empty,
                    Status = node.Status ?? NodeStatus.Done,
                    ContainerWidth = ContentWidth,
                };

            case NodeKind.Approval:
                ApprovalDto approval = node.Approval ?? new ApprovalDto(string.Empty, Copy.ApprovalBannerWarn, null, null, ApprovalRisk.Warn, null);
                var card = new ApprovalCardViewModel(node.Id, approval, node.CreatedAt, decision => ResolveApprovalAsync(approval.ApprovalId, decision))
                {
                    ContainerWidth = ContentWidth,
                };
                return card;

            case NodeKind.Error:
                return new ErrorRowViewModel(node.Id, node.CreatedAt)
                {
                    Title = node.Error?.Title ?? Copy.RequestFailed,
                    Message = node.Error?.Message ?? string.Empty,
                    Code = node.Error?.Code,
                    ContainerWidth = ContentWidth,
                };

            default:
                var assistant = new AssistantMessageViewModel(node.Id, node.CreatedAt, CopyTextAsync, () => RetryAsync(node.Id))
                {
                    Text = node.Text ?? string.Empty,
                    ContainerWidth = ContentWidth,
                };
                assistant.ApplySnapshotState(node);
                return assistant;
        }
    }

    private void ClearToHero()
    {
        ActiveSessionId = null;
        ActiveSessionTitle = null;
        Nodes.Clear();
        _anchor = null;
        _activeTurnId = null;
        IsRunning = false;
        Composer.IsRunning = false;
        Running.Stop();
        IsEmpty = true;
        Composer.IsHero = true;
    }

    private void CancelPump()
    {
        _pumpGeneration++;
        _pumpCts?.Cancel();
        _pumpCts?.Dispose();
        _pumpCts = null;
    }

    private void StartEventPump(string sessionId, string? turnId)
    {
        CancelPump();
        var cts = new CancellationTokenSource();
        _pumpCts = cts;
        int generation = _pumpGeneration;
        _ = PumpAsync(sessionId, turnId, cts.Token, generation);
    }

    private async Task PumpAsync(string sessionId, string? turnId, CancellationToken ct, int generation)
    {
        try
        {
            await foreach (BackendEvent evt in _backend.SubscribeEventsAsync(sessionId, turnId, ct).WithCancellation(ct))
            {
                if (ct.IsCancellationRequested)
                {
                    break;
                }

                BackendEvent captured = evt;
                Dispatcher.UIThread.Post(() =>
                {
                    if (!ct.IsCancellationRequested && generation == _pumpGeneration)
                    {
                        ApplyEvent(captured);
                    }
                });
            }
        }
        catch (OperationCanceledException)
        {
            // 正常取消（切会话 / 关停）。
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[chat] pump failed: {ex.Message}");
            Dispatcher.UIThread.Post(() =>
            {
                if (generation == _pumpGeneration)
                {
                    _ = HandlePumpFailureAsync(sessionId);
                }
            });
        }
    }

    private async Task HandlePumpFailureAsync(string sessionId)
    {
        await OnUiAsync(() =>
        {
            IsRunning = false;
            Composer.IsRunning = false;
            Running.Stop();
        });
        await SelectSessionAsync(sessionId);
    }
}
