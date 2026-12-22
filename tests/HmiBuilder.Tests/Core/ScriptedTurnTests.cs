using HmiBuilder.Core.Events;
using HmiBuilder.Core.Mock;
using HmiBuilder.Core.Models;
using HmiBuilder.Tests.Support;
using Xunit;

namespace HmiBuilder.Tests.Core;

/// <summary>4 种剧本（文本 / 思考+回复 / 工具 / 需审批）的事件序列与文本累计断言，以及 n%4 轮转。</summary>
public class ScriptedTurnTests
{
    private static ScriptedHarnessBackend CreateBackend()
    {
        return new ScriptedHarnessBackend(TimeProvider.System, new ScriptedBackendOptions { ChunkDelayMs = 0 });
    }

    private static async Task<(TurnHandleDto Handle, List<BackendEvent> Events)> RunTurnAsync(
        ScriptedHarnessBackend backend,
        string sessionId,
        string text,
        ApprovalDecision approval = ApprovalDecision.Allow)
    {
        TurnHandleDto handle = await backend.SendMessageAsync(sessionId, text, "deepseek-v3");
        List<BackendEvent> events = await EventCollector.CollectAsync(
            backend.SubscribeEventsAsync(sessionId, handle.TurnId),
            async evt =>
            {
                if (evt is ApprovalRequestEvent request)
                {
                    await backend.ResolveApprovalAsync(handle.TurnId, request.Approval.ApprovalId, approval);
                }
            });
        return (handle, events);
    }

    private static string JoinDeltas(IEnumerable<BackendEvent> events, string nodeId)
    {
        return string.Concat(events.OfType<TextDeltaEvent>().Where(e => e.NodeId == nodeId).Select(e => e.Text));
    }

    [Fact]
    public async Task Script0_TextReply_Emits_TurnStart_Deltas_TurnEnd()
    {
        ScriptedHarnessBackend backend = CreateBackend();
        SessionDto session = await backend.CreateSessionAsync();

        (TurnHandleDto handle, List<BackendEvent> events) = await RunTurnAsync(backend, session.Id, "第一轮");

        TurnStartEvent start = Assert.IsType<TurnStartEvent>(events[0]);
        Assert.Equal(handle.TurnId, start.TurnId);
        TurnEndEvent end = Assert.IsType<TurnEndEvent>(events[^1]);
        Assert.Equal(TurnEndStatus.Done, end.Status);
        Assert.All(events.Skip(1).Take(events.Count - 2), e => Assert.IsType<TextDeltaEvent>(e));
        Assert.All(events.OfType<TextDeltaEvent>(), e => Assert.Equal(start.AssistantNodeId, e.NodeId));
        Assert.True(events.OfType<TextDeltaEvent>().Count() >= 3);
        Assert.Equal(MockSeed.ScriptTextReply, JoinDeltas(events, start.AssistantNodeId));

        SessionDetailDto detail = await backend.GetSessionAsync(session.Id);
        Assert.Equal(SessionStatus.Idle, detail.Session.Status);
        ChatNodeDto assistant = detail.Nodes.Single(n => n.Role == NodeRole.Assistant);
        Assert.Equal(MockSeed.ScriptTextReply, assistant.Text);
    }

    [Fact]
    public async Task Script1_Reasoning_Then_Reply()
    {
        ScriptedHarnessBackend backend = CreateBackend();
        SessionDto session = await backend.CreateSessionAsync();
        await RunTurnAsync(backend, session.Id, "第一轮");

        (TurnHandleDto handle, List<BackendEvent> events) = await RunTurnAsync(backend, session.Id, "第二轮");

        TurnStartEvent start = Assert.IsType<TurnStartEvent>(events[0]);
        ReasoningStartEvent reasoningStart = Assert.IsType<ReasoningStartEvent>(events[1]);
        Assert.Equal(TurnEndStatus.Done, Assert.IsType<TurnEndEvent>(events[^1]).Status);

        int firstTextDelta = events.FindIndex(e => e is TextDeltaEvent);
        Assert.True(firstTextDelta > 2);
        Assert.All(events.Skip(2).Take(firstTextDelta - 2), e => Assert.IsType<ReasoningDeltaEvent>(e));
        string reasoning = string.Concat(events.OfType<ReasoningDeltaEvent>().Where(e => e.NodeId == reasoningStart.NodeId).Select(e => e.Text));
        Assert.Equal(MockSeed.ScriptReasoning, reasoning);
        Assert.Equal(MockSeed.ScriptReasoningReply, JoinDeltas(events, start.AssistantNodeId));
        Assert.Equal(handle.TurnId, start.TurnId);
    }

