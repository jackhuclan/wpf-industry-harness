namespace HmiBuilder.Core.Skills;

/// <summary>
/// 技能发现结果：一次目录扫描的产出。
/// </summary>
public sealed record SkillDiscoveryResult
{
    /// <summary>成功发现并通过校验的技能（按技能名排序，保证稳定顺序）。</summary>
    public required IReadOnlyList<SkillMetadata> Skills { get; init; }

    /// <summary>被跳过的无效技能及其原因（诊断用，不静默丢弃）。</summary>
    public required IReadOnlyList<SkillDiscoveryError> Errors { get; init; }
}

/// <summary>
/// 单个无效技能的错误记录：哪个目录 / 为什么被跳过。
/// </summary>
public sealed record SkillDiscoveryError
{
    /// <summary>出问题的技能目录（或文件）路径；无法定位时为 null。</summary>
    public string? Path { get; init; }

    /// <summary>跳过原因。</summary>
    public required string Reason { get; init; }
}

/// <summary>
/// 技能发现器：动态扫描 <c>skills/</c> 目录，发现全部 SKILL.md 定义的技能。
///
/// 职责边界：
///  - 负责「发现 + 解析 + 校验」三步流水线，产出 <see cref="SkillDiscoveryResult"/>；
///  - 不维护任何硬编码技能列表——技能完全由磁盘目录决定，新增/删除/更新技能无需改本类；
///  - 单个技能出错（缺 SKILL.md、frontmatter 非法、名字/描述非法）只跳过该技能并记录，
///    绝不让一个坏技能拖垮整次发现。
///
/// 本类零 UI 依赖、零框架依赖，可被 Core 逻辑与 App 前端共用。
/// </summary>
public sealed class SkillDiscoverer
{
    /// <summary>技能入口文件名。</summary>
    public const string EntryFileName = "SKILL.md";

    /// <summary>
    /// 扫描指定目录，发现全部有效技能。
    /// </summary>
    /// <param name="skillsDirectory">skills 目录的绝对路径。</param>
    /// <returns>发现结果（有效技能 + 被跳过技能的错误记录）。</returns>
    public SkillDiscoveryResult Discover(string skillsDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(skillsDirectory);

        var skills = new List<SkillMetadata>();
        var errors = new List<SkillDiscoveryError>();

        if (!Directory.Exists(skillsDirectory))
        {
            // 目录不存在视为空结果，而不是抛异常——调用方可能尚未创建技能目录。
            return new SkillDiscoveryResult { Skills = [], Errors = errors };
        }

        // 只扫描「直接子目录」，每个子目录对应一个技能。
        foreach (string subDir in Directory.EnumerateDirectories(skillsDirectory))
        {
            SkillMetadata? skill = TryLoadSkill(subDir, errors);
            if (skill is not null)
            {
                skills.Add(skill);
            }
        }

        // 稳定排序：按技能名（忽略大小写）排序，保证多次扫描结果一致。
        skills.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));

        return new SkillDiscoveryResult
        {
            Skills = skills,
            Errors = errors,
        };
    }

    /// <summary>
    /// 尝试加载单个技能子目录。成功返回元数据；失败向 errors 追加一条记录并返回 null。
    /// </summary>
    private static SkillMetadata? TryLoadSkill(string subDir, List<SkillDiscoveryError> errors)
    {
        string entryFile = Path.Combine(subDir, EntryFileName);

        if (!File.Exists(entryFile))
        {
            errors.Add(new SkillDiscoveryError
            {
                Path = subDir,
                Reason = $"缺少入口文件 {EntryFileName}。",
            });
            return null;
        }

        string content;
        try
        {
            content = File.ReadAllText(entryFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            errors.Add(new SkillDiscoveryError
            {
                Path = entryFile,
                Reason = $"读取失败：{ex.Message}",
            });
            return null;
        }

        SkillFrontMatter frontMatter = SkillFrontMatterParser.Parse(content);

        SkillValidationResult validation = SkillValidator.Validate(frontMatter.Name, frontMatter.Description);
        if (!validation.IsValid)
        {
            errors.Add(new SkillDiscoveryError
            {
                Path = entryFile,
                Reason = string.Join("；", validation.Problems),
            });
            return null;
        }

        return new SkillMetadata
        {
            Name = frontMatter.Name!.Trim(),
            Description = frontMatter.Description!.Trim(),
            Source = SkillSource.Definition,
            DirectoryPath = subDir,
            EntryFile = entryFile,
        };
    }
}
