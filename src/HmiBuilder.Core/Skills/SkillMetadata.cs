namespace HmiBuilder.Core.Skills;

/// <summary>
/// 技能来源：区分「目录定义型」（SKILL.md 定义，动态扫描）与「代码型」（IDomainSkill 实现，编译期注册）。
/// 统一抽象将两者纳入同一套目录查询机制。
/// </summary>
public enum SkillSource
{
    /// <summary>目录定义型技能：以 <c>skills/&lt;名称&gt;/SKILL.md</c> 为入口，运行时从磁盘发现。</summary>
    Definition,

    /// <summary>代码型技能：实现 <see cref="Hmi.Skills.IDomainSkill"/> 接口，编译期注册。</summary>
    Coded,
}

/// <summary>
/// 技能元数据：一个技能在统一目录中的可检索快照。
///
/// 设计要点：
///  - 无论来源是「目录定义（SKILL.md）」还是「代码实现（IDomainSkill）」，都归一化为本 record，
///    使上层（意图路由、UI 技能列表、检索）无需关心技能来源差异；
///  - 元数据只含「可检索的描述信息」与「定位信息」，不承载技能执行逻辑，
///    执行逻辑由来源各自负责（目录型读 SKILL.md 正文 / 脚本，代码型调用领域 skill 方法）。
/// </summary>
public sealed record SkillMetadata
{
    /// <summary>技能唯一标识（kebab-case，如 <c>grilling</c>、<c>hmi.skill.scada</c>）。</summary>
    public required string Name { get; init; }

    /// <summary>一句话用途描述（意图检索的核心语料）。</summary>
    public required string Description { get; init; }

    /// <summary>技能来源。</summary>
    public required SkillSource Source { get; init; }

    /// <summary>
    /// 定位信息：目录型为 <c>skills/&lt;名称&gt;/</c> 的绝对路径；代码型为 null（无磁盘目录）。
    /// </summary>
    public string? DirectoryPath { get; init; }

    /// <summary>入口文件路径：目录型为 <c>SKILL.md</c> 绝对路径；代码型为 null。</summary>
    public string? EntryFile { get; init; }
}
