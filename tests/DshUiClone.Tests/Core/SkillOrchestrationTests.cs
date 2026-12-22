using DshUiClone.Core.Hmi.Assembly;
using DshUiClone.Core.Hmi.Plugins;
using DshUiClone.Core.Hmi.Skills;
using Xunit;

namespace DshUiClone.Tests.Core;

/// <summary>阶段 3 对话编排：意图路由 + 领域 skill + 装配方案确认书 的单元测试。</summary>
public class SkillOrchestrationTests
{
    private static IReadOnlyDictionary<string, IPluginManifest> Manifests(params IPluginManifest[] manifests) =>
        manifests.ToDictionary(m => m.Id, m => m, StringComparer.OrdinalIgnoreCase);

    private static PluginManifest ModbusManifest() => new()
    {
        Id = "hmi.driver.modbus-tcp",
        Version = "0.1.0",
        DisplayName = "Modbus TCP 驱动",
        Description = "采集 Modbus TCP 设备点位",
        Capabilities = ["protocol:modbus", "采集", "scada"],
        TopicContracts =
        [
            new TopicContract { Pattern = "device.modbus.*.*", Direction = TopicDirection.Producer, ContractType = "DshUiClone.Core.Hmi.Contracts.IRealtimePoint" },
        ],
    };

    // —— IntentRouter ——

    [Fact]
    public void Router_MatchesScada_ForAcquisitionRequirement()
    {
        var router = new IntentRouter([new ScadaSkill()]);
        IDomainSkill? skill = router.Route("我需要采集 2 台 PLC 的温度和压力数据，做实时监控");

        Assert.NotNull(skill);
        Assert.Equal("hmi.skill.scada", skill!.SkillId);
    }

    [Fact]
    public void Router_ReturnsNull_ForUnrelatedRequirement()
    {
        var router = new IntentRouter([new ScadaSkill()]);
        IDomainSkill? skill = router.Route("帮我写一首诗");

        Assert.Null(skill);
    }

    [Fact]
    public void Router_ReturnsNull_ForEmptyRequirement()
    {
        var router = new IntentRouter([new ScadaSkill()]);
        Assert.Null(router.Route("   "));
    }

    // —— ScadaSkill ——

    [Fact]
    public void ScadaSkill_BuildSpec_WithRequiredAnswersOnly_ProducesDriverPlugin()
    {
        var skill = new ScadaSkill();
        var answers = new Dictionary<string, string>
        {
            ["protocol"] = "Modbus TCP",
            ["device"] = "2 台 PLC",
            ["points"] = "温度、压力",
        };

        AssemblySpec? spec = skill.BuildSpec(answers);

        Assert.NotNull(spec);
        Assert.Equal("hmi.driver.modbus-tcp", Assert.Single(spec!.Plugins).PluginId);
    }

    [Fact]
    public void ScadaSkill_BuildSpec_WithOptionalAlarmAndTrend_AddsPlugins()
    {
        var skill = new ScadaSkill();
        var answers = new Dictionary<string, string>
        {
            ["protocol"] = "Modbus TCP",
            ["device"] = "2 台 PLC",
            ["points"] = "温度、压力",
            ["alarms"] = "是",
            ["trend"] = "是",
        };

        AssemblySpec? spec = skill.BuildSpec(answers);

        Assert.NotNull(spec);
        Assert.Equal(3, spec!.Plugins.Count);
        Assert.Contains(spec.Plugins, p => p.PluginId == "hmi.driver.modbus-tcp");
        Assert.Contains(spec.Plugins, p => p.PluginId == "hmi.logic.alarm-engine");
        Assert.Contains(spec.Plugins, p => p.PluginId == "hmi.ui.trend-chart");
    }

    [Fact]
    public void ScadaSkill_BuildSpec_MissingRequired_ReturnsNull()
    {
        var skill = new ScadaSkill();
        var answers = new Dictionary<string, string>
        {
            ["protocol"] = "Modbus TCP",
            // 缺 device 和 points 两个必答项。
        };

        Assert.Null(skill.BuildSpec(answers));
    }

    [Fact]
    public void ScadaSkill_Questions_HaveThreeRequired()
    {
        var skill = new ScadaSkill();
        Assert.Equal(3, skill.Questions.Count(q => q.Required));
    }

    // —— ProposalBuilder ——

    [Fact]
    public void ProposalBuilder_ProducesItemPerPlugin_PlusAppItem()
    {
        var spec = new AssemblySpec
        {
            AppName = "SCADA 监控",
            Plugins = [new PluginSpec { PluginId = "hmi.driver.modbus-tcp", Parameters = new Dictionary<string, string> { ["host"] = "192.168.1.10" } }],
        };

        AssemblyProposal proposal = ProposalBuilder.Build(spec, Manifests(ModbusManifest()));

        Assert.Equal("SCADA 监控", proposal.AppName);
        Assert.Equal(2, proposal.Items.Count); // app + 1 插件
        Assert.Contains(proposal.Items, i => i.ItemId == "app");
        Assert.Contains(proposal.Items, i => i.ItemId == "hmi.driver.modbus-tcp" && i.Title == "Modbus TCP 驱动");
        Assert.NotEmpty(proposal.ProposalId);
    }

    [Fact]
    public void ProposalBuilder_UsesPluginIdAsTitle_WhenManifestMissing()
    {
        var spec = new AssemblySpec
        {
            AppName = "App",
            Plugins = [new PluginSpec { PluginId = "hmi.unknown" }],
        };

        AssemblyProposal proposal = ProposalBuilder.Build(spec, Manifests());

        ProposalItem item = Assert.Single(proposal.Items, i => i.ItemId == "hmi.unknown");
        Assert.Equal("hmi.unknown", item.Title);
    }
}
