using DshUiClone.Core.Models;

namespace DshUiClone.Core.Mock;

/// <summary>
/// 演示种子与全部脚本文案（与 PRD §4.6 / §5.5 一致）：1 个工作区、2 个模型、0 个会话、默认设置。
/// 修改文案只需改本文件一处。
/// </summary>
public static class MockSeed
{
    /// <summary>默认用户显示名。</summary>
    public const string UserName = "本地用户";

    /// <summary>默认工作区 Id。</summary>
    public const string DefaultWorkspaceId = "ws_default";

    /// <summary>默认工作区名。</summary>
    public const string DefaultWorkspaceName = "工作区";

    /// <summary>默认工作区路径。</summary>
    public const string DefaultWorkspacePath = "/workspace";

    /// <summary>新建会话的默认占位标题。</summary>
    public const string DefaultTitle = "新会话";

    /// <summary>空会话在侧栏显示的无名标题。</summary>
    public const string UnnamedTitle = "未命名";

    /// <summary>默认模型 Id。</summary>
    public const string DefaultModelId = "deepseek-v3";

    /// <summary>触发错误剧本的模型 Id。</summary>
    public const string ErrorModelId = "mock-error";

    /// <summary>触发错误剧本的文本前缀。</summary>
    public const string ErrorTextPrefix = "/error";

    /// <summary>错误码。</summary>
    public const string ErrorCode = "TurnError";

    /// <summary>错误消息。</summary>
    public const string ErrorMessage = "模拟错误：请求失败";

    /// <summary>错误行标题。</summary>
    public const string ErrorTitle = "请求出错";

    /// <summary>审批标题。</summary>
    public const string ApprovalHeadline = "需要执行命令";

    /// <summary>审批说明。</summary>
    public const string ApprovalDescription = "该命令会删除 ./tmp/cache 下的文件";

    /// <summary>审批命令预览。</summary>
    public const string ApprovalCommand = "rm -rf ./tmp/cache";

    /// <summary>允许后的工具输出。</summary>
    public const string ToolCommandOutput = "已清理 ./tmp/cache（3 个文件，共 128 KB）";

    /// <summary>默认设置（浅色主题 / 14px / deepseek-v3）。</summary>
    public static SettingsDto DefaultSettings { get; } = new(ThemeMode.Light, 14, DefaultModelId);

    /// <summary>工作区种子。</summary>
    public static IReadOnlyList<WorkspaceDto> Workspaces { get; } =
    [
        new WorkspaceDto(DefaultWorkspaceId, DefaultWorkspaceName, DefaultWorkspacePath),
    ];

    /// <summary>模型种子（deepseek-v3 非推理 / deepseek-r1 推理）。</summary>
    public static IReadOnlyList<ModelDto> Models { get; } =
    [
        new ModelDto("deepseek-v3", "DeepSeek-V4.1-Flash", "DeepSeek", false),
        new ModelDto("deepseek-r1", "DeepSeek-V4-Pro", "DeepSeek", true),
    ];

    /// <summary>剧本 0：文本回复（标题 + 段落 + 代码块 + 列表）。</summary>
    public const string ScriptTextReply = """
        ## 文本回复

        这是脚本化的演示回复，用于验证流式渲染与 Markdown 排版。下面是一段示例代码：

        ```csharp
        var answer = 42;
        Console.WriteLine(answer);
        ```

        - 支持标题、段落与代码块
        - 支持列表与 `行内代码`
        - 内容按 2–6 字分块流式输出
        """;

    /// <summary>剧本 1：思考文本（展开区）。</summary>
    public const string ScriptReasoning = "首先理解用户的问题，明确需要复现的界面状态。然后确认脚本化后端的输出节奏与事件顺序。最后整理成简洁的答复。";

    /// <summary>剧本 1：思考后的正文回复。</summary>
    public const string ScriptReasoningReply = """
        我已经完成了这一轮的思考。

        **结论**：这是一条「思考 + 回复」剧本的演示消息，用于展示推理折叠块与正文流式输出。
        """;

    /// <summary>剧本 2：工具 read_file 的标题。</summary>
    public const string ToolReadTitle = "读取文件";

    /// <summary>剧本 2：工具 read_file 的参数预览。</summary>
    public const string ToolReadArgsPreview = "src/Program.cs";

    /// <summary>剧本 2：工具 read_file 的输出。</summary>
    public const string ToolReadOutput = "namespace Demo;\n\npublic static class Program\n{\n    public static void Main() => Console.WriteLine(\"hello\");\n}\n";

    /// <summary>剧本 2：工具调用后的总结正文。</summary>
    public const string ScriptToolSummary = """
        已读取文件内容并完成分析：入口为 `Main` 方法，输出一行问候语。

        本轮为「工具调用」剧本演示。
        """;

    /// <summary>剧本 3：工具 run_command 的标题。</summary>
    public const string ToolCommandTitle = "执行命令";

    /// <summary>剧本 3：允许后的正文。</summary>
    public const string ScriptApprovalAllowedText = "已执行 `rm -rf ./tmp/cache`，缓存目录已清理。\n\n本轮为「需审批」剧本演示（允许分支）。";

    /// <summary>剧本 3：拒绝（或超时）后的正文。</summary>
    public const string ScriptApprovalDeniedText = "已跳过该命令";
}
