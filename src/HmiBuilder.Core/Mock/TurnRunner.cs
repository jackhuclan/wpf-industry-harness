using System.Text;
using System.Threading.Channels;
using HmiBuilder.Core.DeepSeek;
using HmiBuilder.Core.Errors;
using HmiBuilder.Core.Events;
using HmiBuilder.Core.Models;

namespace HmiBuilder.Core.Mock;

/// <summary>
/// 单轮执行器：按剧本（index % 4）向 Channel 写入事件，同时同步维护会话节点快照；
/// 负责审批等待 / 超时（TimeProvider 驱动）与停止（CancellationTokenSource）。
/// </summary>
internal sealed class TurnRunner
{
    private readonly SessionState _session;
    private readonly string _turnId;
    private readonly string _assistantNodeId;
    private readonly string _firstUserText;
    private readonly string _modelId;
    private readonly int _scriptIndex;
    private readonly ChannelWriter<BackendEvent> _writer;
    private readonly CancellationTokenSource _stopCts;
    private readonly ScriptedBackendOptions _options;
    private readonly TimeProvider _time;
    private readonly Func<string> _nextNodeId;
    private readonly Func<string> _nextApprovalId;
    private readonly Action _onFinished;
    private readonly Random _rng = new(1234);
    private readonly TaskCompletionSource<ApprovalDecision> _approvalTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object _approvalGate = new();
    private readonly DateTimeOffset _startedAt;
    private string? _pendingApprovalId;
    private string? _resolvedApprovalId;

    /// <summary>构造单轮执行器（由后端在发送消息时创建）。</summary>
    public TurnRunner(
        SessionState session,
        string turnId,
        string assistantNodeId,
        string firstUserText,
        string modelId,
        int scriptIndex,
        ChannelWriter<BackendEvent> writer,
        CancellationTokenSource stopCts,
        ScriptedBackendOptions options,
        TimeProvider time,
        Func<string> nextNodeId,
        Func<string> nextApprovalId,
        Action onFinished)
    {
        _session = session;
        _turnId = turnId;
        _assistantNodeId = assistantNodeId;
        _firstUserText = firstUserText;
        _modelId = modelId;
        _scriptIndex = scriptIndex;
        _writer = writer;
        _stopCts = stopCts;
        _options = options;
        _time = time;
        _nextNodeId = nextNodeId;
        _nextApprovalId = nextApprovalId;
        _onFinished = onFinished;
        _startedAt = time.GetUtcNow();
    }

    /// <summary>请求停止：取消脚本与审批等待，RunAsync 会补发 turn.end(Stopped)。</summary>
    public void RequestStop()
    {
        try
        {
            _stopCts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // 轮次已彻底结束，忽略。
        }
    }

    /// <summary>
    /// 提交审批决定：未知 approvalId → NotFound；已处理 / 已超时 → ApprovalClosed。
    /// </summary>
    public void ResolveApproval(string approvalId, ApprovalDecision decision)
    {
        if (decision is not (ApprovalDecision.Allow or ApprovalDecision.AllowOnce or ApprovalDecision.Deny))
        {
            throw new HarnessException(HarnessErrorCode.BadRequest, "审批决定非法");
        }

        lock (_approvalGate)
        {
            if (string.Equals(_resolvedApprovalId, approvalId, StringComparison.Ordinal))
            {
                throw new HarnessException(HarnessErrorCode.ApprovalClosed, "审批已处理或已超时");
            }

            if (!string.Equals(_pendingApprovalId, approvalId, StringComparison.Ordinal))
            {
                throw new HarnessException(HarnessErrorCode.NotFound, $"审批不存在：{approvalId}");
            }

            _resolvedApprovalId = approvalId;
            _approvalTcs.TrySetResult(decision);
        }
    }

