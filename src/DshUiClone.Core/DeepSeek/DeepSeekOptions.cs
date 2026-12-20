using DshUiClone.Core.Models;

namespace DshUiClone.Core.DeepSeek;

/// <summary>
/// DeepSeek 接入配置与默认值。
/// API Key 不在此硬编码：优先环境变量，其次平台用户目录 secrets.json（见 <see cref="DeepSeekCredentialStore"/>）。
/// </summary>
public sealed class DeepSeekOptions
{
    /// <summary>环境变量名（推荐）。</summary>
    public const string EnvVarName = "DEEPSEEK_API_KEY";

    /// <summary>DeepSeek OpenAI 兼容接口默认地址。</summary>
    public const string DefaultBaseUrl = "https://api.deepseek.com";

    /// <summary>默认模型 Id（对应 DeepSeek API 的 deepseek-chat）。</summary>
    public const string DefaultModelId = "deepseek-v3";

    /// <summary>推理模型 Id（对应 DeepSeek API 的 deepseek-reasoner）。</summary>
    public const string ReasoningModelId = "deepseek-r1";

    /// <summary>默认工作区 Id。</summary>
    public const string DefaultWorkspaceId = "ws_default";

    /// <summary>默认用户显示名。</summary>
    public const string UserName = "本地用户";

    /// <summary>系统提示词。</summary>
    public const string SystemInstructions =
        "你是 DeepSeek Harness 桌面客户端的智能助手。请用简洁、准确的中文回答用户，并在需要时使用 Markdown 排版。";

    /// <summary>可选 API Key（仅测试注入；默认 null，运行时从环境变量/安全文件读取）。</summary>
    public string? ApiKey { get; init; }

    /// <summary>OpenAI 兼容 Base URL。</summary>
    public string BaseUrl { get; init; } = DefaultBaseUrl;

    /// <summary>单次请求超时时间。</summary>
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(120);

    /// <summary>界面可选模型列表。</summary>
    public static IReadOnlyList<ModelDto> Models { get; } =
    [
        new ModelDto(DefaultModelId, "DeepSeek-V4.1-Flash", "DeepSeek", false),
        new ModelDto(ReasoningModelId, "DeepSeek-V4-Pro", "DeepSeek", true),
    ];

    /// <summary>默认设置（浅色 / 14px / deepseek-v3）。</summary>
    public static SettingsDto DefaultSettings { get; } = new(ThemeMode.Light, 14, DefaultModelId);

    /// <summary>工作区种子（本地默认工作区）。</summary>
    public static IReadOnlyList<WorkspaceDto> Workspaces { get; } =
    [
        new WorkspaceDto(DefaultWorkspaceId, "默认工作区", "/workspace"),
    ];

    /// <summary>将界面模型 Id 映射为 DeepSeek API 的 model 名称。</summary>
    public static string ResolveApiModel(string? modelId)
    {
        return string.Equals(modelId, ReasoningModelId, StringComparison.Ordinal)
            ? "deepseek-reasoner"
            : "deepseek-chat";
    }
}
