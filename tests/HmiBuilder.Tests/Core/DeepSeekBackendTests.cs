using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using HmiBuilder.Core.Abstractions;
using HmiBuilder.Core.DeepSeek;
using HmiBuilder.Core.Errors;
using HmiBuilder.Core.Events;
using HmiBuilder.Core.Mock;
using HmiBuilder.Core.Models;
using HmiBuilder.Tests.Support;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace HmiBuilder.Tests.Core;

/// <summary>
/// 真实 DeepSeek 后端单测：契约形状、缺 Key 报错、设置校验、本地 HTTP 桩验证流式文本 / 多轮历史 / 401 鉴权错误。
/// 不触网、不依赖真实 API Key。
/// </summary>
public class DeepSeekBackendTests
{
    [Fact]
    public async Task Bootstrap_ExposesDeepSeekModels_And_SettingsValidationWorks()
    {
        var backend = new DeepSeekHarnessBackend();

        BootstrapDto boot = await backend.GetBootstrapAsync();
        Assert.Equal(["deepseek-v4.1-flash", "deepseek-r1"], boot.Models.Select(m => m.Id).ToArray());
        Assert.Equal("deepseek-v4.1-flash", boot.Settings.ModelId);
        Assert.Equal("ws_default", boot.ActiveWorkspaceId);

        HarnessException badSize = await Assert.ThrowsAsync<HarnessException>(
            () => backend.UpdateSettingsAsync(new SettingsPatch(ContentFontSize: 9)));
        Assert.Equal(HarnessErrorCode.BadRequest, badSize.Code);

        HarnessException badModel = await Assert.ThrowsAsync<HarnessException>(
            () => backend.UpdateSettingsAsync(new SettingsPatch(ModelId: "no-such-model")));
        Assert.Equal(HarnessErrorCode.BadRequest, badModel.Code);

        SettingsDto updated = await backend.UpdateSettingsAsync(new SettingsPatch(ModelId: "deepseek-r1", ContentFontSize: 16));
        Assert.Equal("deepseek-r1", updated.ModelId);
        Assert.Equal(16, updated.ContentFontSize);
    }

    [Fact]
    public async Task SendMessage_WithoutApiKey_ThrowsInternalWithGuidance()
    {
        var backend = new DeepSeekHarnessBackend(apiKeyProvider: () => null);
        SessionDto session = await backend.CreateSessionAsync();

        HarnessException ex = await Assert.ThrowsAsync<HarnessException>(
            () => backend.SendMessageAsync(session.Id, "你好"));
        Assert.Equal(HarnessErrorCode.Internal, ex.Code);
        Assert.Contains("DEEPSEEK_API_KEY", ex.Message, StringComparison.Ordinal);
        Assert.Contains("secrets.json", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StreamingTurn_EmitsDeltas_And_SendsMultiTurnHistory()
    {
        using var stub = new StubDeepSeekServer();
        var options = new DeepSeekOptions { ApiKey = "test-key", BaseUrl = stub.BaseUrl };
        var backend = new DeepSeekHarnessBackend(options: options);
        SessionDto session = await backend.CreateSessionAsync();

        TurnResult first = await RunTurnAsync(backend, session.Id, "第一问：记住暗号 A-42");
        Assert.Equal(TurnEndStatus.Done, first.End);
        Assert.Empty(first.Errors);
        Assert.Equal("你好，世界", first.Text);

        TurnResult second = await RunTurnAsync(backend, session.Id, "第二问：暗号是什么？");
        Assert.Equal(TurnEndStatus.Done, second.End);
        Assert.Empty(second.Errors);
        Assert.Equal("你好，世界", second.Text);

        SessionDetailDto detail = await backend.GetSessionAsync(session.Id);
        Assert.Equal(4, detail.Nodes.Count);
        Assert.Equal("第一问：记住暗号 A-42", detail.Session.Title);
        Assert.Equal(
            2,
            detail.Nodes.Count(n => n.Role == NodeRole.Assistant && n.Kind == NodeKind.Text && n.Text == "你好，世界"));

        Assert.Equal(2, stub.RequestBodies.Count);
        Assert.All(stub.Authorizations, a => Assert.Equal("Bearer test-key", a));

        using JsonDocument secondRequest = JsonDocument.Parse(stub.RequestBodies[1]);
        string[] roles = [.. secondRequest.RootElement.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("role").GetString() ?? string.Empty)];
        string[] contents = [.. secondRequest.RootElement.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("content").GetString() ?? string.Empty)];
        Assert.Contains("第一问：记住暗号 A-42", contents);
        Assert.Contains("你好，世界", contents);
        Assert.Contains("第二问：暗号是什么？", contents);
        Assert.True(Array.IndexOf(contents, "第一问：记住暗号 A-42") < Array.IndexOf(contents, "你好，世界"));
        Assert.True(Array.IndexOf(contents, "你好，世界") < Array.IndexOf(contents, "第二问：暗号是什么？"));
        Assert.Contains("user", roles);
        Assert.Contains("assistant", roles);
    }