    /// <summary>执行整轮脚本；结束时（含停止与异常）始终补发 turn.end 并完成事件通道。</summary>
    public async Task RunAsync()
    {
        try
        {
            Emit(new TurnStartEvent(_turnId, _assistantNodeId));
            if (MockScripts.IsErrorBranch(_firstUserText, _modelId))
            {
                RunErrorBranch();
                return;
            }

            switch (_scriptIndex)
            {
                case 0:
                    await RunTextScriptAsync();
                    break;
                case 1:
                    await RunReasoningScriptAsync();
                    break;
                case 2:
                    await RunToolScriptAsync();
                    break;
                default:
                    await RunApprovalScriptAsync();
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            lock (_approvalGate)
            {
                _pendingApprovalId = null;
            }

            EmitTurnEnd(TurnEndStatus.Stopped);
        }
        catch (Exception ex)
        {
            Emit(new ErrorEvent(null, "Internal", ex.Message));
            EmitTurnEnd(TurnEndStatus.Error);
        }
        finally
        {
            _onFinished();
            _writer.TryComplete();
        }
    }

    private void RunErrorBranch()
    {
        string nodeId = _nextNodeId();
        var error = new ErrorInfoDto(MockSeed.ErrorTitle, MockSeed.ErrorMessage, MockSeed.ErrorCode);
        AddNodeBeforeAssistant(new ChatNodeDto
        {
            Id = nodeId,
            Role = NodeRole.Assistant,
            Kind = NodeKind.Error,
            Status = NodeStatus.Error,
            Error = error,
            CreatedAt = _time.GetUtcNow(),
        });
        Emit(new ErrorEvent(nodeId, MockSeed.ErrorCode, MockSeed.ErrorMessage));
        EmitTurnEnd(TurnEndStatus.Error);
    }

    private async Task RunTextScriptAsync()
    {
        await StreamTextAsync(_assistantNodeId, NodeKind.Text, MockSeed.ScriptTextReply);
        EmitTurnEnd(TurnEndStatus.Done);
    }

    private async Task RunReasoningScriptAsync()
    {
        string reasoningId = _nextNodeId();
        AddNodeBeforeAssistant(new ChatNodeDto
        {
            Id = reasoningId,
            Role = NodeRole.Assistant,
            Kind = NodeKind.Reasoning,
            Text = string.Empty,
            Status = NodeStatus.Running,
            CreatedAt = _time.GetUtcNow(),
        });
        Emit(new ReasoningStartEvent(reasoningId));
        await StreamTextAsync(reasoningId, NodeKind.Reasoning, MockSeed.ScriptReasoning);
        UpdateNode(reasoningId, static n => n with { Status = NodeStatus.Done });
        await StreamTextAsync(_assistantNodeId, NodeKind.Text, MockSeed.ScriptReasoningReply);
        EmitTurnEnd(TurnEndStatus.Done);
    }

    private async Task RunToolScriptAsync()
    {
        string toolId = _nextNodeId();
        var tool = new ToolInfoDto("read_file", MockSeed.ToolReadTitle, MockSeed.ToolReadArgsPreview);
        AddNodeBeforeAssistant(new ChatNodeDto
        {
            Id = toolId,
            Role = NodeRole.Assistant,
            Kind = NodeKind.Tool,
            Text = string.Empty,
            Status = NodeStatus.Running,
            Tool = tool,
            CreatedAt = _time.GetUtcNow(),
        });
        Emit(new ToolStartEvent(toolId, tool));
        foreach (string chunk in MockScripts.Chunk(MockSeed.ToolReadOutput, _options.ChunkSizeMin, _options.ChunkSizeMax, _rng))
        {
            await DelayChunkAsync();
            AppendText(toolId, NodeKind.Tool, chunk);
            Emit(new ToolDeltaEvent(toolId, chunk));
        }

        Emit(new ToolEndEvent(toolId, NodeStatus.Done, MockSeed.ToolReadOutput));
        UpdateNode(toolId, static n => n with { Status = NodeStatus.Done, Text = MockSeed.ToolReadOutput });
        await StreamTextAsync(_assistantNodeId, NodeKind.Text, MockSeed.ScriptToolSummary);
        EmitTurnEnd(TurnEndStatus.Done);
    }

    private async Task RunApprovalScriptAsync()
    {
        string toolId = _nextNodeId();
        string approvalId = _nextApprovalId();
        string approvalNodeId = _nextNodeId();
        var tool = new ToolInfoDto("run_command", MockSeed.ToolCommandTitle, MockSeed.ApprovalCommand);
        AddNodeBeforeAssistant(new ChatNodeDto
        {
            Id = toolId,
            Role = NodeRole.Assistant,
            Kind = NodeKind.Tool,
            Text = string.Empty,
            Status = NodeStatus.Running,
            Tool = tool,
            CreatedAt = _time.GetUtcNow(),
        });
        Emit(new ToolStartEvent(toolId, tool));

        var approval = new ApprovalDto(
            approvalId,
            MockSeed.ApprovalHeadline,
            MockSeed.ApprovalDescription,
            MockSeed.ApprovalCommand,
            ApprovalRisk.Warn,
            null);
        AddNodeBeforeAssistant(new ChatNodeDto
        {
            Id = approvalNodeId,
            Role = NodeRole.Assistant,
            Kind = NodeKind.Approval,
            Status = NodeStatus.Running,
            Approval = approval,
            CreatedAt = _time.GetUtcNow(),
        });
        lock (_approvalGate)
        {
            _pendingApprovalId = approvalId;
        }

        // 先注册超时等待（FakeTimeProvider 下计时器须在广播 approval.request 之前登记，避免竞态），
        // 再广播审批请求事件。
        Task<ApprovalDecision> waitTask = _approvalTcs.Task.WaitAsync(_options.ApprovalTimeout, _time, _stopCts.Token);
        Emit(new ApprovalRequestEvent(approvalNodeId, approval));

        ApprovalDecision decision;
        try
        {
            decision = await waitTask;
        }
        catch (TimeoutException)
        {
            decision = ApprovalDecision.Deny;
        }

        lock (_approvalGate)
        {
            _pendingApprovalId = null;
            _resolvedApprovalId = approvalId;
        }

        bool allowed = decision is ApprovalDecision.Allow or ApprovalDecision.AllowOnce;
        Emit(new ApprovalResolvedEvent(approvalNodeId, approvalId, decision));
        ApprovalDecision recorded = decision;
        UpdateNode(approvalNodeId, n => n with
        {
            Status = allowed ? NodeStatus.Done : NodeStatus.Error,
            Approval = n.Approval is null ? null : n.Approval with { Decision = recorded },
        });

        if (allowed)
        {
            Emit(new ToolEndEvent(toolId, NodeStatus.Done, MockSeed.ToolCommandOutput));
            UpdateNode(toolId, static n => n with { Status = NodeStatus.Done, Text = MockSeed.ToolCommandOutput });
            await StreamTextAsync(_assistantNodeId, NodeKind.Text, MockSeed.ScriptApprovalAllowedText);
        }
        else
        {
            Emit(new ToolEndEvent(toolId, NodeStatus.Error, null));
            UpdateNode(toolId, static n => n with { Status = NodeStatus.Error });
            await StreamTextAsync(_assistantNodeId, NodeKind.Text, MockSeed.ScriptApprovalDeniedText);
        }

        EmitTurnEnd(TurnEndStatus.Done);
    }

    private async Task StreamTextAsync(string nodeId, NodeKind kind, string text)
    {
        foreach (string chunk in MockScripts.Chunk(text, _options.ChunkSizeMin, _options.ChunkSizeMax, _rng))
        {
            await DelayChunkAsync();
            AppendText(nodeId, kind, chunk);
            BackendEvent evt = kind == NodeKind.Reasoning
                ? new ReasoningDeltaEvent(nodeId, chunk)
                : new TextDeltaEvent(nodeId, chunk);
            Emit(evt);
        }
    }

    private async Task DelayChunkAsync()
    {
        _stopCts.Token.ThrowIfCancellationRequested();
        if (_options.ChunkDelayMs > 0)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(_options.ChunkDelayMs), _time, _stopCts.Token);
        }
        else
        {
            await Task.Yield();
        }

