using System.ClientModel;
using System.Text;
using System.Threading.Channels;
using DshUiClone.Core.Events;
using DshUiClone.Core.Models;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using OpenAI;
using OpenAI.Chat;
using ChatMessage = Microsoft.Extensions.AI.ChatMessage;

namespace DshUiClone.Core.DeepSeek;

/// <summary>
/// 单轮真实 DeepSeek 对话执行器：通过 Microsoft Agent Framework（<see cref="AIAgent"/>）
/// + Microsoft.Extensions.AI.OpenAI 的 OpenAI 兼容通道流式调用 DeepSeek Chat Completions。
/// 负责多轮历史组装、流式增量写入事件通道、停止/超时/鉴权/网络等错误映射。
/// </summary>
internal sealed class DeepSeekTurnRunner
{
    private readonly DeepSeekSessionState _session;
    private readonly string _turnId;
    private readonly string _assistantNodeId;
    private readonly string _modelId;
    private readonly string _apiKey;
    private readonly string _baseUrl;
    private readonly DeepSeekOptions _options;
    private readonly ChannelWriter<BackendEvent> _writer;
    private readonly CancellationTokenSource _stopCts;
    private readonly TimeProvider _time;
    private readonly Func<string> _nextNodeId;
    private readonly Action _onFinished;
    private readonly DateTimeOffset _startedAt;
    private readonly StringBuilder _outputText = new();
    private string? _reasoningNodeId;
    private string _promptText = string.Empty;
    private long? _usageInput;
    private long? _usageOutput;
    private long? _usageTotal;

    /// <summary>构造单轮执行器（由后端在发送消息时创建）。</summary>
    public DeepSeekTurnRunner(
        DeepSeekSessionState session,
        string turnId,
        string assistantNodeId,
        string modelId,
        string apiKey,
        string baseUrl,
        DeepSeekOptions options,
        ChannelWriter<BackendEvent> writer,
        CancellationTokenSource stopCts,
        TimeProvider time,
        Func<string> nextNodeId,
        Action onFinished)
    {
        _session = session;
        _turnId = turnId;
        _assistantNodeId = assistantNodeId;
        _modelId = modelId;
        _apiKey = apiKey;
        _baseUrl = baseUrl;
        _options = options;
        _writer = writer;
        _stopCts = stopCts;
        _time = time;
        _nextNodeId = nextNodeId;
        _onFinished = onFinished;
        _startedAt = time.GetUtcNow();
    }

    /// <summary>请求停止：取消进行中的 HTTP 请求，RunAsync 会补发 turn.end(Stopped)。</summary>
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

