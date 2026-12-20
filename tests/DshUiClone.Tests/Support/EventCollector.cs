using System.Diagnostics;
using DshUiClone.Core.Events;

namespace DshUiClone.Tests.Support;

/// <summary>事件流收集助手：消费到流结束（或超时），支持在每个事件到达时执行回调（审批 / 推进时钟）。</summary>
public static class EventCollector
{
    /// <summary>收集全部事件；onEvent 在事件到达后（继续读取前）调用。</summary>
    public static async Task<List<BackendEvent>> CollectAsync(
        IAsyncEnumerable<BackendEvent> stream,
        Func<BackendEvent, Task>? onEvent = null,
        int timeoutMs = 15000)
    {
        var events = new List<BackendEvent>();
        using var cts = new CancellationTokenSource(timeoutMs);
        try
        {
            await foreach (BackendEvent evt in stream.WithCancellation(cts.Token))
            {
                events.Add(evt);
                if (onEvent is not null)
                {
                    await onEvent(evt);
                }
            }
        }
        catch (OperationCanceledException)
        {
            Debug.WriteLine("[EventCollector] timeout");
        }

        return events;
    }
}
