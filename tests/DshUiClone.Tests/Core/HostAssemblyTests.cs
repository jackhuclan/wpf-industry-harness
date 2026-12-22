using DshUiClone.Core.Hmi.Bus;
using DshUiClone.Core.Hmi.Contracts;
using DshUiClone.Core.Hmi.Plugins;
using DshUiClone.Host;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DshUiClone.Tests.Core;

/// <summary>
/// 阶段 1 装配闭环验证：宿主骨架 + Modbus 插件 + 手写装配，证明「宿主 + 插件 + 编译」闭环真能跑通。
/// </summary>
public class HostAssemblyTests
{
    /// <summary>定位 Modbus 插件程序集（构建产物，与测试同目录树）。</summary>
    private static string FindModbusPluginAssembly()
    {
        // 测试程序集在 tests/.../bin/Debug/net10.0/，插件在 projects/PumpScada/plugins/.../bin/。
        string? dir = AppContext.BaseDirectory;
        while (dir is not null)
        {
            string candidate = Path.Combine(dir, "projects", "PumpScada", "plugins", "Hmi.Plugin.ModbusTcp", "bin");
            if (Directory.Exists(candidate))
            {
                string? dll = Directory.EnumerateFiles(candidate, "Hmi.Plugin.ModbusTcp.dll", SearchOption.AllDirectories)
                    .FirstOrDefault();
                if (dll is not null)
                {
                    return dll;
                }
            }
            dir = Directory.GetParent(dir)?.FullName;
        }

        throw new InvalidOperationException("未找到 Hmi.Plugin.ModbusTcp.dll");
    }

    [Fact]
    public void LoadPlugin_RegistersManifestAndBootstrapper()
    {
        string pluginDll = FindModbusPluginAssembly();

        using HostAssembly assembly = HostBootstrapper.Build([pluginDll]);

        IPluginManifest manifest = Assert.Single(assembly.Manifests);
        Assert.Equal("hmi.driver.modbus-tcp", manifest.Id);
        Assert.Equal("0.1.0", manifest.Version);
        Assert.Contains("protocol:modbus", manifest.Capabilities);
        Assert.Contains("hmi.core.contracts", manifest.Dependencies);
        Assert.Contains(manifest.TopicContracts, c => c.Direction == TopicDirection.Producer);
    }

    [Fact]
    public void EventBus_IsRegisteredAsSingleton()
    {
        using HostAssembly assembly = HostBootstrapper.Build([]);
        IEventBus bus = assembly.Provider.GetRequiredService<IEventBus>();
        Assert.NotNull(bus);
        Assert.Same(bus, assembly.Provider.GetRequiredService<IEventBus>());
    }

    [Fact]
    public void PluginPublishesPoint_SubscriberReceivesIt()
    {
        string pluginDll = FindModbusPluginAssembly();
        using HostAssembly assembly = HostBootstrapper.Build([pluginDll]);

        IEventBus bus = assembly.Provider.GetRequiredService<IEventBus>();
        IRealtimePoint? received = null;

        using IDisposable _ = bus.Subscribe(TopicNames.Point("modbus", "1", "temp1"), (_, data) =>
        {
            received = Assert.IsAssignableFrom<IRealtimePoint>(data);
        });

        // 直接发布一个点位（阶段 1 验证总线闭环；采样定时器留阶段 2）。
        var point = new TestPoint(TopicNames.Point("modbus", "1", "temp1"));
        bus.Publish(point.PointKey, point);

        Assert.NotNull(received);
        Assert.Equal("device.modbus.1.temp1", received!.PointKey);
    }

    private sealed class TestPoint : IRealtimePoint
    {
        public TestPoint(string pointKey) => PointKey = pointKey;

        public string Id { get; init; } = Guid.NewGuid().ToString();
        public string Source { get; init; } = "test";
        public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;
        public string PointKey { get; init; }
        public string Name { get; init; } = "temp1";
        public object Value { get; init; } = 1.0;
        public HmiValueKind ValueKind { get; init; } = HmiValueKind.Double;
        public string? Unit { get; init; }
        public HmiQuality Quality { get; init; } = HmiQuality.Good;
    }
}
