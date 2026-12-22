using HmiBuilder.Core.Errors;
using HmiBuilder.Core.Events;
using HmiBuilder.Core.Mock;
using HmiBuilder.Core.Models;
using HmiBuilder.Tests.Support;
using Xunit;

namespace HmiBuilder.Tests.Core;

/// <summary>审批流：Allow / AllowOnce / Deny 分支、重复提交 ApprovalClosed、未知审批 NotFound。</summary>
public class ApprovalFlowTests
{
    private static ScriptedHarnessBackend CreateBackend()
    {
        return new ScriptedHarnessBackend(TimeProvider.System, new ScriptedBackendOptions { ChunkDelayMs = 0 });
    }

    private static async Task<string> AdvanceToApprovalTurnAsync(ScriptedHarnessBackend backend)
    {
        SessionDto session = await backend.CreateSessionAsync();
        for (int i = 0; i < 3; i++)
        {
            TurnHandleDto handle = await backend.SendMessageAsync(session.Id, $"铺垫 {i + 1}");
            await EventCollector.CollectAsync(backend.SubscribeEventsAsync(session.Id, handle.TurnId));
        }

        return session.Id;
    }

    [Fact]
    public async Task DenyBranch_Emits_ToolEndError_And_SkippedText()
    {
        ScriptedHarnessBackend backend = CreateBackend();
        string sessionId = await AdvanceToApprovalTurnAsync(backend);

        TurnHandleDto handle = await backend.SendMessageAsync(sessionId, "执行清理");
        List<BackendEvent> events = await EventCollector.CollectAsync(
            backend.SubscribeEventsAsync(sessionId, handle.TurnId),
            async evt =>
            {
                if (evt is ApprovalRequestEvent request)
                {
                    await backend.ResolveApprovalAsync(handle.TurnId, request.Approval.ApprovalId, ApprovalDecision.Deny);
                }
            });

        ApprovalResolvedEvent resolved = events.OfType<ApprovalResolvedEvent>().Single();
        Assert.Equal(ApprovalDecision.Deny, resolved.Decision);
        ToolEndEvent toolEnd = events.OfType<ToolEndEvent>().Single();
        Assert.Equal(NodeStatus.Error, toolEnd.Status);
        TurnStartEvent start = events.OfType<TurnStartEvent>().Single();
        string text = string.Concat(events.OfType<TextDeltaEvent>().Where(e => e.NodeId == start.AssistantNodeId).Select(e => e.Text));
        Assert.Equal(MockSeed.ScriptApprovalDeniedText, text);
        Assert.Equal(TurnEndStatus.Done, events.OfType<TurnEndEvent>().Single().Status);
    }

    [Fact]
    public async Task AllowOnce_IsAccepted_And_ResolvedEchoesDecision()
    {
        ScriptedHarnessBackend backend = CreateBackend();
        string sessionId = await AdvanceToApprovalTurnAsync(backend);

        TurnHandleDto handle = await backend.SendMessageAsync(sessionId, "执行清理");
        List<BackendEvent> events = await EventCollector.CollectAsync(
            backend.SubscribeEventsAsync(sessionId, handle.TurnId),
            async evt =>
            {
                if (evt is ApprovalRequestEvent request)
                {
                    await backend.ResolveApprovalAsync(handle.TurnId, request.Approval.ApprovalId, ApprovalDecision.AllowOnce);
                }
            });

        ApprovalResolvedEvent resolved = events.OfType<ApprovalResolvedEvent>().Single();
        Assert.Equal(ApprovalDecision.AllowOnce, resolved.Decision);
        Assert.Equal(NodeStatus.Done, events.OfType<ToolEndEvent>().Single().Status);
        Assert.Equal(TurnEndStatus.Done, events.OfType<TurnEndEvent>().Single().Status);
    }

    [Fact]
    public async Task ResolveApproval_UnknownApproval_NotFound_And_Duplicate_ApprovalClosed()
    {
        ScriptedHarnessBackend backend = CreateBackend();
        string sessionId = await AdvanceToApprovalTurnAsync(backend);

        TurnHandleDto handle = await backend.SendMessageAsync(sessionId, "执行清理");
        var captured = new List<Exception>();
        string? approvalId = null;
        await EventCollector.CollectAsync(
            backend.SubscribeEventsAsync(sessionId, handle.TurnId),
            async evt =>
            {
                if (evt is not ApprovalRequestEvent request)
                {
                    return;
                }

                approvalId = request.Approval.ApprovalId;
                try
                {
                    await backend.ResolveApprovalAsync(handle.TurnId, "a_unknown", ApprovalDecision.Allow);
                }
                catch (Exception ex)
                {
                    captured.Add(ex);
                }

                await backend.ResolveApprovalAsync(handle.TurnId, approvalId, ApprovalDecision.Allow);
                try
                {
                    await backend.ResolveApprovalAsync(handle.TurnId, approvalId, ApprovalDecision.Deny);
                }
                catch (Exception ex)
                {
                    captured.Add(ex);
                }
            });

        Assert.NotNull(approvalId);
        Assert.Equal(2, captured.Count);
        HarnessException unknown = Assert.IsType<HarnessException>(captured[0]);
        Assert.Equal(HarnessErrorCode.NotFound, unknown.Code);
        HarnessException closed = Assert.IsType<HarnessException>(captured[1]);
        Assert.Equal(HarnessErrorCode.ApprovalClosed, closed.Code);

        HarnessException unknownTurn = await Assert.ThrowsAsync<HarnessException>(() => backend.ResolveApprovalAsync("t_missing", approvalId!, ApprovalDecision.Allow));
        Assert.Equal(HarnessErrorCode.NotFound, unknownTurn.Code);
    }
}
