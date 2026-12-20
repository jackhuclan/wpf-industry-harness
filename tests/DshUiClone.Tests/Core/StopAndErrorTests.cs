using DshUiClone.Core.Errors;
using DshUiClone.Core.Events;
using DshUiClone.Core.Mock;
using DshUiClone.Core.Models;
using DshUiClone.Tests.Support;
using Xunit;

namespace DshUiClone.Tests.Core;

/// <summary>停止生成（turn.end Stopped + 保留部分文本）与错误分支（/error 前缀、mock-error 模型）。</summary>
public class StopAndErrorTests
{
    [Fact]
    public async Task StopTurn_MidStream_EmitsTurnEndStopped_And_KeepsPartialText()
    {
        ScriptedHarnessBackend backend = new(TimeProvider.System, new ScriptedBackendOptions { ChunkDelayMs = 1 });
        SessionDto session = await backend.CreateSessionAsync();

        TurnHandleDto handle = await backend.SendMessageAsync(session.Id, "请开始一条长回复");
        bool stopped = false;
        List<BackendEvent> events = await EventCollector.CollectAsync(
            backend.SubscribeEventsAsync(session.Id, handle.TurnId),
            async evt =>
            {
                if (!stopped && evt is TextDeltaEvent)
                {
                    stopped = true;
                    await backend.StopTurnAsync(handle.TurnId);
                }
            });

        TurnEndEvent end = Assert.IsType<TurnEndEvent>(events[^1]);
        Assert.Equal(TurnEndStatus.Stopped, end.Status);

        SessionDetailDto detail = await backend.GetSessionAsync(session.Id);
        ChatNodeDto assistant = detail.Nodes.Single(n => n.Role == NodeRole.Assistant);
        Assert.False(string.IsNullOrEmpty(assistant.Text));
        Assert.NotEqual(MockSeed.ScriptTextReply, assistant.Text);
        Assert.StartsWith(assistant.Text, MockSeed.ScriptTextReply, StringComparison.Ordinal);

        // 幂等：已结束后再停止不抛异常。
        await backend.StopTurnAsync(handle.TurnId);

        // 未知轮次 → NotFound。
        HarnessException missing = await Assert.ThrowsAsync<HarnessException>(() => backend.StopTurnAsync("t_missing"));
        Assert.Equal(HarnessErrorCode.NotFound, missing.Code);
    }

    [Fact]
    public async Task ErrorTextPrefix_EmitsErrorEvent_And_TurnEndError()
    {
        ScriptedHarnessBackend backend = new(TimeProvider.System, new ScriptedBackendOptions { ChunkDelayMs = 0 });
        SessionDto session = await backend.CreateSessionAsync();

        TurnHandleDto handle = await backend.SendMessageAsync(session.Id, "/error 请演示错误");
        List<BackendEvent> events = await EventCollector.CollectAsync(backend.SubscribeEventsAsync(session.Id, handle.TurnId));

        Assert.IsType<TurnStartEvent>(events[0]);
        ErrorEvent error = Assert.IsType<ErrorEvent>(events[1]);
        Assert.Equal(MockSeed.ErrorCode, error.Code);
        Assert.Equal(MockSeed.ErrorMessage, error.Message);
        Assert.Equal(TurnEndStatus.Error, Assert.IsType<TurnEndEvent>(events[^1]).Status);

        SessionDetailDto detail = await backend.GetSessionAsync(session.Id);
        ChatNodeDto errorNode = Assert.Single(detail.Nodes, n => n.Kind == NodeKind.Error);
        Assert.Equal(MockSeed.ErrorCode, errorNode.Error?.Code);
        Assert.Equal(MockSeed.ErrorTitle, errorNode.Error?.Title);
    }

    [Fact]
    public async Task MockErrorModel_EmitsErrorEvent()
    {
        ScriptedHarnessBackend backend = new(TimeProvider.System, new ScriptedBackendOptions { ChunkDelayMs = 0 });
        SessionDto session = await backend.CreateSessionAsync();

        TurnHandleDto handle = await backend.SendMessageAsync(session.Id, "普通文本", "mock-error");
        List<BackendEvent> events = await EventCollector.CollectAsync(backend.SubscribeEventsAsync(session.Id, handle.TurnId));

        Assert.Contains(events, e => e is ErrorEvent { Code: MockSeed.ErrorCode });
        Assert.Equal(TurnEndStatus.Error, events.OfType<TurnEndEvent>().Single().Status);
    }
}
