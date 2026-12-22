using HmiBuilder.Core.Models;

namespace HmiBuilder.Core.DeepSeek;

/// <summary>
/// DeepSeek 接入配置与默认值。
/// API Key 不在此硬编码：优先环境变量，其次平台用户目录 secrets.json（见 <see cref="DeepSeekCredentialStore"/>）。
/// </summary>
public sealed class DeepSeekOptions
{
    /// <summary>环境变量名（推荐）。</summary>
    public const string EnvVarName = "DEEPSEEK_API_KEY";

    /// <summary>默认服务商 OpenAI 兼容接口地址（内网 DeepSeek V4.1 Flash）。</summary>
    public const string DefaultBaseUrl = "http://192.168.3.184:3001/v1";

    /// <summary>默认模型 Id（服务商实际模型名，请求时原样透传）。</summary>
    public const string DefaultModelId = "deepseek-v4.1-flash";

    /// <summary>推理模型 Id（保留兼容 DeepSeek 官方 reasoner 语义）。</summary>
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

    /// <summary>界面可选模型列表（默认服务商为内网 DeepSeek V4.1 Flash）。</summary>
    public static IReadOnlyList<ModelDto> Models { get; } =
    [
        new ModelDto(DefaultModelId, "DeepSeek-V4.1-Flash", "DeepSeek", false),
        new ModelDto(ReasoningModelId, "DeepSeek-V4-Pro", "DeepSeek", true),
    ];

    /// <summary>默认设置（浅色 / 14px / deepseek-v4.1-flash）。</summary>
    public static SettingsDto DefaultSettings { get; } = new(ThemeMode.Light, 14, DefaultModelId);

    /// <summary>工作区种子（本地默认工作区）。</summary>
    public static IReadOnlyList<WorkspaceDto> Workspaces { get; } =
    [
        new WorkspaceDto(DefaultWorkspaceId, "默认工作区", "/workspace"),
    ];

    /// <summary>
    /// 将界面模型 Id 映射为服务商 API 的 model 名称：
    /// DeepSeek 官方别名（deepseek-v3 / deepseek-r1）做兼容转换，其余（含内网自定义模型）原样透传。
    /// </summary>
    public static string ResolveApiModel(string? modelId)
    {
        if (string.IsNullOrWhiteSpace(modelId))
        {
            return DefaultModelId;
        }

        string trimmed = modelId.Trim();
        return trimmed switch
        {
            ReasoningModelId => "deepseek-reasoner",
            "deepseek-v3" => "deepseek-chat",
            _ => trimmed,
        };
    }
}
