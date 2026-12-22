using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hmi.Abstractions.Templates;

/// <summary>
/// 界面模板契约：一类上位机界面「呈现风格」的描述。
///
/// 与插件的区别（决策 D25：Agent 不生成 UI 布局，界面由插件控件 + 宿主布局框架拼出）：
///  - 插件（<see cref="Hmi.Abstractions.Plugins.IPluginManifest"/>）是「能力层」资产（协议驱动 / 报警 / 趋势）；
///  - 模板（本接口）是「呈现层」资产，描述一个界面的布局骨架、主题引用与预览截图。
///
/// 模板是预置的固定布局（由模板库提供），而非 LLM 现生成，保证「一定渲染得出来」。
/// 一个 <see cref="Hmi.Abstractions.Assembly.AssemblySpec"/> 通过 <c>TemplateId</c> 引用某个模板，
/// 生成项目时宿主按该模板渲染界面。
///
/// 本文件零 UI 依赖、零框架依赖，仅供 Core / 插件 / 宿主骨架引用。
/// </summary>
public interface IHmiTemplate
{
    /// <summary>模板唯一标识（小写，点分隔，如 hmi.template.scada-pump）。</summary>
    string TemplateId { get; }

    /// <summary>模板类别（Scada / Hmi / Ui）。</summary>
    HmiTemplateCategory Category { get; }

    /// <summary>人类可读显示名。</summary>
    string DisplayName { get; }

    /// <summary>一句话说明（描述该模板的界面风格与适用场景）。</summary>
    string Description { get; }

    /// <summary>语义化版本。</summary>
    string Version { get; }

    /// <summary>预览截图相对路径（相对模板库 assets 根，如 screenshots/scada/001_xxx.jpg）。</summary>
    string ScreenshotPath { get; }

    /// <summary>适用的业务场景标签（供 Agent 意图匹配，如 ["scada","监控","大屏"]）。</summary>
    IReadOnlyList<string> SuitableScenes { get; }

    /// <summary>引用的主题 token 前缀（默认 hmi-*，与宿主工业主题一致）。</summary>
    string ThemeRef { get; }
}

/// <summary>
/// 模板类别：与 hightopo 业务域的映射约定（按用户确认的分类定义）。
///  - Scada = 工业组态 + 电力能源（实时监控大屏）；
///  - Hmi = 轨道交通 + 电信机房 + 智慧水务（设备/工艺控制面板）；
///  - Ui = 园区楼宇 + 通用看板（数据看板 / BI 仪表盘）。
/// </summary>
public enum HmiTemplateCategory
{
    Scada,
    Hmi,
    Ui,
}

/// <summary>
/// 模板 manifest 的默认实现（对应 manifest.json 中的单个模板条目）。
/// 与 <see cref="Hmi.Abstractions.Plugins.PluginManifest"/> 同构但独立：模板是呈现层资产，插件是能力层资产。
/// </summary>
public sealed class TemplateManifest : IHmiTemplate
{
    public required string TemplateId { get; init; }
    public HmiTemplateCategory Category { get; init; }
    public required string DisplayName { get; init; }
    public required string Description { get; init; }
    public string Version { get; init; } = "1.0.0";
    public required string ScreenshotPath { get; init; }
    public IReadOnlyList<string> SuitableScenes { get; init; } = Array.Empty<string>();
    public string ThemeRef { get; init; } = "hmi";

    /// <summary>从 manifest.json 文本反序列化单个模板。</summary>
    public static TemplateManifest FromJson(string json) =>
        JsonSerializer.Deserialize<TemplateManifest>(json, ManifestJsonOptions)
            ?? throw new InvalidOperationException("模板 manifest 反序列化结果为空。");

    /// <summary>序列化为 manifest.json 文本。</summary>
    public string ToJson() =>
        JsonSerializer.Serialize(this, ManifestJsonOptions);

    /// <summary>
    /// manifest 统一序列化选项：camelCase 命名 + 枚举按名称（字符串）读写，保证往返一致。
    /// </summary>
    private static readonly JsonSerializerOptions ManifestJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };
}
