using DshUiClone.Core.Hmi.Plugins;

namespace DshUiClone.Core.Hmi.Skills;

/// <summary>
/// 领域 skill（决策 D8）：一类上位机场景的「提问与装配策略」。
///
/// 职责边界：
///  - 领域 skill 只负责「识别自己是否匹配客户需求」+「收集需求填满 <see cref="Assembly.AssemblySpec"/>」；
///  - 不负责代码生成（那是装配引擎 L4 的职责）；
///  - 不直接调用 LLM（LLM 由编排层 L5 统一调度，skill 只声明「需要问什么」）。
///
/// 六类 skill（决策 D8，分期）：SCADA（V1 启用）、设备控制/配方、报表、数字孪生、MES/EAP、视觉检测（二期）。
/// </summary>
public interface IDomainSkill
{
    /// <summary>skill 唯一标识（如 hmi.skill.scada）。</summary>
    string SkillId { get; }

    /// <summary>领域名称（如「数据采集监控」）。</summary>
    string DisplayName { get; }

    /// <summary>本 skill 覆盖的能力标签（用于意图路由匹配）。</summary>
    IReadOnlyList<string> Capabilities { get; }

    /// <summary>
    /// 判断客户需求是否属于本 skill 的领域。
    /// 由意图路由调用，返回置信度（0~1）；路由选择置信度最高的 skill。
    /// </summary>
    /// <param name="requirementText">客户原始需求文本。</param>
    double MatchConfidence(string requirementText);

    /// <summary>
    /// 本 skill 收集需求时需要向客户提出的问题清单（强确认闸门，决策 Q21）。
    /// 每个问题是一步，客户回答后才进入下一步。
    /// </summary>
    IReadOnlyList<RequirementQuestion> Questions { get; }

    /// <summary>
    /// 根据客户已回答的需求，构建装配描述（<see cref="Assembly.AssemblySpec"/>）。
    /// 当需求尚未收集完整时，返回 null 并附带缺项提示。
    /// </summary>
    /// <param name="answers">客户对 <see cref="Questions"/> 的回答（键 = 问题 Id，值 = 回答）。</param>
    Assembly.AssemblySpec? BuildSpec(IReadOnlyDictionary<string, string> answers);
}

/// <summary>
/// 需求问题（强确认闸门的一步）。
/// </summary>
public sealed record RequirementQuestion
{
    /// <summary>问题唯一标识（如 protocol）。</summary>
    public required string Id { get; init; }

    /// <summary>问题文本（如「使用哪种通信协议？」）。</summary>
    public required string Text { get; init; }

    /// <summary>是否必答（必答项未答则不能继续）。</summary>
    public bool Required { get; init; } = true;

    /// <summary>可选答案（若提供，则限定范围；为空表示自由文本）。</summary>
    public IReadOnlyList<string>? Options { get; init; }
}

/// <summary>
/// 意图路由（决策 D8）：根据客户需求文本，路由到最匹配的领域 skill。
/// </summary>
public sealed class IntentRouter
{
    private readonly IReadOnlyList<IDomainSkill> _skills;

    public IntentRouter(IEnumerable<IDomainSkill> skills)
    {
        _skills = skills.ToList();
    }

    /// <summary>
    /// 路由：返回置信度最高的 skill。
    /// </summary>
    /// <param name="requirementText">客户需求文本。</param>
    /// <returns>匹配的 skill；若没有任何 skill 匹配，返回 null。</returns>
    public IDomainSkill? Route(string requirementText)
    {
        if (string.IsNullOrWhiteSpace(requirementText) || _skills.Count == 0)
        {
            return null;
        }

        IDomainSkill? best = null;
        double bestConfidence = 0;
        foreach (IDomainSkill skill in _skills)
        {
            double confidence = skill.MatchConfidence(requirementText);
            if (confidence > bestConfidence)
            {
                bestConfidence = confidence;
                best = skill;
            }
        }

        // 阈值：置信度过低视为无法匹配。
        return bestConfidence >= 0.5 ? best : null;
    }
}
