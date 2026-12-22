using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using HmiBuilder.Core.Abstractions;
using HmiBuilder.Core.Errors;
using HmiBuilder.Core.Events;
using HmiBuilder.Core.Models;

namespace HmiBuilder.Core.Mock;

/// <summary>
/// 进程内最小可用后端：内存字典存会话 + Channel 承载事件 + 4 种脚本化剧本。
/// 无 IO、无端口；进程退出即清空（设置读写仅内存，外观设置由 UI 侧落盘）。
/// </summary>
public sealed class ScriptedHarnessBackend : IHarnessBackend
{
    private readonly ConcurrentDictionary<string, SessionState> _sessions = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _subscriptions = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, TurnState> _turns = new(StringComparer.Ordinal);
    private readonly ScriptedBackendOptions _options;
    private readonly TimeProvider _time;
    private readonly object _settingsGate = new();
    private SettingsDto _settings = MockSeed.DefaultSettings;
    private int _sessionSeq;
    private int _nodeSeq;
    private int _turnSeq;
    private int _approvalSeq;

    /// <summary>构造后端。所有可选参数用于测试注入（时间 / 节奏参数）。</summary>
    public ScriptedHarnessBackend(TimeProvider? timeProvider = null, ScriptedBackendOptions? options = null)
    {
        _time = timeProvider ?? TimeProvider.System;
        _options = options ?? new ScriptedBackendOptions();
    }

    /// <inheritdoc />
    public Task<BootstrapDto> GetBootstrapAsync(CancellationToken ct = default)
    {
        var bootstrap = new BootstrapDto(
            MockSeed.UserName,
            MockSeed.Workspaces,
            MockSeed.Models,
            GetSettingsSnapshot(),
            MockSeed.DefaultWorkspaceId);
        return Task.FromResult(bootstrap);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SessionDto>> ListSessionsAsync(string? workspaceId = null, CancellationToken ct = default)
    {
        string ws = string.IsNullOrWhiteSpace(workspaceId) ? MockSeed.DefaultWorkspaceId : workspaceId;
        IReadOnlyList<SessionDto> list = _sessions.Values
            .Where(s => string.Equals(s.WorkspaceId, ws, StringComparison.Ordinal))
            .OrderByDescending(s => s.UpdatedAt)
            .ThenBy(s => s.Id, StringComparer.Ordinal)
            .Select(ToDto)
            .ToList();
        return Task.FromResult(list);
    }

    /// <inheritdoc />
    public Task<SessionDto> CreateSessionAsync(string? workspaceId = null, string? title = null, CancellationToken ct = default)
    {
        string ws = string.IsNullOrWhiteSpace(workspaceId) ? MockSeed.DefaultWorkspaceId : workspaceId;
        if (!MockSeed.Workspaces.Any(w => string.Equals(w.Id, ws, StringComparison.Ordinal)))
        {
            throw new HarnessException(HarnessErrorCode.BadRequest, $"工作区不存在：{ws}");
        }

        DateTimeOffset now = _time.GetUtcNow();
        string id = $"s_{Interlocked.Increment(ref _sessionSeq)}";
        var state = new SessionState
        {
            Id = id,
            WorkspaceId = ws,
            Title = string.IsNullOrWhiteSpace(title) ? MockSeed.DefaultTitle : title.Trim(),
            UpdatedAt = now,
        };
        _sessions[id] = state;
        return Task.FromResult(ToDto(state));
    }

    /// <inheritdoc />
    public Task<SessionDetailDto> GetSessionAsync(string sessionId, CancellationToken ct = default)
    {
        SessionState session = RequireSession(sessionId);
        SessionDto dto;
        List<ChatNodeDto> nodes;
        lock (session)
        {
            dto = ToDto(session);
            nodes = [.. session.Nodes];
        }

        return Task.FromResult(new SessionDetailDto(dto, nodes));
    }

    /// <inheritdoc />
    public Task<SessionDto> RenameSessionAsync(string sessionId, string title, CancellationToken ct = default)
    {
        SessionState session = RequireSession(sessionId);
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 200)
        {
            throw new HarnessException(HarnessErrorCode.BadRequest, "标题不能为空且不能超过 200 字");
        }

        lock (session)
        {
            session.Title = title.Trim();
            session.UpdatedAt = _time.GetUtcNow();
            return Task.FromResult(ToDto(session));
        }
    }

