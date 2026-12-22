using HmiBuilder.Core.Hmi.Skills;

namespace HmiBuilder.Core.Skills;

/// <summary>
/// 统一技能目录：把两类技能纳入同一套查询机制。
///
/// 数据来源（二者合并，均无硬编码列表）：
///  1. 目录定义型（<see cref="SkillSource.Definition"/>）：由 <see cref="SkillDiscoverer"/>
///     动态扫描 <c>skills/</c> 目录得到，随磁盘增删改自动变化；
///  2. 代码型（<see cref="SkillSource.Coded"/>）：由调用方把 <see cref="IDomainSkill"/>
///     领域技能（如 <see cref="ScadaSkill"/>）登记进来，统一转成 <see cref="SkillMetadata"/> 快照。
///
/// 用途：
///  - 意图路由 / 技能检索：<see cref="Search"/> 按关键词在名称与描述上匹配；
///  - UI 技能列表：<see cref="All"/> 返回全部可用技能；
///  - 按名查找：<see cref="Find"/> 定位单个技能。
///
/// 本类零 UI 依赖、零框架依赖，可被 Core 逻辑与 App 前端共用。
/// </summary>
public sealed class SkillCatalog
{
    private readonly IReadOnlyList<SkillMetadata> _all;
    private readonly IReadOnlyDictionary<string, SkillMetadata> _byName;

    /// <summary>
    /// 构造技能目录。
    /// </summary>
    /// <param name="definitionSkills">目录定义型技能（来自发现器）。</param>
    /// <param name="codedSkills">代码型领域技能（IDomainSkill 实现，可选）。</param>
    public SkillCatalog(
        IEnumerable<SkillMetadata> definitionSkills,
        IEnumerable<IDomainSkill>? codedSkills = null)
    {
        ArgumentNullException.ThrowIfNull(definitionSkills);

        var list = new List<SkillMetadata>(definitionSkills);

        if (codedSkills is not null)
        {
            foreach (IDomainSkill skill in codedSkills)
            {
                list.Add(new SkillMetadata
                {
                    Name = skill.SkillId,
                    Description = skill.DisplayName,
                    Source = SkillSource.Coded,
                });
            }
        }

        // 按名称（忽略大小写）去重：定义型与代码型同名时，定义型优先（更具体）。
        var deduped = new List<SkillMetadata>();
        foreach (SkillMetadata skill in list)
        {
            if (deduped.All(existing => !string.Equals(existing.Name, skill.Name, StringComparison.OrdinalIgnoreCase)))
            {
                deduped.Add(skill);
            }
        }

        _all = deduped;
        _byName = _all.ToDictionary(s => s.Name, s => s, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>全部可用技能（目录定义型在前，代码型在后）。</summary>
    public IReadOnlyList<SkillMetadata> All => _all;

    /// <summary>技能总数。</summary>
    public int Count => _all.Count;

    /// <summary>按技能名查找；不存在返回 null。</summary>
    public SkillMetadata? Find(string name) =>
        _byName.TryGetValue(name, out SkillMetadata? skill) ? skill : null;

    /// <summary>按来源筛选。</summary>
    public IReadOnlyList<SkillMetadata> BySource(SkillSource source) =>
        _all.Where(s => s.Source == source).ToList();

    /// <summary>
    /// 关键词检索：在技能名与描述上做不区分大小写的子串匹配。
    /// 命中越多排序越靠前（名称命中权重高于描述命中）。
    /// </summary>
    /// <param name="keywords">检索关键词；为空/全空白时返回全部技能。</param>
    public IReadOnlyList<SkillMetadata> Search(IEnumerable<string>? keywords)
    {
        string[] normalized = (keywords ?? [])
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Select(k => k.Trim())
            .ToArray();

        if (normalized.Length == 0)
        {
            return _all;
        }

        return _all
            .Select(s =>
            {
                int score = 0;
                foreach (string kw in normalized)
                {
                    if (s.Name.Contains(kw, StringComparison.OrdinalIgnoreCase))
                    {
                        score += 2; // 名称命中权重更高。
                    }

                    if (s.Description.Contains(kw, StringComparison.OrdinalIgnoreCase))
                    {
                        score += 1;
                    }
                }

                return (Skill: s, Score: score);
            })
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Skill.Name, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.Skill)
            .ToList();
    }
}
