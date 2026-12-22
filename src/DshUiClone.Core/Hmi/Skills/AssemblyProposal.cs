using DshUiClone.Core.Hmi.Assembly;
using DshUiClone.Core.Hmi.Plugins;

namespace DshUiClone.Core.Hmi.Skills;

/// <summary>
/// 装配方案确认书（决策 Q21/Q22）：skill 收集完需求后，产出一份「最终装配方案」，
/// 供客户逐条勾选确认。只有客户确认后，才触发装配引擎（L4）生成代码。
///
/// 这是「强确认闸门」的最后一环：装配错了的成本（重新生成 + 重新编译 + 重新部署）
/// 远高于多问几句，因此宁可啰嗦，不可猜错。
/// </summary>
public sealed record AssemblyProposal
{
    /// <summary>提案唯一标识（用于沉淀为可复用资产，决策 Q22）。</summary>
    public required string ProposalId { get; init; }

    /// <summary>应用名。</summary>
    public required string AppName { get; init; }

    /// <summary>装配描述（skill 构建的最终方案）。</summary>
    public required Assembly.AssemblySpec Spec { get; init; }

    /// <summary>待客户逐条确认的条目（每个插件一条 + 应用信息一条）。</summary>
    public required IReadOnlyList<ProposalItem> Items { get; init; }
}

/// <summary>
/// 确认书中的一条待确认项。
/// </summary>
public sealed record ProposalItem
{
    /// <summary>条目唯一标识。</summary>
    public required string ItemId { get; init; }

    /// <summary>条目标题（如「Modbus TCP 驱动」）。</summary>
    public required string Title { get; init; }

    /// <summary>条目说明（如「采集 2 台 PLC 的温度/压力点位」）。</summary>
    public required string Description { get; init; }
}

/// <summary>
/// 确认书生成器：把 <see cref="Assembly.AssemblySpec"/> 转成 <see cref="AssemblyProposal"/>。
/// </summary>
public static class ProposalBuilder
{
    /// <summary>
    /// 从装配描述 + 插件清单构建确认书。
    /// </summary>
    /// <param name="spec">装配描述。</param>
    /// <param name="manifests">可用插件清单（用于展示插件显示名）。</param>
    public static AssemblyProposal Build(Assembly.AssemblySpec spec, IReadOnlyDictionary<string, IPluginManifest> manifests)
    {
        var items = new List<ProposalItem>
        {
            new ProposalItem
            {
                ItemId = "app",
                Title = "应用",
                Description = $"应用名：{spec.AppName}",
            },
        };

        foreach (PluginSpec plugin in spec.Plugins)
        {
            string displayName = manifests.TryGetValue(plugin.PluginId, out IPluginManifest? manifest)
                ? manifest.DisplayName
                : plugin.PluginId;

            string description = plugin.Parameters.Count == 0
                ? "无参数"
                : string.Join("；", plugin.Parameters.Select(kv => $"{kv.Key}={kv.Value}"));

            items.Add(new ProposalItem
            {
                ItemId = plugin.PluginId,
                Title = displayName,
                Description = description,
            });
        }

        return new AssemblyProposal
        {
            ProposalId = Guid.NewGuid().ToString("N"),
            AppName = spec.AppName,
            Spec = spec,
            Items = items,
        };
    }
}
