using System.Text.Json;
using System.Text.Json.Serialization;

namespace DshUiClone.Core.Hmi.Plugins;

/// <summary>
/// 插件五件套契约（决策 D12）。一个「插件」= 一个 NuGet 包，包含：
///   1. 代码：实现 <see cref="IPluginBootstrapper"/>，向依赖注入容器注册服务/算子/协议驱动；
///   2. manifest.json：能力标签 + 参数 schema + 依赖 + 版本 + 宿主兼容（本文件 <see cref="IPluginManifest"/>）；
///   3. README/用法说明：Agent 的检索语料来源；
///   4. 默认配置样例：装配时可直接套用的模板；
///   5. 契约声明：发布/订阅哪些 topic 及数据 schema（<see cref="ITopicContract"/>）。
///
/// manifest 是灵魂：它是「Agent 能否检索到、能否自动装配」的前提。没有 manifest 的 dll 不算插件。
/// </summary>

/// <summary>
/// 插件引导器：宿主骨架扫描 plugins 目录，反射加载实现本接口的类型并调用
/// <see cref="Configure"/> 完成服务注册。这是插件被「装配」进应用的唯一入口。
///
/// 约定：每个插件包内应有一个 public 类型实现本接口（类型名任意），宿主通过程序集扫描发现。
/// </summary>
public interface IPluginBootstrapper
{
    /// <summary>插件唯一标识（如「hmi.driver.modbus-tcp」），须与 manifest.Id 一致。</summary>
    string PluginId { get; }

    /// <summary>
    /// 向依赖注入容器注册本插件提供的服务。
    /// 用 <see cref="Microsoft.Extensions.DependencyInjection.IServiceCollection"/> 而非具体类型，
    /// 以便宿主骨架以统一方式装配。
    /// </summary>
    void Configure(object serviceCollection);
}

/// <summary>
/// 插件 manifest（manifest.json 的反序列化契约）。装配引擎与 Agent 均据此解析插件能力与依赖。
/// </summary>
public interface IPluginManifest
{
    /// <summary>插件唯一标识（小写，点分隔，如 hmi.driver.modbus-tcp）。</summary>
    string Id { get; }

    /// <summary>语义化版本（如 1.2.0）。</summary>
    string Version { get; }

    /// <summary>人类可读显示名。</summary>
    string DisplayName { get; }

    /// <summary>一句话能力描述（Agent 语义检索的关键语料）。</summary>
    string Description { get; }

    /// <summary>能力标签集合（供 Agent 按场景/协议/功能检索，如 ["protocol:modbus","采集","scada"]）。</summary>
    IReadOnlyList<string> Capabilities { get; }

    /// <summary>依赖的其他插件/包标识（供依赖求解，如 ["hmi.core.contracts"]）。</summary>
    IReadOnlyList<string> Dependencies { get; }

    /// <summary>参数 schema（JSON Schema 字符串，描述本插件可配置参数）。</summary>
    string? ParameterSchema { get; }

    /// <summary>本插件发布/订阅的 topic 契约声明（用于装配期连接校验）。</summary>
    IReadOnlyList<ITopicContract> TopicContracts { get; }
}

/// <summary>
/// topic 契约声明：声明本插件「发布」或「订阅」哪些 topic，及数据契约类型。
/// 用于装配期连接校验（决策 D14：发现订阅方与发布方对不上就报错）。
/// </summary>
public interface ITopicContract
{
    /// <summary>topic 模式（可含通配符，见 <see cref="Bus.TopicMatcher"/>）。</summary>
    string Pattern { get; }

    /// <summary>方向：发布（Producer）还是订阅（Consumer）。</summary>
    TopicDirection Direction { get; }

    /// <summary>数据契约类型全名（如 DshUiClone.Core.Hmi.Contracts.IRealtimePoint），用于类型核对。</summary>
    string? ContractType { get; }
}

/// <summary>topic 方向。</summary>
public enum TopicDirection
{
    Producer,
    Consumer,
}

/// <summary>
/// 插件 manifest 的默认反序列化实现（对应 manifest.json 文件结构）。
/// </summary>
public sealed class PluginManifest : IPluginManifest
{
    public required string Id { get; init; }
    public required string Version { get; init; }
    public required string DisplayName { get; init; }
    public required string Description { get; init; }
    public IReadOnlyList<string> Capabilities { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> Dependencies { get; init; } = Array.Empty<string>();
    public string? ParameterSchema { get; init; }
    // 注意：使用具体类型 IReadOnlyList<TopicContract> 而非接口 IReadOnlyList<ITopicContract>，
    // 以便 System.Text.Json 能无参构造反序列化（接口类型无法反序列化）。
    public IReadOnlyList<TopicContract> TopicContracts { get; init; } = Array.Empty<TopicContract>();

    IReadOnlyList<ITopicContract> IPluginManifest.TopicContracts => TopicContracts;

    /// <summary>从 manifest.json 文本反序列化。</summary>
    public static PluginManifest FromJson(string json) =>
        JsonSerializer.Deserialize<PluginManifest>(json, ManifestJsonOptions)
            ?? throw new InvalidOperationException("插件 manifest 反序列化结果为空。");

    /// <summary>序列化为 manifest.json 文本。</summary>
    public string ToJson() =>
        JsonSerializer.Serialize(this, ManifestJsonOptions);

    /// <summary>
    /// manifest 统一序列化选项：camelCase 命名 + 枚举按名称（字符串）读写，保证 FromJson/ToJson 往返一致。
    /// </summary>
    private static readonly JsonSerializerOptions ManifestJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };
}

/// <summary>
/// topic 契约的默认实现（对应 manifest.json 中 topicContracts 数组元素）。
/// </summary>
public sealed class TopicContract : ITopicContract
{
    public required string Pattern { get; init; }
    public TopicDirection Direction { get; init; }
    public string? ContractType { get; init; }
}
