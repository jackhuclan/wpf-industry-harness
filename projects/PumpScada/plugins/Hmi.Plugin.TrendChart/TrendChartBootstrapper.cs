using DshUiClone.Core.Hmi.Bus;
using DshUiClone.Core.Hmi.Contracts;
using DshUiClone.Core.Hmi.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Hmi.Plugin.TrendChart;

/// <summary>趋势图插件引导器。</summary>
public sealed class TrendChartBootstrapper : IPluginBootstrapper
{
    public string PluginId => "hmi.ui.trend-chart";

    public void Configure(object serviceCollection)
    {
        var services = (IServiceCollection)serviceCollection;
        services.AddSingleton<ITrendStore, InMemoryTrendStore>();
    }
}

/// <summary>趋势数据存储抽象。</summary>
public interface ITrendStore
{
    /// <summary>记录一个点位值。</summary>
    void Add(IRealtimePoint point);

    /// <summary>获取某点位最近 N 秒的历史值。</summary>
    IReadOnlyList<TrendSample> GetRecent(string pointKey, int windowSeconds);
}

/// <summary>趋势样本。</summary>
public sealed record TrendSample(DateTimeOffset Timestamp, double Value);

/// <summary>内存趋势存储：订阅事件总线，累积点位历史值（阶段 5 占位，未做持久化）。</summary>
public sealed class InMemoryTrendStore : ITrendStore, IDisposable
{
    private readonly Dictionary<string, List<TrendSample>> _history = new(StringComparer.OrdinalIgnoreCase);
    private readonly IDisposable _subscription;

    public InMemoryTrendStore(IEventBus bus)
    {
        _subscription = bus.Subscribe("device.modbus.*.*", (topic, data) =>
        {
            if (data is IRealtimePoint point && point.Value is double value)
            {
                Add(point);
            }
        });
    }

    public void Add(IRealtimePoint point)
    {
        if (point.Value is not double value)
        {
            return;
        }

        if (!_history.TryGetValue(point.PointKey, out List<TrendSample>? list))
        {
            list = [];
            _history[point.PointKey] = list;
        }

        list.Add(new TrendSample(point.Timestamp, value));
    }

    public IReadOnlyList<TrendSample> GetRecent(string pointKey, int windowSeconds)
    {
        if (!_history.TryGetValue(pointKey, out List<TrendSample>? list))
        {
            return [];
        }

        DateTimeOffset cutoff = DateTimeOffset.UtcNow.AddSeconds(-windowSeconds);
        return list.Where(s => s.Timestamp >= cutoff).ToList();
    }

    public void Dispose() => _subscription.Dispose();
}