        _stopCts.Token.ThrowIfCancellationRequested();
    }

    private void Emit(BackendEvent evt)
    {
        _writer.TryWrite(evt);
    }

    private void EmitTurnEnd(TurnEndStatus status)
    {
        int durationMs = (int)Math.Max(0, (_time.GetUtcNow() - _startedAt).TotalMilliseconds);
        TokenUsageDto usage = EstimateUsage();
        NodeStatus nodeStatus = status == TurnEndStatus.Error ? NodeStatus.Error : NodeStatus.Done;
        UpdateNode(_assistantNodeId, n => n with { Status = nodeStatus, Usage = usage, DurationMs = durationMs });
        Emit(new TurnEndEvent(_turnId, status, durationMs, usage));
    }

    /// <summary>Scripted 演示用量：按会话内用户文本与当前助手文本估算（无真实 tokenizer）。</summary>
    private TokenUsageDto EstimateUsage()
    {
        var inputText = new StringBuilder();
        var outputText = new StringBuilder();
        lock (_session)
        {
            foreach (ChatNodeDto node in _session.Nodes)
            {
                string? text = node.Text;
                if (string.IsNullOrEmpty(text))
                {
                    continue;
                }

                if (string.Equals(node.Id, _assistantNodeId, StringComparison.Ordinal))
                {
                    outputText.Append(text);
                }
                else if (node.Role == NodeRole.User)
                {
                    inputText.Append(text);
                }
            }
        }

        int input = TokenEstimator.Estimate(inputText.ToString());
        int output = TokenEstimator.Estimate(outputText.ToString());
        return new TokenUsageDto(input, output, input + output);
    }

    private void AddNodeBeforeAssistant(ChatNodeDto node)
    {
        lock (_session)
        {
            int anchorIndex = _session.Nodes.FindIndex(n => n.Id == _assistantNodeId);
            if (anchorIndex >= 0)
            {
                _session.Nodes.Insert(anchorIndex, node);
            }
            else
            {
                _session.Nodes.Add(node);
            }
        }
    }

    private void UpdateNode(string nodeId, Func<ChatNodeDto, ChatNodeDto> update)
    {
        lock (_session)
        {
            int index = _session.Nodes.FindIndex(n => n.Id == nodeId);
            if (index >= 0)
            {
                _session.Nodes[index] = update(_session.Nodes[index]);
            }
        }
    }

    private void AppendText(string nodeId, NodeKind kind, string delta)
    {
        lock (_session)
        {
            int index = _session.Nodes.FindIndex(n => n.Id == nodeId);
            if (index >= 0)
            {
                ChatNodeDto node = _session.Nodes[index];
                _session.Nodes[index] = node with { Text = (node.Text ?? string.Empty) + delta };
            }
            else
            {
                _session.Nodes.Add(new ChatNodeDto
                {
                    Id = nodeId,
                    Role = NodeRole.Assistant,
                    Kind = kind,
                    Text = delta,
                    CreatedAt = _time.GetUtcNow(),
                });
            }
        }
    }
}
