namespace DshUiClone.Core.DeepSeek;

/// <summary>
/// 轻量 token 估算器（无 tokenizer 依赖）：CJK 字符按 1 字 ≈ 1 token，其余字符按 4 字符 ≈ 1 token，
/// 向上取整，空串为 0。仅作真实 usage 缺失时的兜底与 Scripted 演示用量。
/// </summary>
public static class TokenEstimator
{
    /// <summary>估算文本 token 数（CJK≈1 字/token，其余≈4 字符/token，向上取整，空串 0）。</summary>
    public static int Estimate(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        int cjk = 0;
        int other = 0;
        foreach (char c in text)
        {
            if (IsCjk(c))
            {
                cjk++;
            }
            else
            {
                other++;
            }
        }

        return cjk + (int)Math.Ceiling(other / 4.0);
    }

    private static bool IsCjk(char c)
    {
        return (c >= 0x2E80 && c <= 0x9FFF)   // CJK 部首 / 假名 / 统一表意文字
            || (c >= 0xF900 && c <= 0xFAFF)   // CJK 兼容表意文字
            || (c >= 0xFE30 && c <= 0xFE4F)   // CJK 兼容形式
            || (c >= 0xFF00 && c <= 0xFFEF);  // 全角字符 / 全角标点
    }
}
