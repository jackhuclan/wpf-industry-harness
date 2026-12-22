using HmiBuilder.Core.Errors;
using HmiBuilder.Core.Events;
using HmiBuilder.Core.Mock;
using HmiBuilder.Core.Models;
using HmiBuilder.Tests.Support;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace HmiBuilder.Tests.Core;

/// <summary>
/// 契约语义边界补充测试（QA 独立编写）：错误码矩阵、并发发送、标题规则、4 剧本事件时序、
/// 审批 120s 边界 / 停止、单订阅语义、取消、多会话隔离、删除运行中会话。
/// </summary>
public class ContractEdgeCaseTests
{
    private static ScriptedHarnessBackend CreateBackend(int chunkDelayMs = 0, TimeProvider? time = null)
    {
        return new ScriptedHarnessBackend(time ?? TimeProvider.System, new ScriptedBackendOptions { ChunkDelayMs = chunkDelayMs });
    }

    private static async Task<string> CreateWarmedSessionAsync(ScriptedHarnessBackend backend, int warmupTurns)
    {
        SessionDto session = await backend.CreateSessionAsync();
        for (int i = 0; i < warmupTurns; i++)
        {
            TurnHandleDto handle = await backend.SendMessageAsync(session.Id, $"铺垫 {i + 1}");
            await EventCollector.CollectAsync(backend.SubscribeEventsAsync(session.Id, handle.TurnId));
        }

        return session.Id;
    }

    private static async Task DrainAsync(IAsyncEnumerable<BackendEvent> stream)
    {
        await foreach (BackendEvent _ in stream)
        {
        }
    }

    private static async Task<List<BackendEvent>> RunTurnAsync(
        ScriptedHarnessBackend backend,
        string sessionId,
        string text,
        ApprovalDecision approval = ApprovalDecision.Allow,
        string? modelId = null)
    {
        TurnHandleDto handle = await backend.SendMessageAsync(sessionId, text, modelId);
        return await EventCollector.CollectAsync(
            backend.SubscribeEventsAsync(sessionId, handle.TurnId),
            async evt =>
            {
                if (evt is ApprovalRequestEvent request)
                {
                    await backend.ResolveApprovalAsync(handle.TurnId, request.Approval.ApprovalId, approval);
                }
            });
    }

    private static string TypeSequence(IEnumerable<BackendEvent> events)
    {
        var parts = new List<string>();
        string? last = null;
        int count = 0;
        foreach (BackendEvent evt in events)
        {
            if (string.Equals(evt.Type, last, StringComparison.Ordinal))
            {
                count++;
                continue;
            }

            if (last is not null)
            {
                parts.Add(count > 1 ? $"{last}×{count}" : last);
            }

            last = evt.Type;
            count = 1;
        }

        if (last is not null)
        {
            parts.Add(count > 1 ? $"{last}×{count}" : last);
        }

        return string.Join(",", parts);
    }

    [Fact]
    public async Task MissingSessionOrTurn_AllContractMethods_ThrowNotFound()
    {
        ScriptedHarnessBackend backend = CreateBackend();

        Assert.Equal(HarnessErrorCode.NotFound, (await Assert.ThrowsAsync<HarnessException>(() => backend.GetSessionAsync("s_x"))).Code);
        Assert.Equal(HarnessErrorCode.NotFound, (await Assert.ThrowsAsync<HarnessException>(() => backend.RenameSessionAsync("s_x", "名称"))).Code);
        Assert.Equal(HarnessErrorCode.NotFound, (await Assert.ThrowsAsync<HarnessException>(() => backend.DeleteSessionAsync("s_x"))).Code);
        Assert.Equal(HarnessErrorCode.NotFound, (await Assert.ThrowsAsync<HarnessException>(() => backend.SendMessageAsync("s_x", "你好"))).Code);
        Assert.Equal(HarnessErrorCode.NotFound, (await Assert.ThrowsAsync<HarnessException>(() => backend.StopTurnAsync("t_x"))).Code);
        Assert.Equal(HarnessErrorCode.NotFound, (await Assert.ThrowsAsync<HarnessException>(() => backend.ResolveApprovalAsync("t_x", "a_x", ApprovalDecision.Allow))).Code);

        Assert.Equal(HarnessErrorCode.NotFound, (await Assert.ThrowsAsync<HarnessException>(() => DrainAsync(backend.SubscribeEventsAsync("s_x")))).Code);

        SessionDto session = await backend.CreateSessionAsync();
        Assert.Equal(HarnessErrorCode.NotFound, (await Assert.ThrowsAsync<HarnessException>(() => DrainAsync(backend.SubscribeEventsAsync(session.Id, "t_x")))).Code);
    }

