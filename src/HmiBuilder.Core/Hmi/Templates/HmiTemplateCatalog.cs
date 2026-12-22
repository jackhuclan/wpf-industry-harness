namespace HmiBuilder.Core.Hmi.Templates;

/// <summary>
/// 模板库：内置模板注册表 + 查询能力。
///
/// 职责：
///  - 持有全部可用模板（内置注册，或从模板库 manifest 反序列化加载）；
///  - 按类别筛选、按场景标签匹配（供 Agent 意图匹配与弹窗选择）；
///  - 提供默认模板（未指定时的兜底）。
///
/// 与 <see cref="Hmi.Abstractions.Plugins.IPluginManifest"/> 的「插件库」平行：模板库是「呈现层」资产的注册中心。
/// 本类零 UI 依赖、零框架依赖，可被 Core 逻辑与 App 前端共用。
/// </summary>
public sealed class HmiTemplateCatalog
{
    private readonly IReadOnlyDictionary<string, IHmiTemplate> _byId;
    private readonly IReadOnlyList<IHmiTemplate> _all;

    /// <summary>默认模板标识（未显式指定时的兜底）。</summary>
    public const string DefaultTemplateId = "hmi.template.scada-dashboard";

    /// <summary>
    /// 构造模板库。
    /// </summary>
    /// <param name="templates">内置模板集合（顺序即展示顺序）。</param>
    public HmiTemplateCatalog(IEnumerable<IHmiTemplate> templates)
    {
        _all = templates.ToList();
        _byId = _all.ToDictionary(t => t.TemplateId, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>全部模板（按注册顺序）。</summary>
    public IReadOnlyList<IHmiTemplate> All => _all;

    /// <summary>模板总数。</summary>
    public int Count => _all.Count;

    /// <summary>按唯一标识查找模板；不存在返回 null。</summary>
    public IHmiTemplate? Find(string templateId) =>
        _byId.TryGetValue(templateId, out IHmiTemplate? template) ? template : null;

    /// <summary>按类别筛选模板。</summary>
    public IReadOnlyList<IHmiTemplate> ByCategory(HmiTemplateCategory category) =>
        _all.Where(t => t.Category == category).ToList();

    /// <summary>
    /// 按场景关键词匹配模板：返回所有「适用场景标签」命中任意关键词的模板。
    /// 命中越多排序越靠前（供 Agent 意图匹配 / 推荐）。
    /// </summary>
    /// <param name="keywords">场景关键词（如 ["大屏","监控"]）。</param>
    public IReadOnlyList<IHmiTemplate> MatchScenes(IEnumerable<string> keywords)
    {
        string[] normalized = keywords
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Select(k => k.Trim())
            .ToArray();

        if (normalized.Length == 0)
        {
            return _all;
        }

        return _all
            .Select(t =>
            {
                int hits = t.SuitableScenes.Count(s =>
                    normalized.Any(k => s.Contains(k, StringComparison.OrdinalIgnoreCase)
                        || k.Contains(s, StringComparison.OrdinalIgnoreCase)));
                return (Template: t, Hits: hits);
            })
            .Where(x => x.Hits > 0)
            .OrderByDescending(x => x.Hits)
            .Select(x => x.Template)
            .ToList();
    }

    /// <summary>
    /// 解析模板标识：传入的标识存在则返回之，否则回退到默认模板。
    /// 用于「AssemblySpec.TemplateId 可能为空或失效」时的兜底。
    /// </summary>
    public string ResolveOrDefault(string? templateId) =>
        templateId is not null && _byId.ContainsKey(templateId) ? templateId : DefaultTemplateId;
}
