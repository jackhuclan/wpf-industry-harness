using DshUiClone.Core.Hmi.Assembly;
using DshUiClone.Core.Hmi.Plugins;
using Xunit;

namespace DshUiClone.Tests.Core;

/// <summary>阶段 2 装配引擎：装配校验 + 代码生成 + 插件解析 的单元测试。</summary>
public class AssemblyEngineTests
{
    private static PluginManifest ModbusManifest() => new()
    {
        Id = "hmi.driver.modbus-tcp",
        Version = "0.1.0",
        DisplayName = "Modbus TCP 驱动",
        Description = "采集 Modbus TCP 设备点位",
        Capabilities = ["protocol:modbus", "采集", "scada"],
        Dependencies = ["hmi.core.contracts"],
        TopicContracts =
        [
            new TopicContract { Pattern = "device.modbus.*.*", Direction = TopicDirection.Producer, ContractType = "DshUiClone.Core.Hmi.Contracts.IRealtimePoint" },
        ],
    };

    private static PluginManifest TrendChartManifest() => new()
    {
        Id = "hmi.ui.trend-chart",
        Version = "0.1.0",
        DisplayName = "趋势图",
        Description = "订阅实时点位并展示趋势",
        Capabilities = ["ui", "trend", "scada"],
        Dependencies = ["hmi.core.contracts"],
        TopicContracts =
        [
            new TopicContract { Pattern = "device.modbus.*.*", Direction = TopicDirection.Consumer, ContractType = "DshUiClone.Core.Hmi.Contracts.IRealtimePoint" },
        ],
    };

    private static IReadOnlyDictionary<string, IPluginManifest> AvailableManifests(params IPluginManifest[] manifests) =>
        manifests.ToDictionary(m => m.Id, m => m, StringComparer.OrdinalIgnoreCase);

    // —— AssemblyValidator ——

