namespace HmiBuilder.Core.Skills;

/// <summary>
/// SKILL.md 的 frontmatter 解析结果：仅提取技能元数据所需的最小字段。
///
/// SKILL.md 结构约定（见 <c>src/HmiBuilder/skills/README.md</c>）：
/// <code>
/// ---
/// name: grilling
/// description: "..."
/// ---
///
/// &lt;正文&gt;
/// </code>
/// </summary>
public sealed record SkillFrontMatter
{
    /// <summary>frontmatter 声明的技能名（可能缺失或非法，交由校验器处理）。</summary>
    public string? Name { get; init; }

    /// <summary>frontmatter 声明的一句话描述（可能缺失，交由校验器处理）。</summary>
    public string? Description { get; init; }

    /// <summary>frontmatter 之后的正文（技能行为说明，供后续执行阶段读取）。</summary>
    public string Body { get; init; } = string.Empty;
}

/// <summary>
/// SKILL.md frontmatter 解析器：从 SKILL.md 文本中提取 YAML 风格的 frontmatter。
///
/// 设计约束：
///  - 零外部依赖（不引入 YamlDotNet 等库），仅解析本项目约定用到的平铺 <c>key: value</c> 字段；
///  - 只做「提取」，不做「校验」——校验是 <see cref="SkillValidator"/> 的职责，
///    保证解析器可独立测试、职责单一；
///  - 对格式异常（无 frontmatter、分隔符不完整等）返回空字段，由上层决定是否跳过该技能。
/// </summary>
public static class SkillFrontMatterParser
{
    /// <summary>frontmatter 起始/结束分隔符。</summary>
    private const string Delimiter = "---";

    /// <summary>
    /// 解析 SKILL.md 全文，提取 frontmatter 与正文。
    /// </summary>
    /// <param name="content">SKILL.md 的完整文本。</param>
    /// <returns>解析结果。若无 frontmatter，Name/Description 为 null、Body 为全文。</returns>
    public static SkillFrontMatter Parse(string content)
    {
        ArgumentNullException.ThrowIfNull(content);

        // 以换行分隔的文本行；统一处理 \r\n 与 \n。
        string[] lines = content.Replace("\r\n", "\n").Split('\n');

        // 首行必须是 "---" 才是合法 frontmatter，否则视为无 frontmatter。
        if (lines.Length == 0 || lines[0].Trim() != Delimiter)
        {
            return new SkillFrontMatter { Body = content };
        }

        // 定位结束分隔符。
        int end = -1;
        for (int i = 1; i < lines.Length; i++)
        {
            if (lines[i].Trim() == Delimiter)
            {
                end = i;
                break;
            }
        }

        // 只有起始分隔符、没有结束分隔符：视为无 frontmatter（整篇当正文）。
        if (end < 0)
        {
            return new SkillFrontMatter { Body = content };
        }

        string? name = null;
        string? description = null;

        for (int i = 1; i < end; i++)
        {
            string line = lines[i];
            int colon = line.IndexOf(':');
            if (colon <= 0)
            {
                continue; // 无 key:value 结构，跳过（容忍空行 / 注释行）。
            }

            string key = line[..colon].Trim();
            string value = line[(colon + 1)..].Trim();

            // 去掉 value 两端可选的引号（单引号或双引号），去引号后再次 Trim。
            value = StripQuotes(value).Trim();

            switch (key)
            {
                case "name":
                    name = value;
                    break;
                case "description":
                    description = value;
                    break;
                default:
                    // 忽略未知字段（如 future 扩展的触发条件等）。
                    break;
            }
        }

        string body = string.Join('\n', lines[(end + 1)..]).Trim('\n', '\r');

        return new SkillFrontMatter
        {
            Name = name,
            Description = description,
            Body = body,
        };
    }

    /// <summary>去掉字符串两端成对出现的单/双引号。</summary>
    private static string StripQuotes(string value)
    {
        if (value.Length >= 2)
        {
            char first = value[0];
            char last = value[^1];
            if ((first == '"' && last == '"') || (first == '\'' && last == '\''))
            {
                return value[1..^1];
            }
        }

        return value;
    }
}