    [Fact]
    public async Task StreamingTurn_RealUsage_FlowsToTurnEnd_AndAssistantSnapshot()
    {
        using var stub = new StubDeepSeekServer
        {
            Usage = new Dictionary<string, object?>
            {
                ["prompt_tokens"] = 9,
                ["completion_tokens"] = 1,
                ["total_tokens"] = 10,
            },
        };
        var options = new DeepSeekOptions { ApiKey = "test-key", BaseUrl = stub.BaseUrl };
        var backend = new DeepSeekHarnessBackend(options: options);
        SessionDto session = await backend.CreateSessionAsync();

        TurnHandleDto handle = await backend.SendMessageAsync(session.Id, "你好", "deepseek-v3");
        TokenUsageDto? usage = null;
        int durationMs = -1;
        await foreach (BackendEvent evt in backend.SubscribeEventsAsync(session.Id, handle.TurnId))
        {
            if (evt is TurnEndEvent end)
            {
                usage = end.Usage;
                durationMs = end.DurationMs;
            }
        }

        Assert.NotNull(usage);
        Assert.Equal(9, usage!.InputTokens);
        Assert.Equal(1, usage.OutputTokens);
        Assert.Equal(10, usage.TotalTokens);
        Assert.True(durationMs >= 0);

        SessionDetailDto detail = await backend.GetSessionAsync(session.Id);
        ChatNodeDto assistant = detail.Nodes.Single(n => n.Role == NodeRole.Assistant);
        Assert.Equal(NodeStatus.Done, assistant.Status);
        Assert.Equal(usage, assistant.Usage);
        Assert.Equal(durationMs, assistant.DurationMs);
    }

