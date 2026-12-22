using DshUiClone.Core.Hmi.Bus;
using DshUiClone.Core.Hmi.Contracts;
using DshUiClone.Core.Hmi.Plugins;
using Xunit;

namespace DshUiClone.Tests.Core;

/// <summary>阶段 0 地基：事件总线 + topic 约定 + 插件契约 的单元测试。</summary>
public class HmiBusTests
{
    private sealed class Point : IRealtimePoint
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

    private static Point CreatePoint(string pointKey) => new()
    {
        Id = Guid.NewGuid().ToString(),
        Source = "test",
        Timestamp = DateTimeOffset.UtcNow,
        PointKey = pointKey,
        Name = pointKey,
        Value = 42.0,
        ValueKind = HmiValueKind.Double,
        Unit = "℃",
        Quality = HmiQuality.Good,
    };

    [Fact]
    public void TopicMatcher_ExactMatch_Works()
    {
        Assert.True(TopicMatcher.Matches("device.modbus.1.temp1", "device.modbus.1.temp1"));
        Assert.False(TopicMatcher.Matches("device.modbus.1.temp1", "device.modbus.1.temp2"));
        Assert.False(TopicMatcher.Matches("device.modbus.1.temp1", "device.modbus.1.temp1.extra"));
    }

    [Fact]
    public void TopicMatcher_TrailingWildcard_Works()
    {
        Assert.True(TopicMatcher.Matches("device.modbus.1.*", "device.modbus.1.temp1"));
        Assert.True(TopicMatcher.Matches("device.modbus.1.*", "device.modbus.1.temp1.sub"));
        Assert.False(TopicMatcher.Matches("device.modbus.1.*", "device.modbus.2.temp1"));
    }

    [Fact]
    public void TopicMatcher_SingleLevelWildcard_Works()
    {
        Assert.True(TopicMatcher.Matches("device.#.1.temp1", "device.modbus.1.temp1"));
        Assert.False(TopicMatcher.Matches("device.#.1.temp1", "device.modbus.x.y.1.temp1"));
    }

    [Fact]
    public void TopicMatcher_IsCaseInsensitive()
    {
        Assert.True(TopicMatcher.Matches("DEVICE.MODBUS.1.TEMP1", "device.modbus.1.temp1"));
    }

    [Fact]
    public void TopicNames_BuildExpectedPatterns()
    {
        Assert.Equal("device.modbus.1.temp1", TopicNames.Point("Modbus", "1", "Temp1"));
        Assert.Equal("device.plc.1.status", TopicNames.DeviceStatus("PLC.1"));
        Assert.Equal("alarm.oven.1", TopicNames.Alarm("Oven.1"));
    }

    [Fact]
    public void Publish_DeliversToMatchingSubscriber()
    {
        var bus = new InMemoryEventBus();
        Point? received = null;
        string? receivedTopic = null;
        using var _ = bus.Subscribe("device.modbus.1.*", (topic, data) =>
        {
            receivedTopic = topic;
            received = Assert.IsType<Point>(data);
        });

        Point point = CreatePoint("device.modbus.1.temp1");
        bus.Publish("device.modbus.1.temp1", point);

        Assert.NotNull(received);
        Assert.Equal("device.modbus.1.temp1", receivedTopic);
        Assert.Equal(point.PointKey, received!.PointKey);
    }

    [Fact]
    public void Publish_DoesNotDeliverToNonMatchingSubscriber()
    {
        var bus = new InMemoryEventBus();
        int calls = 0;
        using var _ = bus.Subscribe("device.modbus.2.*", (_, _) => calls++);

        bus.Publish("device.modbus.1.temp1", CreatePoint("device.modbus.1.temp1"));

        Assert.Equal(0, calls);
    }

    [Fact]
    public void Unsubscribe_StopsDelivery()
    {
        var bus = new InMemoryEventBus();
        int calls = 0;
        var sub = bus.Subscribe("device.modbus.1.*", (_, _) => calls++);

        bus.Publish("device.modbus.1.temp1", CreatePoint("device.modbus.1.temp1"));
        Assert.Equal(1, calls);

        sub.Dispose();
        bus.Publish("device.modbus.1.temp1", CreatePoint("device.modbus.1.temp1"));
        Assert.Equal(1, calls);
    }

    [Fact]
    public void FindDanglingSubscriptions_DetectsUnpublishedTopic()
    {
        var bus = new InMemoryEventBus();
        using var _ = bus.Subscribe("device.modbus.9.*", (_, _) => { });

        IReadOnlyList<string> dangling = bus.FindDanglingSubscriptions();
        Assert.Contains("device.modbus.9.*", dangling);
    }

    [Fact]
    public void FindDanglingSubscriptions_Empty_WhenAllSubscriptionsHavePublishers()
    {
        var bus = new InMemoryEventBus();
        using var _ = bus.Subscribe("device.modbus.1.*", (_, _) => { });
        bus.Publish("device.modbus.1.temp1", CreatePoint("device.modbus.1.temp1"));

        Assert.Empty(bus.FindDanglingSubscriptions());
    }

    [Fact]
    public void Manifest_RoundTripsThroughJson()
    {
        var manifest = new PluginManifest
        {
            Id = "hmi.driver.modbus-tcp",
            Version = "1.2.0",
            DisplayName = "Modbus TCP 驱动",
            Description = "采集 Modbus TCP 设备的实时点位",
            Capabilities = ["protocol:modbus", "采集", "scada"],
            Dependencies = ["hmi.core.contracts"],
            TopicContracts =
            [
                new TopicContract { Pattern = "device.modbus.*.*", Direction = TopicDirection.Producer, ContractType = "DshUiClone.Core.Hmi.Contracts.IRealtimePoint" },
            ],
        };

        string json = manifest.ToJson();
        PluginManifest roundTrip = PluginManifest.FromJson(json);

        Assert.Equal(manifest.Id, roundTrip.Id);
        Assert.Equal(manifest.Version, roundTrip.Version);
        Assert.Equal(manifest.Capabilities, roundTrip.Capabilities);
        Assert.Equal(manifest.Dependencies, roundTrip.Dependencies);
        TopicContract contract = Assert.IsType<TopicContract>(Assert.Single(roundTrip.TopicContracts));
        Assert.Equal(TopicDirection.Producer, contract.Direction);
    }

    [Fact]
    public void HmiContractHelper_NormalizesKeys()
    {
        Assert.Equal("device.modbus.1.temp1", HmiContractHelper.NormalizeKey("  Device.ModBus.1.Temp1  "));
    }
}
