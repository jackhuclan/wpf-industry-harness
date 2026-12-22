using DshUiClone.Core.Hmi.Bus;
using DshUiClone.Core.Hmi.Contracts;
using DshUiClone.Core.Hmi.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Hmi.Plugin.AlarmEngine;

/// <summary>报警引擎插件引导器。</summary>
public sealed class AlarmEngineBootstrapper : IPluginBootstrapper
{
    public string PluginId => "hmi.logic.alarm-engine";

    public void Configure(object serviceCollection)
    {
        var services = (IServiceCollection)serviceCollection;
        services.AddSingleton<IAlarmEngine, ThresholdAlarmEngine>();
    }
}

/// <summary>报警引擎抽象。</summary>
public interface IAlarmEngine
{
    /// <summary>评估一个实时点位，返回触发的报警（若无则 null）。</summary>
    IAlarmEvent? Evaluate(IRealtimePoint point);
}

/// <summary>
/// 阈值报警引擎：阶段 5 占位实现，按点位键匹配规则，判断超限。
/// 四级阈值/死区/确认/抑制在后续阶段补全。
/// </summary>
public sealed class ThresholdAlarmEngine : IAlarmEngine
{
    private readonly IReadOnlyDictionary<string, AlarmRule> _rules;

    public ThresholdAlarmEngine()
    {
        // 阶段 5 内置两条规则（对应 PumpScada 核心场景），后续从 alarms.json 加载。
        _rules = new Dictionary<string, AlarmRule>(StringComparer.OrdinalIgnoreCase)
        {
            ["device.modbus.1.temp1"] = new AlarmRule("TEMP_HIGH", AlarmSeverity.Critical, HighHigh: 845, High: 800),
            ["device.modbus.1.pressure2"] = new AlarmRule("PRESSURE_HIGH", AlarmSeverity.Warning, High: 1.25),
        };
    }

    public IAlarmEvent? Evaluate(IRealtimePoint point)
    {
        if (!_rules.TryGetValue(point.PointKey, out AlarmRule? rule))
        {
            return null;
        }

        if (point.Value is not double value)
        {
            return null;
        }

        if (rule.HighHigh is double hh && value > hh)
        {
            return CreateAlarm(point, rule.AlarmCode, rule.Severity, $"超高高限（{value} > {hh}）");
        }
        if (rule.High is double h && value > h)
        {
            return CreateAlarm(point, rule.AlarmCode, rule.Severity, $"超上限（{value} > {h}）");
        }

        return null;
    }

    private static IAlarmEvent CreateAlarm(IRealtimePoint point, string code, AlarmSeverity severity, string message) =>
        new AlarmEvent
        {
            Id = Guid.NewGuid().ToString(),
            Source = "alarm.engine",
            Timestamp = DateTimeOffset.UtcNow,
            AlarmCode = code,
            Severity = severity,
            PointKey = point.PointKey,
            Message = message,
            State = AlarmState.Active,
            AcknowledgedBy = null,
        };
}

/// <summary>报警规则。</summary>
public sealed record AlarmRule(string AlarmCode, AlarmSeverity Severity, double? HighHigh = null, double? High = null);

/// <summary>报警事件实现。</summary>
internal sealed class AlarmEvent : IAlarmEvent
{
    public required string Id { get; init; }
    public required string Source { get; init; }
    public DateTimeOffset Timestamp { get; init; }
    public required string AlarmCode { get; init; }
    public AlarmSeverity Severity { get; init; }
    public string? PointKey { get; init; }
    public required string Message { get; init; }
    public AlarmState State { get; init; }
    public string? AcknowledgedBy { get; init; }
}
