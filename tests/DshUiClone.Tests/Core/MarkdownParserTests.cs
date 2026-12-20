using DshUiClone.Core.Mock;
using DshUiClone.Markdown;
using Xunit;

namespace DshUiClone.Tests.Core;

/// <summary>Markdown 轻量解析器（PRD §5.7：标题 / 段落 / 列表 / 引用 / 分隔线 / 代码块）边界测试。</summary>
public class MarkdownParserTests
{
    [Fact]
    public void Parse_Empty_ReturnsNoBlocks()
    {
        Assert.Empty(MarkdownParser.Parse(string.Empty));
    }

    [Fact]
    public void Parse_HeadingsAndParagraph_AreSeparated()
    {
        IReadOnlyList<MarkdownBlock> blocks = MarkdownParser.Parse("## 标题\n\n段落一\n第二行\n\n### 三级\n\n#### 四级");

        Assert.Equal(4, blocks.Count);
        Assert.Equal(new HeadingBlock(2, "标题"), blocks[0]);
        Assert.Equal(new ParagraphBlock("段落一\n第二行"), blocks[1]);
        Assert.Equal(new HeadingBlock(3, "三级"), blocks[2]);
        Assert.Equal(new HeadingBlock(4, "四级"), blocks[3]);
    }

    [Fact]
    public void Parse_HeadingsBeyondLevel4_AreTreatedAsParagraph()
    {
        IReadOnlyList<MarkdownBlock> blocks = MarkdownParser.Parse("##### 五级");

        ParagraphBlock paragraph = Assert.IsType<ParagraphBlock>(Assert.Single(blocks));
        Assert.Equal("##### 五级", paragraph.Text);
    }

    [Fact]
    public void Parse_FencedCode_KeepsLanguageAndLines()
    {
        IReadOnlyList<MarkdownBlock> blocks = MarkdownParser.Parse("```csharp\nvar a = 1;\nvar b = 2;\n```");

        CodeBlock code = Assert.IsType<CodeBlock>(Assert.Single(blocks));
        Assert.Equal("csharp", code.Language);
        Assert.Equal("var a = 1;\nvar b = 2;", code.Code);
    }

    [Fact]
    public void Parse_UnclosedFence_StillProducesCodeBlock_WithoutThrowing()
    {
        IReadOnlyList<MarkdownBlock> blocks = MarkdownParser.Parse("```\nabc\ndef");

        CodeBlock code = Assert.IsType<CodeBlock>(Assert.Single(blocks));
        Assert.Equal(string.Empty, code.Language);
        Assert.Equal("abc\ndef", code.Code);
    }

    [Fact]
    public void Parse_OrderedAndUnorderedLists_AreSeparated()
    {
        IReadOnlyList<MarkdownBlock> blocks = MarkdownParser.Parse("- 甲\n- 乙\n\n1. 一\n2. 二\n3. 三");

        Assert.Equal(2, blocks.Count);
        ListBlock unordered = Assert.IsType<ListBlock>(blocks[0]);
        Assert.False(unordered.Ordered);
        Assert.Equal(["甲", "乙"], unordered.Items);

        ListBlock ordered = Assert.IsType<ListBlock>(blocks[1]);
        Assert.True(ordered.Ordered);
        Assert.Equal(["一", "二", "三"], ordered.Items);
    }

    [Fact]
    public void Parse_QuoteAndRule_HandleCrlf()
    {
        IReadOnlyList<MarkdownBlock> blocks = MarkdownParser.Parse("> 引用一\r\n> 引用二\r\n\r\n---\r\n");

        Assert.Equal(2, blocks.Count);
        Assert.Equal(new QuoteBlock("引用一\n引用二"), blocks[0]);
        Assert.IsType<RuleBlock>(blocks[1]);
    }

    [Fact]
    public void Parse_ScriptTextReply_YieldsHeadingParagraphCodeAndList()
    {
        IReadOnlyList<MarkdownBlock> blocks = MarkdownParser.Parse(MockSeed.ScriptTextReply);

        HeadingBlock heading = Assert.IsType<HeadingBlock>(blocks[0]);
        Assert.Equal(2, heading.Level);
        Assert.Equal("文本回复", heading.Text);
        Assert.Contains(blocks, b => b is ParagraphBlock);
        CodeBlock code = Assert.Single(blocks.OfType<CodeBlock>());
        Assert.Equal("csharp", code.Language);
        Assert.Contains("Console.WriteLine(answer);", code.Code, StringComparison.Ordinal);
        ListBlock list = Assert.Single(blocks.OfType<ListBlock>());
        Assert.Equal(3, list.Items.Count);
    }
}