    [Fact]
    public async Task Rename_Boundaries_Trim_Exact200_And201Rejected()
    {
        ScriptedHarnessBackend backend = CreateBackend();
        SessionDto blankTitle = await backend.CreateSessionAsync("ws_default", "   ");
        Assert.Equal(MockSeed.DefaultTitle, blankTitle.Title);

        SessionDto custom = await backend.CreateSessionAsync(title: "  自定义标题  ");
        Assert.Equal("自定义标题", custom.Title);

        SessionDto trimmed = await backend.RenameSessionAsync(blankTitle.Id, "  改过的标题  ");
        Assert.Equal("改过的标题", trimmed.Title);

        string exactly200 = new('长', 200);
        SessionDto max = await backend.RenameSessionAsync(blankTitle.Id, exactly200);
        Assert.Equal(exactly200, max.Title);

        Assert.Equal(HarnessErrorCode.BadRequest, (await Assert.ThrowsAsync<HarnessException>(() => backend.RenameSessionAsync(blankTitle.Id, new string('长', 201)))).Code);
        Assert.Equal(HarnessErrorCode.BadRequest, (await Assert.ThrowsAsync<HarnessException>(() => backend.RenameSessionAsync(blankTitle.Id, " \t\n"))).Code);

        // 失败的改名不得改变原标题。
        Assert.Equal(exactly200, (await backend.GetSessionAsync(blankTitle.Id)).Session.Title);
    }

    [Fact]
    public async Task SendMessage_Concurrent_TwoSenders_ExactlyOneWins_OtherTurnRunning()
    {
        ScriptedHarnessBackend backend = CreateBackend(chunkDelayMs: 20);
        SessionDto session = await backend.CreateSessionAsync();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        async Task<(TurnHandleDto? Handle, HarnessErrorCode? Code)> AttemptAsync(string text)
        {
            await gate.Task;
            try
            {
                return (await backend.SendMessageAsync(session.Id, text), null);
            }
            catch (HarnessException ex)
            {
                return (null, ex.Code);
            }
        }

        Task<(TurnHandleDto? Handle, HarnessErrorCode? Code)> a = AttemptAsync("并发 A");
        Task<(TurnHandleDto? Handle, HarnessErrorCode? Code)> b = AttemptAsync("并发 B");
        gate.SetResult();
        (TurnHandleDto? Handle, HarnessErrorCode? Code)[] results = await Task.WhenAll(a, b);

        Assert.Single(results, r => r.Handle is not null);
        Assert.Single(results, r => r.Code == HarnessErrorCode.TurnRunning);

        TurnHandleDto winner = results.Single(r => r.Handle is not null).Handle!;
        SessionDetailDto detail = await backend.GetSessionAsync(session.Id);
        Assert.Single(detail.Nodes, n => n.Role == NodeRole.User);
        Assert.Equal(SessionStatus.Running, detail.Session.Status);

        await backend.StopTurnAsync(winner.TurnId);
    }

