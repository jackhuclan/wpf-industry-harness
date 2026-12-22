using Hmi.Abstractions.Bus;
using Hmi.Abstractions.Plugins;

namespace HmiBuilder.Core.Hmi.Assembly;

/// <summary>
/// 装配描述（决策 D9/D10）：装配引擎的输入 schema。
/// 由「对话编排层」（L5）填写，由「装配代码生成器」（L4）消费。
///
/// 设计原则：装配描述是纯数据（声明式、无逻辑），LLM 只负责把它填满，
/// 代码生成器负责把它转成可编译的 C# 装配代码。二者之间是确定性映射。
/// </summary>
public sealed record AssemblySpec
{
    /// <summary>应用名（用于生成的项目名 / exe 名）。</summary>
    public required string AppName { get; init; }

    /// <summary>要装配的插件列表（按装配顺序）。</summary>
    public required IReadOnlyList<PluginSpec> Plugins { get; init; }

    /// <summary>
    /// 界面模板标识（决策 D25：界面由模板库提供，Agent 不现生成布局）。
    /// 引用 <see cref="Templates.HmiTemplateCatalog"/> 中的某个模板；为空或失效时由装配期回退到默认模板。
    /// 缺省为空字符串，表示「未显式指定」，向后兼容旧装配描述。
    /// </summary>
    public string TemplateId { get; init; } = string.Empty;
}

/// <summary>
/// 单个插件的装配描述：装哪个插件 + 给它什么参数。
/// </summary>
public sealed record PluginSpec
{
    /// <summary>插件唯一标识（须与 manifest.Id 一致，如 hmi.driver.modbus-tcp）。</summary>
    public required string PluginId { get; init; }

    /// <summary>插件参数（键值对，对应 manifest.parameterSchema 描述的字段）。</summary>
    public IReadOnlyDictionary<string, string> Parameters { get; init; } = new Dictionary<string, string>();
}

/// <summary>
/// 装配校验结果：装配描述是否合法、能否装配。
/// </summary>
public sealed record AssemblyValidationResult
{
    /// <summary>是否通过校验。</summary>
    public bool IsValid => Errors.Count == 0;

    /// <summary>错误信息列表（为空表示通过）。</summary>
    public required IReadOnlyList<string> Errors { get; init; }
}

/// <summary>
/// 装配校验器：校验 <see cref="AssemblySpec"/> 是否合法（决策 D14：装配期连接校验）。
/// </summary>
public static class AssemblyValidator
{
    /// <summary>
    /// 校验装配描述。
    /// 规则：
    ///  1. AppName 非空；
    ///  2. 至少一个插件；
    ///  3. 每个 PluginId 都能在插件清单中找到对应 manifest；
    ///  4. 没有重复的 PluginId（同一插件只装配一次）；
    ///  5. topic 契约可连接：每个「订阅(Consumer)」都有对应的「发布(Producer)」（若清单声明了契约）。
    /// </summary>
    public static AssemblyValidationResult Validate(AssemblySpec spec, IReadOnlyDictionary<string, IPluginManifest> availableManifests)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(spec.AppName))
        {
            errors.Add("AppName 不能为空。");
        }

        if (spec.Plugins.Count == 0)
        {
            errors.Add("至少需要装配一个插件。");
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (PluginSpec plugin in spec.Plugins)
        {
            if (!seen.Add(plugin.PluginId))
            {
                errors.Add($"插件 '{plugin.PluginId}' 重复装配。");
            }

            if (!availableManifests.TryGetValue(plugin.PluginId, out IPluginManifest? manifest))
            {
                errors.Add($"插件 '{plugin.PluginId}' 未在可用清单中找到 manifest。");
                continue;
            }

            // 依赖校验：manifest 声明的依赖插件是否也已装配。
            // 核心库（宿主骨架自带，如 hmi.core.contracts）不属于「需装配的插件」，豁免。
            foreach (string dependency in manifest.Dependencies)
            {
                if (IsCoreLibrary(dependency))
                {
                    continue;
                }
                if (!seen.Contains(dependency) && !spec.Plugins.Any(p => string.Equals(p.PluginId, dependency, StringComparison.OrdinalIgnoreCase)))
                {
                    errors.Add($"插件 '{plugin.PluginId}' 依赖 '{dependency}'，但该依赖未装配。");
                }
            }
        }

        // topic 契约连接校验：收集所有 Producer 与 Consumer 的 topic 模式。
        var producers = new List<string>();
        var consumers = new List<string>();
        foreach (PluginSpec plugin in spec.Plugins)
        {
            if (!availableManifests.TryGetValue(plugin.PluginId, out IPluginManifest? manifest))
            {
                continue;
            }
            foreach (ITopicContract contract in manifest.TopicContracts)
            {
                if (contract.Direction == TopicDirection.Producer)
                {
                    producers.Add(contract.Pattern);
                }
                else if (contract.Direction == TopicDirection.Consumer)
                {
                    consumers.Add(contract.Pattern);
                }
            }
        }

        foreach (string consumer in consumers)
        {
            bool hasProducer = producers.Any(p =>
                // 两个 topic 模式「可连接」的判定：
                // 1) 模式完全相同（覆盖同一 topic 空间，最常见的 Producer/Consumer 对接方式）；
                // 2) 或一个模式是另一个的具体实例（如 Producer 用通配、Consumer 用具体 topic）。
                string.Equals(p, consumer, StringComparison.OrdinalIgnoreCase)
                || TopicMatcher.Matches(p, consumer)
                || TopicMatcher.Matches(consumer, p));
            if (!hasProducer)
            {
                errors.Add($"topic 契约 '{consumer}' 被订阅但无对应发布方，连接校验失败。");
            }
        }

        return new AssemblyValidationResult { Errors = errors };
    }

    /// <summary>
    /// 核心库（宿主骨架自带）依赖：不视为「需装配的插件」。
    /// 这些是插件的公共地基，由宿主提供，天然满足依赖。
    /// </summary>
    private static bool IsCoreLibrary(string dependencyId) =>
        dependencyId.StartsWith("hmi.core.", StringComparison.OrdinalIgnoreCase);
}
