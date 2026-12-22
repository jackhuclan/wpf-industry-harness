using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using HmiBuilder.Core.Abstractions;
using HmiBuilder.Core.Errors;
using HmiBuilder.Core.Events;
using HmiBuilder.Core.Models;

namespace HmiBuilder.Core.DeepSeek;

/// <summary>
/// 真实 DeepSeek 后端：内存会话 + Channel 事件流 + Microsoft Agent Framework 流式调用 DeepSeek API。
/// 会话数据仅内存；API Key 不硬编码，从环境变量 DEEPSEEK_API_KEY 或用户目录 secrets.json 安全读取。
/// </summary>
public sealed class DeepSeekHarnessBackend : IHarnessBackend
{
    private readonly ConcurrentDictionary<string, DeepSeekSessionState> _sessions = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _subscriptions = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DeepSeekTurnState> _turns = new(StringComparer.Ordinal);
    private readonly DeepSeekOptions _options;
    private readonly TimeProvider _time;
    private readonly Func<string?>? _apiKeyProvider;
    private readonly IProviderRegistry? _providerRegistry;
    private readonly object _settingsGate = new();
    private SettingsDto _settings = DeepSeekOptions.DefaultSettings;
    private int _sessionSeq;
    private int _nodeSeq;
    private int _turnSeq;

    /// <summary>
    /// 构造后端。
    /// <paramref name="options"/> 为空时使用默认配置；<paramref name="apiKeyProvider"/> 为空时读取环境变量/安全文件。
    /// <paramref name="providerRegistry"/> 非空时优先从当前生效 provider 解析 ApiKey 与 BaseUrl，确保使用最新配置。
    /// </summary>
    public DeepSeekHarnessBackend(
        TimeProvider? timeProvider = null,
        DeepSeekOptions? options = null,
        Func<string?>? apiKeyProvider = null,
        IProviderRegistry? providerRegistry = null)
    {
        _time = timeProvider ?? TimeProvider.System;
        _options = options ?? new DeepSeekOptions();
        _apiKeyProvider = apiKeyProvider;
        _providerRegistry = providerRegistry;
    }

