using DshUiClone.Core.Hmi.Assembly;

namespace DshUiClone.Core.Hmi.Skills;

/// <summary>
/// SCADA（数据采集监控）领域 skill（决策 D16：V1 只启用本类）。
/// 覆盖：数据采集、监控界面、趋势图、报警、实时点位。
///
/// 意图匹配：V1 用确定性关键词匹配（不接 LLM），保证可测试、可复现；
/// 阶段 3 后期可替换为 LLM 语义匹配，但 skill 接口不变。
/// </summary>
public sealed class ScadaSkill : IDomainSkill
{
    /// <summary>本 skill 的意图关键词（用于 MatchConfidence 的确定性匹配）。</summary>
    private static readonly string[] IntentKeywords =
    [
        "采集", "监控", "scada", "实时", "点位", "趋势", "报警", "告警",
        "plc", "modbus", "opc", "数据采集", "看板", "仪表", "温控", "压力",
    ];

    public string SkillId => "hmi.skill.scada";

    public string DisplayName => "数据采集监控";

    public IReadOnlyList<string> Capabilities => ["scada", "采集", "监控", "趋势", "报警"];

    public double MatchConfidence(string requirementText)
    {
        if (string.IsNullOrWhiteSpace(requirementText))
        {
            return 0;
        }

        string lower = requirementText.ToLowerInvariant();
        int hits = IntentKeywords.Count(k => lower.Contains(k, StringComparison.OrdinalIgnoreCase));
        // 命中关键词越多置信度越高；至少命中 1 个才给基础分。
        return hits == 0 ? 0 : Math.Min(1.0, 0.5 + hits * 0.1);
    }

    public IReadOnlyList<RequirementQuestion> Questions =>
    [
        new RequirementQuestion
        {
            Id = "protocol",
            Text = "使用哪种通信协议？",
            Required = true,
            Options = ["Modbus TCP", "Modbus RTU", "OPC UA", "西门子 S7"],
        },
        new RequirementQuestion
        {
            Id = "device",
            Text = "设备数量与类型？（如：2 台 PLC）",
            Required = true,
        },
        new RequirementQuestion
        {
            Id = "points",
            Text = "需要采集哪些点位？（如：温度、压力、流量）",
            Required = true,
        },
        new RequirementQuestion
        {
            Id = "alarms",
            Text = "是否需要报警功能？",
            Required = false,
            Options = ["是", "否"],
        },
        new RequirementQuestion
        {
            Id = "trend",
            Text = "是否需要趋势图展示？",
            Required = false,
            Options = ["是", "否"],
        },
        new RequirementQuestion
        {
            Id = "template",
            Text = "选择界面模板（可在弹窗中预览后确定）？",
            Required = false,
            // 选项为模板标识；为空表示由客户在模板弹窗中自由选择或采用默认。
            Options = [],
        },
    ];

    public AssemblySpec? BuildSpec(IReadOnlyDictionary<string, string> answers)
    {
        // 必答项校验（强确认闸门）。
        foreach (RequirementQuestion question in Questions.Where(q => q.Required))
        {
            if (!answers.TryGetValue(question.Id, out string? value) || string.IsNullOrWhiteSpace(value))
            {
                return null; // 缺必答项，需求未收集完整。
            }
        }

        var plugins = new List<PluginSpec>();

        // 根据协议选择协议驱动插件。
        string protocol = answers["protocol"];
        string driverPluginId = protocol switch
        {
            "Modbus TCP" => "hmi.driver.modbus-tcp",
            "Modbus RTU" => "hmi.driver.modbus-rtu",
            "OPC UA" => "hmi.driver.opc-ua",
            "西门子 S7" => "hmi.driver.s7",
            _ => "hmi.driver.modbus-tcp",
        };
        plugins.Add(new PluginSpec { PluginId = driverPluginId });

        // 报警（可选）。
        if (answers.TryGetValue("alarms", out string? alarms) && alarms == "是")
        {
            plugins.Add(new PluginSpec { PluginId = "hmi.logic.alarm-engine" });
        }

        // 趋势图（可选）。
        if (answers.TryGetValue("trend", out string? trend) && trend == "是")
        {
            plugins.Add(new PluginSpec { PluginId = "hmi.ui.trend-chart" });
        }

        // 界面模板（可选）：客户选定的模板标识写入 AssemblySpec.TemplateId；
        // 未选则留空，由装配期回退默认模板（决策 D25）。
        string templateId = answers.TryGetValue("template", out string? template) && !string.IsNullOrWhiteSpace(template)
            ? template.Trim()
            : string.Empty;

        return new AssemblySpec
        {
            AppName = "SCADA 监控",
            Plugins = plugins,
            TemplateId = templateId,
        };
    }
}