    [Fact]
    public void Validate_EmptyAppName_ReportsError()
    {
        var spec = new AssemblySpec { AppName = " ", Plugins = [new PluginSpec { PluginId = "hmi.driver.modbus-tcp" }] };
        AssemblyValidationResult result = AssemblyValidator.Validate(spec, AvailableManifests(ModbusManifest()));
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("AppName"));
    }

    [Fact]
    public void Validate_NoPlugins_ReportsError()
    {
        var spec = new AssemblySpec { AppName = "App", Plugins = [] };
        AssemblyValidationResult result = AssemblyValidator.Validate(spec, AvailableManifests());
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("至少需要"));
    }

    [Fact]
    public void Validate_UnknownPlugin_ReportsError()
    {
        var spec = new AssemblySpec { AppName = "App", Plugins = [new PluginSpec { PluginId = "hmi.unknown" }] };
        AssemblyValidationResult result = AssemblyValidator.Validate(spec, AvailableManifests(ModbusManifest()));
        Assert.Contains(result.Errors, e => e.Contains("hmi.unknown"));
    }

    [Fact]
    public void Validate_DuplicatePlugin_ReportsError()
    {
        var spec = new AssemblySpec
        {
            AppName = "App",
            Plugins =
            [
                new PluginSpec { PluginId = "hmi.driver.modbus-tcp" },
                new PluginSpec { PluginId = "hmi.driver.modbus-tcp" },
            ],
        };
        AssemblyValidationResult result = AssemblyValidator.Validate(spec, AvailableManifests(ModbusManifest()));
        Assert.Contains(result.Errors, e => e.Contains("重复装配"));
    }

    [Fact]
    public void Validate_ConsumerWithoutProducer_ReportsTopicError()
    {
        // 只装趋势图（Consumer），没有 Modbus 驱动（Producer）→ 悬空订阅。
        var spec = new AssemblySpec { AppName = "App", Plugins = [new PluginSpec { PluginId = "hmi.ui.trend-chart" }] };
        AssemblyValidationResult result = AssemblyValidator.Validate(spec, AvailableManifests(TrendChartManifest()));
        Assert.Contains(result.Errors, e => e.Contains("连接校验失败"));
    }

    [Fact]
    public void Validate_ProducerAndConsumerMatch_Passes()
    {
        var spec = new AssemblySpec
        {
            AppName = "App",
            Plugins =
            [
                new PluginSpec { PluginId = "hmi.driver.modbus-tcp" },
                new PluginSpec { PluginId = "hmi.ui.trend-chart" },
            ],
        };
        AssemblyValidationResult result = AssemblyValidator.Validate(spec, AvailableManifests(ModbusManifest(), TrendChartManifest()));
        Assert.True(result.IsValid);
        Assert.Empty(result.Errors);
    }

    // —— AssemblyCodeGenerator ——

    [Fact]
    public void Generate_ProducesDeclarativeCode_WithPluginsAndParameters()
    {
        var spec = new AssemblySpec
        {
            AppName = "SCADA-监控",
            Plugins =
            [
                new PluginSpec
                {
                    PluginId = "hmi.driver.modbus-tcp",
                    Parameters = new Dictionary<string, string> { ["host"] = "192.168.1.10", ["port"] = "502" },
                },
            ],
        };

        string code = AssemblyCodeGenerator.Generate(spec);

        Assert.Contains("SCADA监控Assembly", code);
        Assert.Contains("hmi.driver.modbus-tcp", code);
        Assert.Contains("[\"host\"] = \"192.168.1.10\"", code);
        Assert.Contains("[\"port\"] = \"502\"", code);
    }

    [Fact]
    public void Generate_EmptyAppName_Throws()
    {
        var spec = new AssemblySpec { AppName = "", Plugins = [new PluginSpec { PluginId = "x" }] };
        Assert.Throws<AssemblyGenerationException>(() => AssemblyCodeGenerator.Generate(spec));
    }

    [Fact]
    public void Generate_NoPlugins_Throws()
    {
        var spec = new AssemblySpec { AppName = "App", Plugins = [] };
        Assert.Throws<AssemblyGenerationException>(() => AssemblyCodeGenerator.Generate(spec));
    }

    [Fact]
    public void Generate_EscapesQuotesInParameters()
    {
        var spec = new AssemblySpec
        {
            AppName = "App",
            Plugins = [new PluginSpec { PluginId = "x", Parameters = new Dictionary<string, string> { ["name"] = "a\"b\\c" } }],
        };
        string code = AssemblyCodeGenerator.Generate(spec);
        Assert.Contains("a\\\"b\\\\c", code);
    }

    // —— LocalFilePluginResolver ——

    [Fact]
    public async Task Resolve_ReturnsPlugin_WhenManifestMatches()
    {
        string dir = Directory.CreateTempSubdirectory("plugins").FullName;
        try
        {
            string dllPath = Path.Combine(dir, "Hmi.Plugin.ModbusTcp.dll");
            await File.WriteAllTextAsync(dllPath, "stub");

            var resolver = new LocalFilePluginResolver(dir, path => ModbusManifest());

            ResolvedPlugin? resolved = await resolver.ResolveAsync("hmi.driver.modbus-tcp");

            Assert.NotNull(resolved);
            Assert.Equal(dllPath, resolved!.AssemblyPath);
            Assert.Equal("hmi.driver.modbus-tcp", resolved.Manifest.Id);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task Resolve_ReturnsNull_WhenNoMatch()
    {
        string dir = Directory.CreateTempSubdirectory("plugins").FullName;
        try
        {
            string dllPath = Path.Combine(dir, "Hmi.Plugin.ModbusTcp.dll");
            await File.WriteAllTextAsync(dllPath, "stub");

            var resolver = new LocalFilePluginResolver(dir, path => ModbusManifest());

            ResolvedPlugin? resolved = await resolver.ResolveAsync("hmi.unknown");

            Assert.Null(resolved);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
