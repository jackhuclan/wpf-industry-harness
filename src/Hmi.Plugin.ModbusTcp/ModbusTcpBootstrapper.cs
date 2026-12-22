using DshUiClone.Core.Hmi.Bus;
using DshUiClone.Core.Hmi.Contracts;
using DshUiClone.Core.Hmi.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Hmi.Plugin.ModbusTcp;

/// <summary>
/// Modbus TCP 驱动插件引导器：向宿主注册本插件提供的服务。
/// 阶段 1 用模拟数据源（<see cref="ModbusSimulatedDataSource"/>）验证装配闭环；
/// 阶段 2 起替换为真实 Modbus TCP 通信实现。
/// </summary>
public sealed class ModbusTcpBootstrapper : IPluginBootstrapper
{
    /// <summary>插件唯一标识，与 manifest.json 的 id 一致。</summary>
    public string PluginId => "hmi.driver.modbus-tcp";

    /// <summary>向依赖注入容器注册本插件服务。</summary>
    public void Configure(object serviceCollection)
    {
        var services = (IServiceCollection)serviceCollection;
        services.AddSingleton<IModbusDataSource, ModbusSimulatedDataSource>();
    }
}

/// <summary>
/// Modbus 数据源抽象：插件内部契约，真实实现（阶段 2）与模拟实现（阶段 1）都实现它。
/// </summary>
public interface IModbusDataSource
{
    /// <summary>读取一个保持寄存器的值。</summary>
    double ReadHoldingRegister(int address);
}

/// <summary>
/// 模拟数据源：阶段 1 占位，产出确定性的正弦波动点位值，避免随机导致测试不稳定。
/// </summary>
public sealed class ModbusSimulatedDataSource : IModbusDataSource
{
    public double ReadHoldingRegister(int address)
    {
        // 确定性波形：sin(地址 + 1)，便于装配闭环验证（值可预测）。
        return Math.Sin(address + 1);
    }
}

/// <summary>
/// Modbus 点位采样服务：定时从数据源读取寄存器，发布为 <see cref="IRealtimePoint"/>。
/// </summary>
public sealed class ModbusSampler
{
    private readonly IEventBus _bus;
    private readonly IModbusDataSource _source;
    private readonly string _deviceId;

    public ModbusSampler(IEventBus bus, IModbusDataSource source, string deviceId)
    {
        _bus = bus;
        _source = source;
        _deviceId = deviceId;
    }

    /// <summary>发布一个点位到事件总线。</summary>
    public void PublishPoint(string name, int address)
    {
        double value = _source.ReadHoldingRegister(address);
        var point = new ModbusRealtimePoint
        {
            Id = Guid.NewGuid().ToString(),
            Source = $"device.modbus.{_deviceId}",
            Timestamp = DateTimeOffset.UtcNow,
            PointKey = TopicNames.Point("modbus", _deviceId, name),
            Name = name,
            Value = value,
            ValueKind = HmiValueKind.Double,
            Quality = HmiQuality.Good,
        };

        _bus.Publish(point.PointKey, point);
    }
}

/// <summary>Modbus 实时点位实现。</summary>
internal sealed class ModbusRealtimePoint : IRealtimePoint
{
    public required string Id { get; init; }
    public required string Source { get; init; }
    public DateTimeOffset Timestamp { get; init; }
    public required string PointKey { get; init; }
    public required string Name { get; init; }
    public required object Value { get; init; }
    public HmiValueKind ValueKind { get; init; }
    public string? Unit { get; init; }
    public HmiQuality Quality { get; init; }
}