    /// <inheritdoc />
    public Task DeleteSessionAsync(string sessionId, CancellationToken ct = default)
    {
        if (!_sessions.TryRemove(sessionId, out SessionState? session))
        {
            throw new HarnessException(HarnessErrorCode.NotFound, $"会话不存在：{sessionId}");
        }

        lock (session)
        {
            session.CurrentTurn?.Runner.RequestStop();
        }

        if (_subscriptions.TryRemove(sessionId, out CancellationTokenSource? sub))
        {
            sub.Cancel();
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<TurnHandleDto> SendMessageAsync(string sessionId, string text, string? modelId = null, CancellationToken ct = default)
    {
        SessionState session = RequireSession(sessionId);
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new HarnessException(HarnessErrorCode.BadRequest, "消息内容不能为空");
        }

        string trimmed = text.Trim();
        string effectiveModel = string.IsNullOrWhiteSpace(modelId) ? GetSettingsSnapshot().ModelId : modelId;

        lock (session)
        {
            if (session.Status == SessionStatus.Running)
            {
                throw new HarnessException(HarnessErrorCode.TurnRunning, "该会话已有进行中的轮次");
            }

            DateTimeOffset now = _time.GetUtcNow();
            string userNodeId = $"n_{Interlocked.Increment(ref _nodeSeq)}";
            string turnId = $"t_{Interlocked.Increment(ref _turnSeq)}";
            string assistantNodeId = $"n_{Interlocked.Increment(ref _nodeSeq)}";
            var userNode = new ChatNodeDto
            {
                Id = userNodeId,
                Role = NodeRole.User,
                Kind = NodeKind.Text,
                Text = trimmed,
                CreatedAt = now,
            };
            var assistantNode = new ChatNodeDto
            {
                Id = assistantNodeId,
                Role = NodeRole.Assistant,
                Kind = NodeKind.Text,
                Text = string.Empty,
                Status = NodeStatus.Running,
                CreatedAt = now,
            };
            session.Nodes.Add(userNode);
            session.Nodes.Add(assistantNode);

            if (session.TurnIndex == 0 && string.Equals(session.Title, MockSeed.DefaultTitle, StringComparison.Ordinal))
            {
                session.Title = MakeTitle(trimmed);
            }

            int scriptIndex = session.TurnIndex % MockScripts.ScriptCount;
            session.TurnIndex++;
            session.Status = SessionStatus.Running;

            var channel = Channel.CreateUnbounded<BackendEvent>(new UnboundedChannelOptions
            {
                SingleReader = false,
                SingleWriter = true,
            });
            var stopCts = new CancellationTokenSource();
            string capturedTurnId = turnId;
            TurnRunner runner = new(
                session,
                turnId,
                assistantNodeId,
                trimmed,
                effectiveModel,
                scriptIndex,
                channel.Writer,
                stopCts,
                _options,
                _time,
                () => $"n_{Interlocked.Increment(ref _nodeSeq)}",
                () => $"a_{Interlocked.Increment(ref _approvalSeq)}",
                () => OnTurnFinished(session, capturedTurnId));
            var turn = new TurnState
            {
                TurnId = turnId,
                AssistantNodeId = assistantNodeId,
                FirstUserText = trimmed,
                ModelId = effectiveModel,
                Channel = channel,
                StopCts = stopCts,
                Runner = runner,
            };
            session.CurrentTurn = turn;
            _turns[turnId] = turn;

            // 先登记 channel 再启动脚本：调用方返回后立刻订阅不会漏掉 turn.start。
            turn.RunTask = Task.Run(runner.RunAsync);
            return Task.FromResult(new TurnHandleDto(turnId, userNode));
        }
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<BackendEvent> SubscribeEventsAsync(
        string sessionId,
        string? turnId = null,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        SessionState session = RequireSession(sessionId);
        TurnState? turn;
        if (turnId is null)
        {
            lock (session)
            {
                turn = session.CurrentTurn;
            }

            if (turn is null)
            {
                yield break;
            }
        }
        else if (!_turns.TryGetValue(turnId, out turn))
        {
            throw new HarnessException(HarnessErrorCode.NotFound, $"轮次不存在：{turnId}");
        }

        var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (_subscriptions.TryRemove(sessionId, out CancellationTokenSource? previous))
        {
            previous.Cancel();
        }

        _subscriptions[sessionId] = linked;
        try
        {
            await foreach (BackendEvent evt in turn.Channel.Reader.ReadAllAsync(linked.Token))
            {
                yield return evt;
            }
        }
        finally
        {
            _subscriptions.TryRemove(new KeyValuePair<string, CancellationTokenSource>(sessionId, linked));
            linked.Dispose();
        }
    }

    /// <inheritdoc />
    public Task StopTurnAsync(string turnId, CancellationToken ct = default)
    {
        if (!_turns.TryGetValue(turnId, out TurnState? turn))
        {
            throw new HarnessException(HarnessErrorCode.NotFound, $"轮次不存在：{turnId}");
        }

        turn.Runner.RequestStop();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task ResolveApprovalAsync(string turnId, string approvalId, ApprovalDecision decision, CancellationToken ct = default)
    {
        if (!_turns.TryGetValue(turnId, out TurnState? turn))
        {
            throw new HarnessException(HarnessErrorCode.NotFound, $"轮次不存在：{turnId}");
        }

        turn.Runner.ResolveApproval(approvalId, decision);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<SettingsDto> GetSettingsAsync(CancellationToken ct = default)
    {
        return Task.FromResult(GetSettingsSnapshot());
    }

    /// <inheritdoc />
    public Task<SettingsDto> UpdateSettingsAsync(SettingsPatch patch, CancellationToken ct = default)
    {
        lock (_settingsGate)
        {
            SettingsDto current = _settings;
            ThemeMode theme = patch.Theme ?? current.Theme;
            if (!Enum.IsDefined(theme))
            {
                throw new HarnessException(HarnessErrorCode.BadRequest, "主题值非法");
            }

            int fontSize = patch.ContentFontSize ?? current.ContentFontSize;
            if (fontSize < 10 || fontSize > 22)
            {
                throw new HarnessException(HarnessErrorCode.BadRequest, "正文字号必须在 10–22 之间");
            }

            string modelId = patch.ModelId ?? current.ModelId;
            if (!MockSeed.Models.Any(m => string.Equals(m.Id, modelId, StringComparison.Ordinal)))
            {
                throw new HarnessException(HarnessErrorCode.BadRequest, $"模型不存在：{modelId}");
            }

            _settings = new SettingsDto(theme, fontSize, modelId);
            return Task.FromResult(_settings);
        }
    }

    private static SessionDto ToDto(SessionState session)
    {
        return new SessionDto(session.Id, session.Title, session.WorkspaceId, session.Status, session.UpdatedAt);
    }

    private static string MakeTitle(string text)
    {
        string singleLine = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return singleLine.Length <= 24 ? singleLine : singleLine[..24];
    }

    private SessionState RequireSession(string sessionId)
    {
        if (!_sessions.TryGetValue(sessionId, out SessionState? session))
        {
            throw new HarnessException(HarnessErrorCode.NotFound, $"会话不存在：{sessionId}");
        }

        return session;
    }

    private SettingsDto GetSettingsSnapshot()
    {
        lock (_settingsGate)
        {
            return _settings;
        }
    }

    private void OnTurnFinished(SessionState session, string turnId)
    {
        lock (session)
        {
            if (string.Equals(session.CurrentTurn?.TurnId, turnId, StringComparison.Ordinal))
            {
                session.CurrentTurn = null;
                session.Status = SessionStatus.Idle;
            }

            session.UpdatedAt = _time.GetUtcNow();
        }
    }
}