    [Fact]
    public async Task Script2_ToolCall_Then_Summary()
    {
        ScriptedHarnessBackend backend = CreateBackend();
        SessionDto session = await backend.CreateSessionAsync();
        await RunTurnAsync(backend, session.Id, "第一轮");
        await RunTurnAsync(backend, session.Id, "第二轮");

        (TurnHandleDto handle, List<BackendEvent> events) = await RunTurnAsync(backend, session.Id, "第三轮");

        TurnStartEvent start = Assert.IsType<TurnStartEvent>(events[0]);
        ToolStartEvent toolStart = Assert.IsType<ToolStartEvent>(events[1]);
        Assert.Equal("read_file", toolStart.Tool.Name);
        Assert.True(events.OfType<ToolDeltaEvent>().Count() >= 3);
        ToolEndEvent toolEnd = events.OfType<ToolEndEvent>().Single();
        Assert.Equal(NodeStatus.Done, toolEnd.Status);
        Assert.Equal(MockSeed.ToolReadOutput, toolEnd.Output);
        Assert.Equal(TurnEndStatus.Done, Assert.IsType<TurnEndEvent>(events[^1]).Status);
        Assert.Equal(MockSeed.ScriptToolSummary, JoinDeltas(events, start.AssistantNodeId));
        Assert.True(events.FindIndex(e => e is ToolEndEvent) < events.FindIndex(e => e is TextDeltaEvent));

        SessionDetailDto detail = await backend.GetSessionAsync(session.Id);
        ChatNodeDto toolNode = detail.Nodes.Single(n => n.Kind == NodeKind.Tool);
        Assert.Equal(NodeStatus.Done, toolNode.Status);
    }

    [Fact]
    public async Task Script3_Approval_Allow_Path()
    {
        ScriptedHarnessBackend backend = CreateBackend();
        SessionDto session = await backend.CreateSessionAsync();
        await RunTurnAsync(backend, session.Id, "第一轮");
        await RunTurnAsync(backend, session.Id, "第二轮");
        await RunTurnAsync(backend, session.Id, "第三轮");

        (TurnHandleDto handle, List<BackendEvent> events) = await RunTurnAsync(backend, session.Id, "第四轮", ApprovalDecision.Allow);

        TurnStartEvent start = Assert.IsType<TurnStartEvent>(events[0]);
        ToolStartEvent toolStart = Assert.IsType<ToolStartEvent>(events[1]);
        Assert.Equal("run_command", toolStart.Tool.Name);
        ApprovalRequestEvent request = Assert.IsType<ApprovalRequestEvent>(events[2]);
        Assert.Equal(ApprovalRisk.Warn, request.Approval.Risk);
        Assert.Equal(MockSeed.ApprovalCommand, request.Approval.Command);
        Assert.Equal("需要执行命令", request.Approval.Headline);

        ApprovalResolvedEvent resolved = Assert.IsType<ApprovalResolvedEvent>(events[3]);
        Assert.Equal(ApprovalDecision.Allow, resolved.Decision);
        ToolEndEvent toolEnd = Assert.IsType<ToolEndEvent>(events[4]);
        Assert.Equal(NodeStatus.Done, toolEnd.Status);
        Assert.Equal(TurnEndStatus.Done, Assert.IsType<TurnEndEvent>(events[^1]).Status);
        Assert.Equal(MockSeed.ScriptApprovalAllowedText, JoinDeltas(events, start.AssistantNodeId));
        Assert.Equal(handle.TurnId, start.TurnId);

        SessionDetailDto detail = await backend.GetSessionAsync(session.Id);
        ChatNodeDto approvalNode = detail.Nodes.Single(n => n.Kind == NodeKind.Approval);
        Assert.Equal(ApprovalDecision.Allow, approvalNode.Approval?.Decision);
    }

    [Fact]
    public async Task ScriptIndex_Rotates_Modulo4()
    {
        ScriptedHarnessBackend backend = CreateBackend();
        SessionDto session = await backend.CreateSessionAsync();
        await RunTurnAsync(backend, session.Id, "第一轮");
        await RunTurnAsync(backend, session.Id, "第二轮");
        await RunTurnAsync(backend, session.Id, "第三轮");
        await RunTurnAsync(backend, session.Id, "第四轮");

        (TurnHandleDto handle, List<BackendEvent> events) = await RunTurnAsync(backend, session.Id, "第五轮");
        TurnStartEvent start = Assert.IsType<TurnStartEvent>(events[0]);
        Assert.Equal(MockSeed.ScriptTextReply, JoinDeltas(events, start.AssistantNodeId));
        Assert.DoesNotContain(events, e => e is ToolStartEvent or ReasoningStartEvent or ApprovalRequestEvent);
        Assert.Equal(TurnEndStatus.Done, Assert.IsType<TurnEndEvent>(events[^1]).Status);
        Assert.Equal("第五轮", (await backend.GetSessionAsync(session.Id)).Nodes.Last(n => n.Role == NodeRole.User).Text);
        Assert.NotNull(handle);
    }
}