    [Fact]
    public async Task EventSequences_MatchPrdTimingTable_ForFourScriptsAndError()
    {
        ScriptedHarnessBackend backend = CreateBackend();
        string sessionId = await CreateWarmedSessionAsync(backend, 0);

        List<BackendEvent> s0 = await RunTurnAsync(backend, sessionId, "第一轮");
        List<BackendEvent> s1 = await RunTurnAsync(backend, sessionId, "第二轮");
        List<BackendEvent> s2 = await RunTurnAsync(backend, sessionId, "第三轮");
        List<BackendEvent> s3 = await RunTurnAsync(backend, sessionId, "第四轮");
        List<BackendEvent> err = await RunTurnAsync(backend, sessionId, "  /error 触发错误");

        // 剧本 0：turn.start → text.delta… → turn.end(Done)
        Assert.Equal("turn.start", s0[0].Type);
        Assert.Equal("turn.end", s0[^1].Type);
        Assert.All(s0.Skip(1).Take(s0.Count - 2), e => Assert.Equal("text.delta", e.Type));
        Assert.Equal(TurnEndStatus.Done, ((TurnEndEvent)s0[^1]).Status);

        // 剧本 1：reasoning 在正文之前
        Assert.StartsWith("turn.start,reasoning.start,reasoning.delta×", TypeSequence(s1));
        Assert.True(s1.FindIndex(e => e is TextDeltaEvent) > s1.FindLastIndex(e => e is ReasoningDeltaEvent));
        Assert.Equal(TurnEndStatus.Done, ((TurnEndEvent)s1[^1]).Status);

        // 剧本 2：tool.start → tool.delta… → tool.end(Done) 在正文之前
        Assert.StartsWith("turn.start,tool.start,tool.delta×", TypeSequence(s2), StringComparison.Ordinal);
        Assert.True(s2.FindIndex(e => e is ToolEndEvent) < s2.FindIndex(e => e is TextDeltaEvent));
        Assert.Equal(NodeStatus.Done, s2.OfType<ToolEndEvent>().Single().Status);
        Assert.Equal(TurnEndStatus.Done, ((TurnEndEvent)s2[^1]).Status);

        // 剧本 3：tool.start → approval.request → approval.resolved → tool.end → text.delta → turn.end
        Assert.StartsWith("turn.start,tool.start,approval.request,approval.resolved,tool.end,text.delta×", TypeSequence(s3));
        Assert.Equal(ApprovalDecision.Allow, s3.OfType<ApprovalResolvedEvent>().Single().Decision);
        Assert.Equal(NodeStatus.Done, s3.OfType<ToolEndEvent>().Single().Status);
        Assert.EndsWith(",turn.end", TypeSequence(s3), StringComparison.Ordinal);
        Assert.Equal(TurnEndStatus.Done, ((TurnEndEvent)s3[^1]).Status);

        // 错误分支：turn.start → error → turn.end(Error)
        Assert.Equal("turn.start,error,turn.end", TypeSequence(err));
        Assert.Equal(TurnEndStatus.Error, ((TurnEndEvent)err[^1]).Status);
        ErrorEvent error = err.OfType<ErrorEvent>().Single();
        Assert.Equal(MockSeed.ErrorCode, error.Code);
        Assert.Equal(MockSeed.ErrorMessage, error.Message);
        Assert.NotNull(error.NodeId);

        // 11 类事件全部出现。
        HashSet<string> observed = [.. s0.Concat(s1).Concat(s2).Concat(s3).Concat(err).Select(e => e.Type)];
        string[] expected =
        [
            "turn.start", "reasoning.start", "reasoning.delta", "text.delta", "tool.start", "tool.delta",
            "tool.end", "approval.request", "approval.resolved", "turn.end", "error",
        ];
        Assert.Equal(expected.OrderBy(t => t, StringComparer.Ordinal), observed.OrderBy(t => t, StringComparer.Ordinal));
    }

