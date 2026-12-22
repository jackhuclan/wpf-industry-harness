using System.Text;
using System.Text.RegularExpressions;

namespace HmiBuilder.Markdown;

/// <summary>
/// 轻量 Markdown 解析器（纯函数，可单测）：围栏代码块 / 标题 / 列表 / 引用 / 分隔线 / 段落。
/// 行内粗斜与行内码由展示器在渲染时解析。
/// </summary>
public static partial class MarkdownParser
{
    /// <summary>解析 Markdown 文本为块序列。</summary>
    public static IReadOnlyList<MarkdownBlock> Parse(string text)
    {
        var blocks = new List<MarkdownBlock>();
        if (string.IsNullOrEmpty(text))
        {
            return blocks;
        }

        string normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
        string[] lines = normalized.Split('\n');
        var paragraph = new StringBuilder();

        void FlushParagraph()
        {
            if (paragraph.Length > 0)
            {
                string value = paragraph.ToString().Trim();
                if (value.Length > 0)
                {
                    blocks.Add(new ParagraphBlock(value));
                }

                paragraph.Clear();
            }
        }

        int i = 0;
        while (i < lines.Length)
        {
            string line = lines[i];
            string trimmed = line.Trim();

            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                FlushParagraph();
                string language = trimmed[3..].Trim();
                var code = new StringBuilder();
                i++;
                while (i < lines.Length && !lines[i].Trim().StartsWith("```", StringComparison.Ordinal))
                {
                    code.Append(lines[i]).Append('\n');
                    i++;
                }

                if (i < lines.Length)
                {
                    i++;
                }

                blocks.Add(new CodeBlock(language, code.ToString().TrimEnd('\n')));
                continue;
            }

            if (trimmed.Length == 0)
            {
                FlushParagraph();
                i++;
                continue;
            }

            if (TryParseHeading(trimmed, out int level, out string heading))
            {
                FlushParagraph();
                blocks.Add(new HeadingBlock(level, heading));
                i++;
                continue;
            }

            if (IsRule(trimmed))
            {
                FlushParagraph();
                blocks.Add(new RuleBlock());
                i++;
                continue;
            }

            if (trimmed.StartsWith('>'))
            {
                FlushParagraph();
                var quote = new StringBuilder();
                while (i < lines.Length && lines[i].Trim().StartsWith('>'))
                {
                    string item = lines[i].Trim()[1..].Trim();
                    if (quote.Length > 0)
                    {
                        quote.Append('\n');
                    }

                    quote.Append(item);
                    i++;
                }

                blocks.Add(new QuoteBlock(quote.ToString()));
                continue;
            }

            if (TryParseOrderedItem(trimmed, out _) || IsUnorderedItem(trimmed))
            {
                FlushParagraph();
                bool ordered = TryParseOrderedItem(trimmed, out _);
                var items = new List<string>();
                while (i < lines.Length)
                {
                    string candidate = lines[i].Trim();
                    if (ordered && TryParseOrderedItem(candidate, out string orderedItem))
                    {
                        items.Add(orderedItem);
                        i++;
                    }
                    else if (!ordered && IsUnorderedItem(candidate))
                    {
                        items.Add(candidate[1..].Trim());
                        i++;
                    }
                    else
                    {
                        break;
                    }
                }

                blocks.Add(new ListBlock(ordered, items));
                continue;
            }

            if (paragraph.Length > 0)
            {
                paragraph.Append('\n');
            }

            paragraph.Append(trimmed);
            i++;
        }

        FlushParagraph();
        return blocks;
    }

    private static bool TryParseHeading(string line, out int level, out string text)
    {
        level = 0;
        text = string.Empty;
        int hashes = 0;
        while (hashes < line.Length && hashes < 6 && line[hashes] == '#')
        {
            hashes++;
        }

        if (hashes is < 1 or > 4)
        {
            return false;
        }

        if (hashes >= line.Length || line[hashes] != ' ')
        {
            return false;
        }

        level = hashes;
        text = line[(hashes + 1)..].Trim();
        return text.Length > 0;
    }

    private static bool IsRule(string line)
    {
        if (line.Length < 3)
        {
            return false;
        }

        char first = line[0];
        if (first is not ('-' or '*' or '_'))
        {
            return false;
        }

        foreach (char c in line)
        {
            if (c != first)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsUnorderedItem(string line)
    {
        return line.Length >= 2 && (line[0] == '-' || line[0] == '*') && line[1] == ' ';
    }

    private static bool TryParseOrderedItem(string line, out string text)
    {
        text = string.Empty;
        Match match = OrderedItemRegex().Match(line);
        if (!match.Success)
        {
            return false;
        }

        text = line[match.Length..].Trim();
        return text.Length > 0;
    }

    [GeneratedRegex(@"^\d+\.\s+")]
    private static partial Regex OrderedItemRegex();
}
