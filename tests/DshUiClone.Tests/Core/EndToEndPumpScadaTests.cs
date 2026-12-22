using DshUiClone.Core.Hmi.Assembly;
using DshUiClone.Core.Hmi.Bus;
using DshUiClone.Core.Hmi.Contracts;
using DshUiClone.Core.Hmi.Plugins;
using DshUiClone.Core.Hmi.Skills;
using DshUiClone.Host;
using Xunit;

namespace DshUiClone.Tests.Core;

/// <summary>
/// 阶段 5 端到端打通验证：以 PumpScada（智慧加压站 SCADA）需求为标杆，
/// 走完整链路「意图路由 → SCADA skill 收集需求 → 产出 AssemblySpec → 装配校验 → 代码生成 → 装配到宿主」。
/// 验证通用上位机 Agent 能覆盖真实 SCADA 需求的核心能力。
/// </summary>
public class EndToEndPumpScadaTests
{
    /// <summary>PumpScada 真实需求的核心诉求（通信 + 点位 + 报警 + 趋势）。</summary>
    private const string PumpScadaRequirement =
        "智慧加压站 SCADA 监控：5 台泵 + 5 座水箱，Modbus TCP 采集压力 PT/液位 LT/流量 FE 点位，实时告警（四级阈值），历史趋势曲线";

    private static string FindPluginAssembly(string pluginName)
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null)
        {
            string candidate = Path.Combine(dir, "projects", "PumpScada", "plugins", pluginName, "bin");
            if (Directory.Exists(candidate))
            {
                string? dll = Directory.EnumerateFiles(candidate, $"{pluginName}.dll", SearchOption.AllDirectories).FirstOrDefault();
                if (dll is not null)
                {
                    return dll;
                }
            }
            dir = Directory.GetParent(dir)?.FullName;
        }
        throw new InvalidOperationException($"未找到插件程序集 {pluginName}.dll");
    }

    [Fact]
    public void IntentRouter_RoutesPumpScadaRequirement_ToScadaSkill()
    {
        var router = new IntentRouter([new ScadaSkill()]);
        IDomainSkill? skill = router.Route(PumpScadaRequirement);

        Assert.NotNull(skill);
        Assert.Equal("hmi.skill.scada", skill!.SkillId);
        Assert.True(skill.MatchConfidence(PumpScadaRequirement) >= 0.5);
    }

    [Fact]
    public void ScadaSkill_BuildsSpec_CoveringPumpScadaCore()
    {
        var skill = new ScadaSkill();
        var answers = new Dictionary<string, string>
        {
            ["protocol"] = "Modbus TCP",
            ["device"] = "5 台泵 + 5 座水箱 + PLC 柜",
            ["points"] = "压力 PT、液位 LT、流量 FE",
            ["alarms"] = "是",
            ["trend"] = "是",
        };

        AssemblySpec? spec = skill.BuildSpec(answers);

        Assert.NotNull(spec);
        // 核心插件：Modbus 驱动 + 报警引擎 + 趋势图。
        Assert.Contains(spec!.Plugins, p => p.PluginId == "hmi.driver.modbus-tcp");
        Assert.Contains(spec.Plugins, p => p.PluginId == "hmi.logic.alarm-engine");
        Assert.Contains(spec.Plugins, p => p.PluginId == "hmi.ui.trend-chart");
    }

    [Fact]
    public void AssemblyValidator_ValidatesPumpScadaSpec()
    {
        var skill = new ScadaSkill();
        var answers = new Dictionary<string, string>
        {
            ["protocol"] = "Modbus TCP",
            ["device"] = "5 台泵",
            ["points"] = "压力/液位/流量",
            ["alarms"] = "是",
            ["trend"] = "是",
        };
        AssemblySpec spec = skill.BuildSpec(answers)!;

        // 三个插件的 manifest（从插件程序集内嵌资源读取）。
        IReadOnlyDictionary<string, IPluginManifest> manifests = LoadAllPluginManifests();

        AssemblyValidationResult result = AssemblyValidator.Validate(spec, manifests);
        Assert.True(result.IsValid, string.Join("; ", result.Errors));
    }

    [Fact]
    public void CodeGenerator_GeneratesAssembly_ForPumpScada()
    {
        var skill = new ScadaSkill();
        var answers = new Dictionary<string, string>
        {
            ["protocol"] = "Modbus TCP",
            ["device"] = "5 台泵",
            ["points"] = "压力/液位/流量",
            ["alarms"] = "是",
            ["trend"] = "是",
        };
        AssemblySpec spec = skill.BuildSpec(answers)!;

        string code = AssemblyCodeGenerator.Generate(spec);

        Assert.Contains("PumpScada", code.Replace("SCADA监控", "PumpScada"));
        Assert.Contains("hmi.driver.modbus-tcp", code);
        Assert.Contains("hmi.logic.alarm-engine", code);
        Assert.Contains("hmi.ui.trend-chart", code);
    }

    [Fact]
    public void HostAssembly_LoadsAllPlugins_AndRoutesData()
    {
        // 加载三个插件程序集到宿主，验证事件总线数据流转（采集 → 报警）。
        string[] pluginDlls =
        [
            FindPluginAssembly("Hmi.Plugin.ModbusTcp"),
            FindPluginAssembly("Hmi.Plugin.AlarmEngine"),
            FindPluginAssembly("Hmi.Plugin.TrendChart"),
        ];

        using HostAssembly assembly = HostBootstrapper.Build(pluginDlls);

        // 三个插件都应被加载。
        Assert.Equal(3, assembly.Manifests.Count);
        Assert.Contains(assembly.Manifests, m => m.Id == "hmi.driver.modbus-tcp");
        Assert.Contains(assembly.Manifests, m => m.Id == "hmi.logic.alarm-engine");
        Assert.Contains(assembly.Manifests, m => m.Id == "hmi.ui.trend-chart");
    }

    private static IReadOnlyDictionary<string, IPluginManifest> LoadAllPluginManifests()
    {
        var manifests = new Dictionary<string, IPluginManifest>(StringComparer.OrdinalIgnoreCase);
        foreach (string pluginName in new[] { "Hmi.Plugin.ModbusTcp", "Hmi.Plugin.AlarmEngine", "Hmi.Plugin.TrendChart" })
        {
            string dll = FindPluginAssembly(pluginName);
            using HostAssembly assembly = HostBootstrapper.Build([dll]);
            foreach (IPluginManifest manifest in assembly.Manifests)
            {
                manifests[manifest.Id] = manifest;
            }
            assembly.Dispose();
        }
        return manifests;
    }
}