    [Fact]
    public async Task AuthFailure_401_EmitsAuthFailedError_AndEndsWithError()
    {
        using var stub = new StubDeepSeekServer { ResponseStatus = 401 };
        var options = new DeepSeekOptions { ApiKey = "bad-key", BaseUrl = stub.BaseUrl };
        var backend = new DeepSeekHarnessBackend(options: options);
        SessionDto session = await backend.CreateSessionAsync();

        TurnResult result = await RunTurnAsync(backend, session.Id, "你好");

        Assert.Equal(TurnEndStatus.Error, result.End);
        ErrorEvent error = Assert.Single(result.Errors);
        Assert.Equal("AuthFailed", error.Code);
        Assert.Contains("401", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NetworkUnreachable_EmitsErrorEvent()
    {
        int closedPort = GetFreePort();
        var options = new DeepSeekOptions
        {
            ApiKey = "test-key",
            BaseUrl = $"http://127.0.0.1:{closedPort}",
            RequestTimeout = TimeSpan.FromSeconds(3),
        };
        var backend = new DeepSeekHarnessBackend(options: options);
        SessionDto session = await backend.CreateSessionAsync();

        TurnResult result = await RunTurnAsync(backend, session.Id, "你好");

        Assert.Equal(TurnEndStatus.Error, result.End);
        ErrorEvent error = Assert.Single(result.Errors);
        Assert.Contains(error.Code, new[] { "NetworkError", "Internal", "Timeout" });
    }

    [Fact]
    public void Bootstrapper_DefaultsToDeepSeek_AndScriptedRemainsForTests()
    {
        using (ServiceProvider defaultProvider = Bootstrapper.Build(
                   store: new InMemorySettingsStore(),
                   clipboard: new NoopClipboardService()))
        {
            Assert.IsType<DeepSeekHarnessBackend>(defaultProvider.GetRequiredService<IHarnessBackend>());
        }

        using (ServiceProvider scriptedProvider = Bootstrapper.Build(
                   options: new ScriptedBackendOptions { ChunkDelayMs = 0 },
                   store: new InMemorySettingsStore(),
                   clipboard: new NoopClipboardService()))
        {
            Assert.IsType<ScriptedHarnessBackend>(scriptedProvider.GetRequiredService<IHarnessBackend>());
        }
    }

    [Fact]
    public async Task SendMessage_UsesActiveProviderBaseUrl_FromRegistry()
    {
        // 用本地桩验证：切换 provider 后，实际请求打到该 provider 的 BaseUrl，而非默认 DeepSeek 地址。
        using var stub = new StubDeepSeekServer();
        var registry = new HmiBuilder.Core.Providers.ProviderRegistry();
        await registry.AddProviderAsync(new HmiBuilder.Core.Models.ProviderUpsertDto(
            "custom", "Custom", stub.BaseUrl, "deepseek-v3", "custom-key"));
        await registry.SetActiveProviderAsync("custom");

        var backend = new DeepSeekHarnessBackend(providerRegistry: registry);
        SessionDto session = await backend.CreateSessionAsync();

        TurnResult result = await RunTurnAsync(backend, session.Id, "你好");

        Assert.Equal(TurnEndStatus.Done, result.End);
        Assert.Equal("你好，世界", result.Text);
        Assert.Single(stub.RequestBodies);
        Assert.All(stub.Authorizations, a => Assert.Equal("Bearer custom-key", a));
    }

    private static async Task<TurnResult> RunTurnAsync(DeepSeekHarnessBackend backend, string sessionId, string text)
    {
        TurnHandleDto handle = await backend.SendMessageAsync(sessionId, text, "deepseek-v3");
        var textBuilder = new StringBuilder();
        var errors = new List<ErrorEvent>();
        TurnEndStatus? end = null;
        await foreach (BackendEvent evt in backend.SubscribeEventsAsync(sessionId, handle.TurnId))
        {
            switch (evt)
            {
                case TextDeltaEvent delta:
                    textBuilder.Append(delta.Text);
                    break;
                case ErrorEvent error:
                    errors.Add(error);
                    break;
                case TurnEndEvent turnEnd:
                    end = turnEnd.Status;
                    break;
            }
        }

        return new TurnResult(textBuilder.ToString(), errors, end);
    }

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private sealed record TurnResult(string Text, List<ErrorEvent> Errors, TurnEndStatus? End);

    /// <summary>本地 OpenAI 兼容桩：返回 SSE 流式 chunk，并记录请求体与 Authorization 头。</summary>
    private sealed class StubDeepSeekServer : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly CancellationTokenSource _cts = new();
        private readonly Task _loop;

        public string BaseUrl { get; }

        public List<string> RequestBodies { get; } = [];

        public List<string> Authorizations { get; } = [];

        public int ResponseStatus { get; set; } = 200;

        public string[] Chunks { get; set; } = ["你好", "，世界"];

        /// <summary>非空时附加到结束 chunk 的 usage 字段（模拟 DeepSeek 真实用量）。</summary>
        public Dictionary<string, object?>? Usage { get; set; }

        public StubDeepSeekServer()
        {
            int port = GetFreePort();
            BaseUrl = $"http://127.0.0.1:{port}";
            _listener.Prefixes.Add(BaseUrl + "/");
            _listener.Start();
            _loop = Task.Run(AcceptLoopAsync);
        }

        public void Dispose()
        {
            _cts.Cancel();
            try
            {
                _listener.Stop();
                _listener.Close();
            }
            catch (ObjectDisposedException)
            {
                // 已释放。
            }

            try
            {
                _loop.Wait(TimeSpan.FromSeconds(2));
            }
            catch (AggregateException)
            {
                // 停止监听时的正常异常。
            }

            _cts.Dispose();
        }

        private async Task AcceptLoopAsync()
        {
            while (!_cts.IsCancellationRequested)
            {
                HttpListenerContext context;
                try
                {
                    context = await _listener.GetContextAsync();
                }
                catch (Exception)
                {
                    break;
                }

                try
                {
                    string body;
                    using (var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8))
                    {
                        body = await reader.ReadToEndAsync();
                    }

                    RequestBodies.Add(body);
                    Authorizations.Add(context.Request.Headers["Authorization"] ?? string.Empty);

                    if (ResponseStatus != 200)
                    {
                        context.Response.StatusCode = ResponseStatus;
                        context.Response.ContentType = "application/json";
                        byte[] errorBody = Encoding.UTF8.GetBytes(
                            "{\"error\":{\"message\":\"invalid api key\",\"type\":\"authentication_error\",\"code\":\"invalid_api_key\"}}");
                        context.Response.OutputStream.Write(errorBody, 0, errorBody.Length);
                        context.Response.Close();
                        continue;
                    }

                    context.Response.StatusCode = 200;
                    context.Response.ContentType = "text/event-stream";
                    context.Response.Headers["Cache-Control"] = "no-cache";
                    var builder = new StringBuilder();
                    foreach (string chunk in Chunks)
                    {
                        builder.Append("data: ").Append(BuildChunk(chunk, null)).Append("\n\n");
                    }

                    builder.Append("data: ").Append(BuildChunk(null, "stop", Usage)).Append("\n\n");
                    builder.Append("data: [DONE]\n\n");
                    byte[] payload = Encoding.UTF8.GetBytes(builder.ToString());
                    context.Response.OutputStream.Write(payload, 0, payload.Length);
                    await context.Response.OutputStream.FlushAsync();
                    context.Response.Close();
                }
                catch (Exception)
                {
                    try
                    {
                        context.Response.Abort();
                    }
                    catch (Exception)
                    {
                        // 忽略桩连接清理异常。
                    }
                }
            }
        }

        private static string BuildChunk(string? content, string? finishReason, Dictionary<string, object?>? usage = null)
        {
            var delta = new Dictionary<string, object?>();
            if (content is not null)
            {
                delta["content"] = content;
            }

            var choice = new Dictionary<string, object?>
            {
                ["index"] = 0,
                ["delta"] = delta,
                ["finish_reason"] = finishReason,
            };
            var root = new Dictionary<string, object?>
            {
                ["id"] = "chatcmpl-stub",
                ["object"] = "chat.completion.chunk",
                ["created"] = 1730000000,
                ["model"] = "deepseek-chat",
                ["choices"] = new object[] { choice },
            };
            if (usage is not null)
            {
                root["usage"] = usage;
            }

            return JsonSerializer.Serialize(root);
        }
    }
}
