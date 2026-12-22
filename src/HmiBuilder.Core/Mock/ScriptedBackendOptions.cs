namespace HmiBuilder.Core.Mock;

/// <summary>
/// 脚本化后端可调参数（为单测提供秒级节奏；默认值保持 PRD §5.5 的演示节奏）。
/// </summary>
public sealed class ScriptedBackendOptions
{
    /// <summary>每个分块之间的等待毫秒数（默认 35ms；单测可设 0 或 1）。</summary>
    public int ChunkDelayMs { get; init; } = 35;

    /// <summary>分块最小字符数（默认 2）。</summary>
    public int ChunkSizeMin { get; init; } = 2;

    /// <summary>分块最大字符数（默认 6）。</summary>
    public int ChunkSizeMax { get; init; } = 6;

    /// <summary>审批等待超时（默认 120s；超时视为拒绝）。</summary>
    public TimeSpan ApprovalTimeout { get; init; } = TimeSpan.FromSeconds(120);
}