    [Fact]
    public async Task UpdatedAt_RefreshedOnTurnEnd_ReordersSessionList()
    {
        ScriptedHarnessBackend backend = CreateBackend();
        SessionDto older = await backend.CreateSessionAsync();
        await Task.Delay(20);
        SessionDto newer = await backend.CreateSessionAsync();

        Assert.Equal([newer.Id, older.Id], (await backend.ListSessionsAsync()).Select(s => s.Id).ToArray());

        await RunTurnAsync(backend, older.Id, "让旧会话浮到最前");

        Assert.Equal([older.Id, newer.Id], (await backend.ListSessionsAsync()).Select(s => s.Id).ToArray());
        Assert.Equal(older.Id, (await backend.ListSessionsAsync()).First().Id);
    }

    [Fact]
    public async Task Snapshot_WhileStreaming_IsRunning_WithPartialAssistantText()
    {
        ScriptedHarnessBackend backend = CreateBackend(chunkDelayMs: 15);
        SessionDto session = await backend.CreateSessionAsync();
        TurnHandleDto handle = await backend.SendMessageAsync(session.Id, "请流式输出");

        SessionDetailDto? snapshot = null;
        await EventCollector.CollectAsync(
            backend.SubscribeEventsAsync(session.Id, handle.TurnId),
            async evt =>
            {
                if (evt is TextDeltaEvent && snapshot is null)
                {
                    snapshot = await backend.GetSessionAsync(session.Id);
                }
            });

        Assert.NotNull(snapshot);
        Assert.Equal(SessionStatus.Running, snapshot!.Session.Status);
        ChatNodeDto assistant = snapshot.Nodes.Single(n => n.Role == NodeRole.Assistant);
        Assert.Equal(NodeStatus.Running, assistant.Status);
        Assert.False(string.IsNullOrEmpty(assistant.Text));
        Assert.True(assistant.Text!.Length < MockSeed.ScriptTextReply.Length);
        Assert.StartsWith(assistant.Text, MockSeed.ScriptTextReply, StringComparison.Ordinal);

        SessionDetailDto final = await backend.GetSessionAsync(session.Id);
        Assert.Equal(SessionStatus.Idle, final.Session.Status);
        Assert.Equal(MockSeed.ScriptTextReply, final.Nodes.Single(n => n.Role == NodeRole.Assistant).Text);
    }

    [Fact]
    public async Task Title_FirstUserMessage_FlattensNewlines_Truncates24_AndIsStableAfterwards()
    {
        ScriptedHarnessBackend backend = CreateBackend();
        SessionDto session = await backend.CreateSessionAsync();
        const string text = "第一行\n第二行\n第三行\n第四行\n第五行\n第六行\n第七行";

        await RunTurnAsync(backend, session.Id, text);
        string title = (await backend.GetSessionAsync(session.Id)).Session.Title;
        Assert.DoesNotContain('\n', title);
        Assert.DoesNotContain('\r', title);
        Assert.True(title.Length <= 24, $"title.Length={title.Length}");
        Assert.StartsWith("第一行 第二行", title, StringComparison.Ordinal);

        await RunTurnAsync(backend, session.Id, "第二条消息不应改变标题");
        Assert.Equal(title, (await backend.GetSessionAsync(session.Id)).Session.Title);

        SessionDto named = await backend.CreateSessionAsync(title: "我的会话");
        await RunTurnAsync(backend, named.Id, "首条消息不改自定义标题");
        Assert.Equal("我的会话", (await backend.GetSessionAsync(named.Id)).Session.Title);
    }

