namespace DshUiClone.Core.Mock;

/// <summary>
/// 4 种剧本的外形定义与文本分块器（按会话内轮次 index % 4 轮转）。
/// 剧本 0 文本 / 1 思考+回复 / 2 工具调用 / 3 需审批；错误分支由 <see cref="IsErrorBranch"/> 判定。
/// </summary>
public static class MockScripts
{
    /// <summary>剧本数量。</summary>
    public const int ScriptCount = 4;

    /// <summary>判断是否走错误分支：文本以 /error 开头，或模型为 mock-error。</summary>
    public static bool IsErrorBranch(string firstUserText, string? modelId)
    {
        return firstUserText.TrimStart().StartsWith(MockSeed.ErrorTextPrefix, StringComparison.Ordinal)
            || string.Equals(modelId, MockSeed.ErrorModelId, StringComparison.Ordinal);
    }

    /// <summary>把文本切成 2–6 字（可调）的分块；固定随机种子保证可复现。</summary>
    public static IEnumerable<string> Chunk(string text, int sizeMin, int sizeMax, Random rng)
    {
        if (string.IsNullOrEmpty(text))
        {
            yield break;
        }

        int min = Math.Max(1, sizeMin);
        int max = Math.Max(min, sizeMax);
        int index = 0;
        while (index < text.Length)
        {
            int size = rng.Next(min, max + 1);
            size = Math.Min(size, text.Length - index);
            yield return text.Substring(index, size);
            index += size;
        }
    }
}