    /// <summary>执行整轮对话；结束时始终补发 turn.end 并完成事件通道。</summary>
    public async Task RunAsync()
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(_stopCts.Token);
        try
        {
            Emit(new TurnStartEvent(_turnId, _assistantNodeId));

            timeoutCts.CancelAfter(_options.RequestTimeout);
            var chatClient = new ChatClient(
                DeepSeekOptions.ResolveApiModel(_modelId),
                new ApiKeyCredential(_apiKey),
                new OpenAIClientOptions
                {
                    Endpoint = new Uri(_baseUrl),
                    NetworkTimeout = _options.RequestTimeout,
                });

            AIAgent agent = chatClient.AsAIAgent(
                instructions: DeepSeekOptions.SystemInstructions,
                name: "DeepSeek Harness");

            List<ChatMessage> messages = BuildHistory();
            _promptText = string.Concat(messages.Select(m => m.Text ?? string.Empty));
            await foreach (AgentResponseUpdate update in agent.RunStreamingAsync(messages, null, null, timeoutCts.Token))
            {
                ProcessUpdate(update);
            }

            FinalizeNodes(NodeStatus.Done);
            EmitTurnEnd(TurnEndStatus.Done);
        }
        catch (OperationCanceledException) when (_stopCts.IsCancellationRequested)
        {
            FinalizeNodes(NodeStatus.Done);
            EmitTurnEnd(TurnEndStatus.Stopped);
        }
        catch (OperationCanceledException)
        {
            EmitError("Timeout", "请求超时：DeepSeek API 在限定时间内未响应，请稍后重试。");
        }
        catch (ClientResultException ex)
        {
            EmitClientError(ex);
        }
        catch (HttpRequestException ex)
        {
            EmitError("NetworkError", Redact($"网络异常：无法连接 DeepSeek API（{ex.Message}）"));
        }
        catch (TimeoutException)
        {
            EmitError("Timeout", "请求超时：DeepSeek API 在限定时间内未响应，请稍后重试。");
        }
        catch (Exception ex)
        {
            EmitError("Internal", Redact($"请求失败：{ex.Message}"));
        }
        finally
        {
            _onFinished();
            _writer.TryComplete();
        }
    }

    /// <summary>从会话节点组装多轮上下文：仅取非空的 user / assistant 文本节点（按时间顺序）。</summary>
    private List<ChatMessage> BuildHistory()
    {
        var messages = new List<ChatMessage>();
        lock (_session)
        {
            foreach (ChatNodeDto node in _session.Nodes)
            {
                if (node.Kind != NodeKind.Text)
                {
                    continue;
                }

                string? text = node.Text;
                if (string.IsNullOrWhiteSpace(text))
                {
                    continue;
                }

                if (node.Role == NodeRole.User)
                {
                    messages.Add(new ChatMessage(ChatRole.User, text));
                }
                else if (node.Role == NodeRole.Assistant)
                {
                    messages.Add(new ChatMessage(ChatRole.Assistant, text));
                }
            }
        }

        return messages;
    }

    /// <summary>处理单个流式更新：区分推理内容与正文，分别写入会话快照并广播增量事件。</summary>
    private void ProcessUpdate(AgentResponseUpdate update)
    {
        bool handled = false;
        foreach (AIContent content in update.Contents)
        {
            if (content is TextReasoningContent reasoning && !string.IsNullOrEmpty(reasoning.Text))
            {
                EnsureReasoningNode();
                _outputText.Append(reasoning.Text);
                AppendText(_reasoningNodeId!, NodeKind.Reasoning, reasoning.Text);
                Emit(new ReasoningDeltaEvent(_reasoningNodeId!, reasoning.Text));
                handled = true;
            }
            else if (content is TextContent text && !string.IsNullOrEmpty(text.Text))
            {
                _outputText.Append(text.Text);
                AppendText(_assistantNodeId, NodeKind.Text, text.Text);
                Emit(new TextDeltaEvent(_assistantNodeId, text.Text));
                handled = true;
            }
            else if (content is UsageContent usage && usage.Details is { } details)
            {
                // 流式结束 chunk 携带的真实 usage（prompt_tokens / completion_tokens / total_tokens）。
                _usageInput = details.InputTokenCount;
                _usageOutput = details.OutputTokenCount;
                _usageTotal = details.TotalTokenCount;
                handled = true;
            }
        }

        if (!handled)
        {
            string? fallback = update.Text;
            if (!string.IsNullOrEmpty(fallback))
            {
                _outputText.Append(fallback);
                AppendText(_assistantNodeId, NodeKind.Text, fallback);
                Emit(new TextDeltaEvent(_assistantNodeId, fallback));
            }
        }
    }

    private void EnsureReasoningNode()
    {
        if (_reasoningNodeId is not null)
        {
            return;
        }

        string id = _nextNodeId();
        _reasoningNodeId = id;
        AddNodeBeforeAssistant(new ChatNodeDto
        {
            Id = id,
            Role = NodeRole.Assistant,
            Kind = NodeKind.Reasoning,
            Text = string.Empty,
            Status = NodeStatus.Running,
            CreatedAt = _time.GetUtcNow(),
        });
        Emit(new ReasoningStartEvent(id));
    }

    /// <summary>按 HTTP 状态映射错误码：401/403 鉴权失败、429 限流、5xx 服务不可用、其余请求失败。</summary>
    private void EmitClientError(ClientResultException ex)
    {
        int status = ex.Status;
        switch (status)
        {
            case 401:
            case 403:
                EmitError(
                    "AuthFailed",
                    $"鉴权失败：DeepSeek API Key 无效或无权限（HTTP {status}）。请检查环境变量 {DeepSeekOptions.EnvVarName} 或 secrets.json 配置。");
                break;
            case 429:
                EmitError("RateLimited", "请求失败：请求过于频繁或额度不足（HTTP 429），请稍后重试。");
                break;
            case >= 500:
                EmitError("ServerError", $"请求失败：DeepSeek 服务暂时不可用（HTTP {status}），请稍后重试。");
                break;
            default:
                EmitError("ApiError", Redact($"请求失败：DeepSeek API 返回错误（HTTP {status}）：{ex.Message}"));
                break;
        }
    }

    private void EmitError(string code, string message)
    {
        FinalizeNodes(NodeStatus.Error);
        Emit(new ErrorEvent(null, code, message));
        EmitTurnEnd(TurnEndStatus.Error);
    }

    private void FinalizeNodes(NodeStatus assistantStatus)
    {
        UpdateNode(_assistantNodeId, n => n with { Status = assistantStatus });
        if (_reasoningNodeId is not null)
        {
            UpdateNode(_reasoningNodeId, n => n with { Status = NodeStatus.Done });
        }
    }

    private string Redact(string message)
    {
        if (string.IsNullOrEmpty(message) || string.IsNullOrEmpty(_apiKey))
        {
            return message;
        }

        return message.Replace(_apiKey, "***", StringComparison.Ordinal);
    }

    private void Emit(BackendEvent evt)
    {
        _writer.TryWrite(evt);
    }

    private void EmitTurnEnd(TurnEndStatus status)
    {
        int durationMs = (int)Math.Max(0, (_time.GetUtcNow() - _startedAt).TotalMilliseconds);
        TokenUsageDto usage = ResolveUsage();
        NodeStatus nodeStatus = status == TurnEndStatus.Error ? NodeStatus.Error : NodeStatus.Done;
        UpdateNode(_assistantNodeId, n => n with { Status = nodeStatus, Usage = usage, DurationMs = durationMs });
        Emit(new TurnEndEvent(_turnId, status, durationMs, usage));
    }

    /// <summary>优先取 provider 真实 usage；缺失时按 prompt / 输出文本估算。</summary>
    private TokenUsageDto ResolveUsage()
    {
        if (_usageInput.HasValue || _usageOutput.HasValue || _usageTotal.HasValue)
        {
            int input = (int)Math.Max(0, _usageInput ?? 0);
            int output = (int)Math.Max(0, _usageOutput ?? 0);
            int total = (int)Math.Max(0, _usageTotal ?? (input + output));
            return new TokenUsageDto(input, output, total);
        }

        int estimatedInput = TokenEstimator.Estimate(_promptText);
        int estimatedOutput = TokenEstimator.Estimate(_outputText.ToString());
        return new TokenUsageDto(estimatedInput, estimatedOutput, estimatedInput + estimatedOutput);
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