    [Fact]
    public async Task Approval_AutoDeniesOnlyAfter120s_WithFakeTime()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2025, 1, 1, 8, 0, 0, TimeSpan.Zero));
        ScriptedHarnessBackend backend = new(time, new ScriptedBackendOptions { ChunkDelayMs = 0, ApprovalTimeout = TimeSpan.FromSeconds(120) });
        string sessionId = await CreateWarmedSessionAsync(backend, 3);

        TurnHandleDto handle = await backend.SendMessageAsync(sessionId, "执行清理");
        var phase1 = new List<BackendEvent>();
        using (var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(400)))
        {
            try
            {
                await foreach (BackendEvent evt in backend.SubscribeEventsAsync(sessionId, handle.TurnId, cts.Token))
                {
                    phase1.Add(evt);
                    if (evt is ApprovalRequestEvent)
                    {
                        time.Advance(TimeSpan.FromSeconds(119));
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // 预期：120s 未到，流保持等待，由用例取消。
            }
        }

        Assert.Contains(phase1, e => e is ApprovalRequestEvent);
        Assert.DoesNotContain(phase1, e => e is ApprovalResolvedEvent);

        time.Advance(TimeSpan.FromSeconds(2));
        List<BackendEvent> phase2 = await EventCollector.CollectAsync(backend.SubscribeEventsAsync(sessionId, handle.TurnId));
        ApprovalResolvedEvent resolved = phase2.OfType<ApprovalResolvedEvent>().Single();
        Assert.Equal(ApprovalDecision.Deny, resolved.Decision);
        Assert.Equal(NodeStatus.Error, phase2.OfType<ToolEndEvent>().Single().Status);
        Assert.Equal(TurnEndStatus.Done, phase2.OfType<TurnEndEvent>().Single().Status);

        TurnStartEvent start = phase1.OfType<TurnStartEvent>().Single();
        List<BackendEvent> all = [.. phase1, .. phase2];
        string text = string.Concat(all.OfType<TextDeltaEvent>().Where(e => e.NodeId == start.AssistantNodeId).Select(e => e.Text));
        Assert.Equal(MockSeed.ScriptApprovalDeniedText, text);
    }

    [Fact]
    public async Task StopTurn_DuringApprovalWait_EndsStopped_WithoutApprovalResolved()
    {
        ScriptedHarnessBackend backend = CreateBackend();
        string sessionId = await CreateWarmedSessionAsync(backend, 3);

        TurnHandleDto handle = await backend.SendMessageAsync(sessionId, "执行清理");
        string? approvalId = null;
        List<BackendEvent> events = await EventCollector.CollectAsync(
            backend.SubscribeEventsAsync(sessionId, handle.TurnId),
            async evt =>
            {
                if (evt is ApprovalRequestEvent request)
                {
                    approvalId = request.Approval.ApprovalId;
                    await backend.StopTurnAsync(handle.TurnId);
                }
            });

        Assert.NotNull(approvalId);
        Assert.DoesNotContain(events, e => e is ApprovalResolvedEvent);
        Assert.Equal(TurnEndStatus.Stopped, Assert.IsType<TurnEndEvent>(events[^1]).Status);
        Assert.Equal(SessionStatus.Idle, (await backend.GetSessionAsync(sessionId)).Session.Status);

        // 已停止轮次上的审批不可再决议（设计表未细化此分支：NotFound 或 ApprovalClosed 均可接受，但必须是 HarnessException）。
        HarnessException ex = await Assert.ThrowsAsync<HarnessException>(() => backend.ResolveApprovalAsync(handle.TurnId, approvalId!, ApprovalDecision.Allow));
        Assert.True(ex.Code is HarnessErrorCode.NotFound or HarnessErrorCode.ApprovalClosed, ex.Code.ToString());
    }

    [Fact]
    public async Task Subscribe_SecondSubscriberOnSameSession_EndsFirst_AndContinuesToTurnEnd()
    {
        ScriptedHarnessBackend backend = CreateBackend(chunkDelayMs: 15);
        SessionDto session = await backend.CreateSessionAsync();
        TurnHandleDto handle = await backend.SendMessageAsync(session.Id, "请生成一段较长的回复用于观察单订阅语义和取消行为，确保事件流持续足够长的时间");

        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int firstCount = 0;
        Task<string> first = Task.Run(async () =>
        {
            try
            {
                await foreach (BackendEvent _ in backend.SubscribeEventsAsync(session.Id, handle.TurnId))
                {
                    Interlocked.Increment(ref firstCount);
                    firstStarted.TrySetResult();
                }

                return "completed";
            }
            catch (OperationCanceledException)
            {
                return "cancelled";
            }
        });

        await firstStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Task<List<BackendEvent>> second = EventCollector.CollectAsync(backend.SubscribeEventsAsync(session.Id, handle.TurnId));

        string outcome = await first.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(outcome is "cancelled" or "completed", outcome);
        Assert.True(firstCount >= 1);

        List<BackendEvent> rest = await second;
        Assert.Contains(rest, e => e is TurnEndEvent { Status: TurnEndStatus.Done });
    }

    [Fact]
    public async Task Subscribe_HonorsCancellationToken_AndResubscribeDrainsRemainder()
    {
        ScriptedHarnessBackend backend = CreateBackend(chunkDelayMs: 10);
        SessionDto session = await backend.CreateSessionAsync();
        TurnHandleDto handle = await backend.SendMessageAsync(session.Id, "带取消令牌的订阅测试消息，需要足够多的分块以支持中途取消并继续");

        using var cts = new CancellationTokenSource();
        var got = new List<BackendEvent>();
        string outcome = "none";
        try
        {
            await foreach (BackendEvent evt in backend.SubscribeEventsAsync(session.Id, handle.TurnId, cts.Token))
            {
                got.Add(evt);
                if (got.Count == 1)
                {
                    cts.Cancel();
                }
            }

            outcome = "completed";
        }
        catch (OperationCanceledException)
        {
            outcome = "cancelled";
        }

        Assert.Single(got);
        Assert.True(outcome is "cancelled" or "completed", outcome);
        Assert.IsType<TurnStartEvent>(got[0]);

        List<BackendEvent> rest = await EventCollector.CollectAsync(backend.SubscribeEventsAsync(session.Id, handle.TurnId));
        Assert.Contains(rest, e => e is TurnEndEvent { Status: TurnEndStatus.Done });
        Assert.DoesNotContain(rest, e => e is TurnStartEvent);
    }

    [Fact]
    public async Task MultipleSessions_RunInParallel_WithIndependentNodesAndScriptIndex()
    {
        ScriptedHarnessBackend backend = CreateBackend();
        SessionDto a = await backend.CreateSessionAsync();
        SessionDto b = await backend.CreateSessionAsync();

        TurnHandleDto handleA = await backend.SendMessageAsync(a.Id, "会话 A 第一条");
        TurnHandleDto handleB = await backend.SendMessageAsync(b.Id, "会话 B 第一条");
        Assert.NotEqual(handleA.TurnId, handleB.TurnId);

        Task<List<BackendEvent>> pumpA = EventCollector.CollectAsync(backend.SubscribeEventsAsync(a.Id, handleA.TurnId));
        Task<List<BackendEvent>> pumpB = EventCollector.CollectAsync(backend.SubscribeEventsAsync(b.Id, handleB.TurnId));
        List<BackendEvent>[] both = await Task.WhenAll(pumpA, pumpB);

        Assert.All(both, events =>
        {
            Assert.DoesNotContain(events, e => e is ReasoningStartEvent or ToolStartEvent or ApprovalRequestEvent);
            Assert.Equal(TurnEndStatus.Done, events.OfType<TurnEndEvent>().Single().Status);
            Assert.Equal(MockSeed.ScriptTextReply, string.Concat(events.OfType<TextDeltaEvent>().Select(e => e.Text)));
        });

        SessionDetailDto detailA = await backend.GetSessionAsync(a.Id);
        SessionDetailDto detailB = await backend.GetSessionAsync(b.Id);
        Assert.Equal("会话 A 第一条", detailA.Nodes.Single(n => n.Role == NodeRole.User).Text);
        Assert.Equal("会话 B 第一条", detailB.Nodes.Single(n => n.Role == NodeRole.User).Text);
        Assert.Equal(2, detailA.Nodes.Count);
        Assert.Equal(2, detailB.Nodes.Count);
        Assert.Equal("会话 A 第一条", detailA.Session.Title);
        Assert.Equal("会话 B 第一条", detailB.Session.Title);

        // 会话内剧本索引彼此独立：两边第二轮都是剧本 1（思考）。
        TurnHandleDto handleA2 = await backend.SendMessageAsync(a.Id, "会话 A 第二条");
        TurnHandleDto handleB2 = await backend.SendMessageAsync(b.Id, "会话 B 第二条");
        Task<List<BackendEvent>> secondA = EventCollector.CollectAsync(backend.SubscribeEventsAsync(a.Id, handleA2.TurnId));
        Task<List<BackendEvent>> secondB = EventCollector.CollectAsync(backend.SubscribeEventsAsync(b.Id, handleB2.TurnId));
        List<BackendEvent>[] seconds = await Task.WhenAll(secondA, secondB);
        Assert.All(seconds, events => Assert.Contains(events, e => e is ReasoningStartEvent));
    }

    [Fact]
    public async Task DeleteSession_WhileRunning_StopsTurn_AndEndsActiveSubscription()
    {
        ScriptedHarnessBackend backend = CreateBackend(chunkDelayMs: 15);
        SessionDto session = await backend.CreateSessionAsync();
        TurnHandleDto handle = await backend.SendMessageAsync(session.Id, "删除运行中的会话时应停止脚本并结束订阅，这里用一段足够长的文本来观察行为");

        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<string> pump = Task.Run(async () =>
        {
            try
            {
                await foreach (BackendEvent _ in backend.SubscribeEventsAsync(session.Id, handle.TurnId))
                {
                    started.TrySetResult();
                }

                return "completed";
            }
            catch (OperationCanceledException)
            {
                return "cancelled";
            }
        });

        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await backend.DeleteSessionAsync(session.Id);

        string outcome = await pump.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(outcome is "cancelled" or "completed", outcome);
        Assert.Empty(await backend.ListSessionsAsync());
        Assert.Equal(HarnessErrorCode.NotFound, (await Assert.ThrowsAsync<HarnessException>(() => backend.GetSessionAsync(session.Id))).Code);

        // 幂等停止（轮次记录仍可寻址）。
        await backend.StopTurnAsync(handle.TurnId);
    }

    [Fact]
    public async Task StopTurn_OnFinishedTurn_IsIdempotent_AndEmitsNoExtraTurnEnd()
    {
        ScriptedHarnessBackend backend = CreateBackend();
        SessionDto session = await backend.CreateSessionAsync();
        TurnHandleDto handle = await backend.SendMessageAsync(session.Id, "正常结束的一轮");
        await EventCollector.CollectAsync(backend.SubscribeEventsAsync(session.Id, handle.TurnId));

        await backend.StopTurnAsync(handle.TurnId);
        await backend.StopTurnAsync(handle.TurnId);

        // 已完成的 channel 不再产出任何事件。
        List<BackendEvent> extra = await EventCollector.CollectAsync(backend.SubscribeEventsAsync(session.Id, handle.TurnId));
        Assert.Empty(extra);
        Assert.Equal(SessionStatus.Idle, (await backend.GetSessionAsync(session.Id)).Session.Status);
    }

    [Fact]
    public async Task ErrorBranch_MockErrorModel_ThenNextTurnStillUsable()
    {
        ScriptedHarnessBackend backend = CreateBackend();
        SessionDto session = await backend.CreateSessionAsync();

        List<BackendEvent> error = await RunTurnAsync(backend, session.Id, "普通文本", modelId: MockSeed.ErrorModelId);
        Assert.Equal("turn.start,error,turn.end", TypeSequence(error));
        Assert.Equal(TurnEndStatus.Error, ((TurnEndEvent)error[^1]).Status);
        Assert.Equal(SessionStatus.Idle, (await backend.GetSessionAsync(session.Id)).Session.Status);

        List<BackendEvent> next = await RunTurnAsync(backend, session.Id, "错误之后仍可继续对话");
        Assert.Equal("turn.start", next[0].Type);
        Assert.Equal(TurnEndStatus.Done, ((TurnEndEvent)next[^1]).Status);
        Assert.Contains(next, e => e is TextDeltaEvent or ReasoningDeltaEvent);
    }
}
