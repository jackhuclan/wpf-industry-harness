using HmiBuilder.Core.Errors;
using HmiBuilder.Core.Events;
using HmiBuilder.Core.Mock;
using HmiBuilder.Core.Models;
using HmiBuilder.Tests.Support;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace HmiBuilder.Tests.Core;

/// <summary>审批超时：FakeTimeProvider 推进 120s → 自动 Deny 分支，后续提交 ApprovalClosed。</summary>
public class ApprovalTimeoutTests
{
    [Fact]
    public async Task Approval_Timeout120s_AutoDenies_And_ClosesApproval()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2025, 1, 1, 8, 0, 0, TimeSpan.Zero));
        var options = new ScriptedBackendOptions { ChunkDelayMs = 0, ApprovalTimeout = TimeSpan.FromSeconds(120) };
        ScriptedHarnessBackend backend = new(time, options);

        SessionDto session = await backend.CreateSessionAsync();
        for (int i = 0; i < 3; i++)
        {
            TurnHandleDto advance = await backend.SendMessageAsync(session.Id, $"铺垫 {i + 1}");
            await EventCollector.CollectAsync(backend.SubscribeEventsAsync(session.Id, advance.TurnId));
        }

        TurnHandleDto handle = await backend.SendMessageAsync(session.Id, "执行清理");
        string? approvalId = null;
        List<BackendEvent> events = await EventCollector.CollectAsync(
            backend.SubscribeEventsAsync(session.Id, handle.TurnId),
            evt =>
            {
                if (evt is ApprovalRequestEvent request)
                {
                    approvalId = request.Approval.ApprovalId;
                    time.Advance(TimeSpan.FromSeconds(121));
                }

                return Task.CompletedTask;
            });

        Assert.NotNull(approvalId);
        ApprovalResolvedEvent resolved = events.OfType<ApprovalResolvedEvent>().Single();
        Assert.Equal(ApprovalDecision.Deny, resolved.Decision);
        Assert.Equal(NodeStatus.Error, events.OfType<ToolEndEvent>().Single().Status);
        TurnEndEvent end = events.OfType<TurnEndEvent>().Single();
        Assert.Equal(TurnEndStatus.Done, end.Status);
        Assert.True(end.DurationMs >= 120_000, $"durationMs={end.DurationMs}");

        TurnStartEvent start = events.OfType<TurnStartEvent>().Single();
        string text = string.Concat(events.OfType<TextDeltaEvent>().Where(e => e.NodeId == start.AssistantNodeId).Select(e => e.Text));
        Assert.Equal(MockSeed.ScriptApprovalDeniedText, text);

        HarnessException closed = await Assert.ThrowsAsync<HarnessException>(() => backend.ResolveApprovalAsync(handle.TurnId, approvalId!, ApprovalDecision.Allow));
        Assert.Equal(HarnessErrorCode.ApprovalClosed, closed.Code);
    }
}
