namespace HmiBuilder.Markdown;

/// <summary>Markdown 块类型（由 <see cref="MarkdownParser"/> 产出的纯数据记录）。</summary>
public abstract record MarkdownBlock;

/// <summary>标题块（Level 1–4）。</summary>
public sealed record HeadingBlock(int Level, string Text) : MarkdownBlock;

/// <summary>段落块（保留行内标记，由展示器解析）。</summary>
public sealed record ParagraphBlock(string Text) : MarkdownBlock;

/// <summary>列表块（有序 / 无序）。</summary>
public sealed record ListBlock(bool Ordered, IReadOnlyList<string> Items) : MarkdownBlock;

/// <summary>围栏代码块。</summary>
public sealed record CodeBlock(string Language, string Code) : MarkdownBlock;

/// <summary>引用块。</summary>
public sealed record QuoteBlock(string Text) : MarkdownBlock;

/// <summary>分隔线。</summary>
public sealed record RuleBlock : MarkdownBlock;
