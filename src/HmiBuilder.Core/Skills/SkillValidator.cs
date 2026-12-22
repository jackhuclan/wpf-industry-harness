namespace HmiBuilder.Core.Skills;

/// <summary>
/// 技能校验结果：一次校验产出「是否通过」+「问题清单」。
/// 校验失败（未通过）的技能会被发现器跳过，但问题会被记录以便诊断（不静默丢弃）。
/// </summary>
public sealed record SkillValidationResult
{
    /// <summary>是否通过校验。</summary>
    public required bool IsValid { get; init; }

    /// <summary>校验未通过时的问题描述（按发现顺序）；通过时为空。</summary>
    public IReadOnlyList<string> Problems { get; init; } = Array.Empty<string>();

    /// <summary>构造「通过」结果。</summary>
    public static SkillValidationResult Success() => new() { IsValid = true };

    /// <summary>构造「失败」结果，携带问题清单。</summary>
    public static SkillValidationResult Failure(params string[] problems) =>
        new() { IsValid = false, Problems = problems.ToList() };
}

/// <summary>
/// 技能校验器：对技能名与描述做规则校验。
///
/// 校验规则：
///  1. <see cref="Name"/> 必填，且符合 kebab-case（小写字母/数字/连字符/点，供代码型技能 <c>hmi.skill.scada</c> 这类点分隔标识使用）；
///  2. <see cref="Description"/> 必填（意图检索依赖它，空描述无法被搜索到）。
///
/// 设计：只做纯函数校验，不读写磁盘，便于单测覆盖全部边界。
/// </summary>
public static class SkillValidator
{
    /// <summary>校验技能名。</summary>
    /// <param name="name">技能名（可能为 null/空白）。</param>
    /// <returns>校验结果。</returns>
    public static SkillValidationResult ValidateName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return SkillValidationResult.Failure("技能名缺失（name 为空或空白）。");
        }

        string trimmed = name.Trim();
        foreach (char c in trimmed)
        {
            bool valid = char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-' || c == '.';
            if (!valid)
            {
                return SkillValidationResult.Failure($"技能名「{trimmed}」含非法字符「{c}」，仅允许小写字母、数字、连字符（-）与点（.）。");
            }
        }

        return SkillValidationResult.Success();
    }

    /// <summary>校验描述。</summary>
    /// <param name="description">一句话描述（可能为 null/空白）。</param>
    /// <returns>校验结果。</returns>
    public static SkillValidationResult ValidateDescription(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return SkillValidationResult.Failure("技能描述缺失（description 为空或空白），无法参与意图检索。");
        }

        return SkillValidationResult.Success();
    }

    /// <summary>
    /// 综合校验一份技能元数据（名 + 描述）。
    /// </summary>
    /// <param name="name">技能名。</param>
    /// <param name="description">技能描述。</param>
    /// <returns>聚合校验结果（合并名与描述的全部问题）。</returns>
    public static SkillValidationResult Validate(string? name, string? description)
    {
        var problems = new List<string>();

        SkillValidationResult nameResult = ValidateName(name);
        if (!nameResult.IsValid)
        {
            problems.AddRange(nameResult.Problems);
        }

        SkillValidationResult descResult = ValidateDescription(description);
        if (!descResult.IsValid)
        {
            problems.AddRange(descResult.Problems);
        }

        return problems.Count == 0
            ? SkillValidationResult.Success()
            : SkillValidationResult.Failure(problems.ToArray());
    }
}