    /// <inheritdoc />
    public Task<BootstrapDto> GetBootstrapAsync(CancellationToken ct = default)
    {
        var bootstrap = new BootstrapDto(
            DeepSeekOptions.UserName,
            DeepSeekOptions.Workspaces,
            DeepSeekOptions.Models,
            GetSettingsSnapshot(),
            DeepSeekOptions.DefaultWorkspaceId);
        return Task.FromResult(bootstrap);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<SessionDto>> ListSessionsAsync(string? workspaceId = null, CancellationToken ct = default)
    {
        string ws = string.IsNullOrWhiteSpace(workspaceId) ? DeepSeekOptions.DefaultWorkspaceId : workspaceId;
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
        string ws = string.IsNullOrWhiteSpace(workspaceId) ? DeepSeekOptions.DefaultWorkspaceId : workspaceId;
        if (!DeepSeekOptions.Workspaces.Any(w => string.Equals(w.Id, ws, StringComparison.Ordinal)))
        {
            throw new HarnessException(HarnessErrorCode.BadRequest, $"工作区不存在：{ws}");
        }

        DateTimeOffset now = _time.GetUtcNow();
        string id = $"s_{Interlocked.Increment(ref _sessionSeq)}";
        var state = new DeepSeekSessionState
        {
            Id = id,
            WorkspaceId = ws,
            Title = string.IsNullOrWhiteSpace(title) ? "新会话" : title.Trim(),
            UpdatedAt = now,
        };
        _sessions[id] = state;
        return Task.FromResult(ToDto(state));
    }

    /// <inheritdoc />
    public Task<SessionDetailDto> GetSessionAsync(string sessionId, CancellationToken ct = default)
    {
        DeepSeekSessionState session = RequireSession(sessionId);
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
        DeepSeekSessionState session = RequireSession(sessionId);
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
        if (!_sessions.TryRemove(sessionId, out DeepSeekSessionState? session))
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
    public async Task<TurnHandleDto> SendMessageAsync(string sessionId, string text, string? modelId = null, CancellationToken ct = default)
    {
        DeepSeekSessionState session = RequireSession(sessionId);
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new HarnessException(HarnessErrorCode.BadRequest, "消息内容不能为空");
        }

        string trimmed = text.Trim();
        string effectiveModel = string.IsNullOrWhiteSpace(modelId) ? GetSettingsSnapshot().ModelId : modelId;
        string effectiveBaseUrl = _options.BaseUrl;
        string? apiKey = null;

        // 有 provider registry 时，优先用当前生效 provider 解析 ApiKey 与 BaseUrl（使用最新配置）。
        if (_providerRegistry is not null)
        {
            ProviderCredential? credential = await _providerRegistry.ResolveActiveCredentialAsync(ct).ConfigureAwait(false);
            if (credential is not null)
            {
                if (!string.IsNullOrWhiteSpace(credential.BaseUrl))
                {
                    effectiveBaseUrl = credential.BaseUrl;
                }

                apiKey = credential.ApiKey;
            }
        }

        // 无 registry 或 registry 未解析出 Key 时，回退到 options / 环境变量 / secrets.json。
        apiKey ??= ResolveApiKey();

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new HarnessException(
                HarnessErrorCode.Internal,
                $"未配置 API Key：请在设置页配置服务商，或设置环境变量 {DeepSeekOptions.EnvVarName}，或写入 {DeepSeekCredentialStore.ResolveSecretsFilePath()}（文件权限 600、字段 deepseekApiKey）。");
        }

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

            if (session.Title == "新会话" && session.Nodes.Count(n => n.Role == NodeRole.User) == 1)
            {
                session.Title = MakeTitle(trimmed);
            }

            session.Status = SessionStatus.Running;
            var channel = Channel.CreateUnbounded<BackendEvent>(new UnboundedChannelOptions
            {
                SingleReader = false,
                SingleWriter = true,
            });
            var stopCts = new CancellationTokenSource();
            string capturedTurnId = turnId;
            var runner = new DeepSeekTurnRunner(
                session,
                turnId,
                assistantNodeId,
                effectiveModel,
                apiKey,
                effectiveBaseUrl,
                _options,
                channel.Writer,
                stopCts,
                _time,
                () => $"n_{Interlocked.Increment(ref _nodeSeq)}",
                () => OnTurnFinished(session, capturedTurnId));
            var turn = new DeepSeekTurnState
            {
                TurnId = turnId,
                AssistantNodeId = assistantNodeId,
                ModelId = effectiveModel,
                Channel = channel,
                StopCts = stopCts,
                Runner = runner,
            };
            session.CurrentTurn = turn;
            _turns[turnId] = turn;

            // 先登记 channel 再启动请求：调用方返回后立刻订阅不会漏掉 turn.start。
            turn.RunTask = Task.Run(runner.RunAsync);
            return new TurnHandleDto(turnId, userNode);
        }
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<BackendEvent> SubscribeEventsAsync(
        string sessionId,
        string? turnId = null,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        DeepSeekSessionState session = RequireSession(sessionId);
        DeepSeekTurnState? turn;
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
        if (!_turns.TryGetValue(turnId, out DeepSeekTurnState? turn))
        {
            throw new HarnessException(HarnessErrorCode.NotFound, $"轮次不存在：{turnId}");
        }

        turn.Runner.RequestStop();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task ResolveApprovalAsync(string turnId, string approvalId, ApprovalDecision decision, CancellationToken ct = default)
    {
        throw new HarnessException(HarnessErrorCode.NotFound, $"审批不存在：{approvalId}");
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
            if (!DeepSeekOptions.Models.Any(m => string.Equals(m.Id, modelId, StringComparison.Ordinal)))
            {
                throw new HarnessException(HarnessErrorCode.BadRequest, $"模型不存在：{modelId}");
            }

            _settings = new SettingsDto(theme, fontSize, modelId);
            return Task.FromResult(_settings);
        }
    }

    private string? ResolveApiKey()
    {
        if (!string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            return _options.ApiKey.Trim();
        }

        string? key = (_apiKeyProvider ?? DeepSeekCredentialStore.LoadApiKey)();
        return string.IsNullOrWhiteSpace(key) ? null : key.Trim();
    }

    private static SessionDto ToDto(DeepSeekSessionState session)
    {
        return new SessionDto(session.Id, session.Title, session.WorkspaceId, session.Status, session.UpdatedAt);
    }

    private static string MakeTitle(string text)
    {
        string singleLine = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return singleLine.Length <= 24 ? singleLine : singleLine[..24];
    }

    private DeepSeekSessionState RequireSession(string sessionId)
    {
        if (!_sessions.TryGetValue(sessionId, out DeepSeekSessionState? session))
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

    private void OnTurnFinished(DeepSeekSessionState session, string turnId)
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
