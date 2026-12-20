using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Threading;
using DshUiClone.Markdown;

namespace DshUiClone.Controls;

/// <summary>
/// Markdown 展示器：Text 变化后 50ms 合并重建子控件；行内支持 **粗体** / *斜体* / `行内码`。
/// 颜色 / 字号全部来自样式类（Base.axaml / Controls.axaml 的 DynamicResource），代码内不写色值。
/// </summary>
public sealed class MarkdownPresenter : StackPanel
{
    private static readonly FontFamily CodeFont = new("SF Mono,JetBrains Mono,Fira Code,Consolas,Menlo,PingFang SC,Microsoft YaHei");

    private DispatcherTimer? _timer;
    private string? _renderedText;

    /// <summary>Markdown 源文本（由助手消息 Text 绑定）。</summary>
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<MarkdownPresenter, string?>(nameof(Text));

    /// <summary>构造。</summary>
    public MarkdownPresenter()
    {
        Spacing = 0;
    }

    /// <summary>Markdown 源文本。</summary>
    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty)
        {
            ScheduleRebuild();
        }
    }

    private void ScheduleRebuild()
    {
        if (_timer is null)
        {
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            _timer.Tick += (_, _) =>
            {
                _timer?.Stop();
                Rebuild();
            };
        }

        _timer.Stop();
        _timer.Start();
    }

    private void Rebuild()
    {
        string text = Text ?? string.Empty;
        if (string.Equals(text, _renderedText, StringComparison.Ordinal))
        {
            return;
        }

        _renderedText = text;
        Children.Clear();
        if (text.Length == 0)
        {
            return;
        }

        foreach (MarkdownBlock block in MarkdownParser.Parse(text))
        {
            Control? control = CreateBlock(block);
            if (control is not null)
            {
                Children.Add(control);
            }
        }
    }

    private Control? CreateBlock(MarkdownBlock block)
    {
        switch (block)
        {
            case HeadingBlock heading:
                var headingBlock = CreateInlineTextBlock();
                headingBlock.Classes.Add($"md-h{Math.Clamp(heading.Level, 1, 4)}");
                AppendInlines(headingBlock, heading.Text);
                return headingBlock;

            case ParagraphBlock paragraph:
                var paragraphBlock = CreateInlineTextBlock();
                paragraphBlock.Classes.Add("md-p");
                AppendInlines(paragraphBlock, paragraph.Text);
                return paragraphBlock;

            case ListBlock list:
                var listPanel = new StackPanel { Spacing = 0 };
                for (int i = 0; i < list.Items.Count; i++)
                {
                    var itemBlock = CreateInlineTextBlock();
                    itemBlock.Classes.Add("md-item");
                    string prefix = list.Ordered ? $"{i + 1}. " : "• ";
                    AppendInlines(itemBlock, prefix + list.Items[i]);
                    listPanel.Children.Add(itemBlock);
                }

                return listPanel;

            case CodeBlock code:
                var codeBorder = new Border();
                codeBorder.Classes.Add("md-code-block");
                var codeViewer = new ScrollViewer
                {
                    HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                    VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
                };
                var codeText = new SelectableTextBlock { Text = code.Code };
                codeText.Classes.Add("md-code");
                codeViewer.Content = codeText;
                codeBorder.Child = codeViewer;
                return codeBorder;

            case QuoteBlock quote:
                var quoteBorder = new Border();
                quoteBorder.Classes.Add("md-quote-bar");
                var quoteBlock = CreateInlineTextBlock();
                quoteBlock.Classes.Add("md-quote");
                AppendInlines(quoteBlock, quote.Text);
                quoteBorder.Child = quoteBlock;
                return quoteBorder;

            case RuleBlock:
                var rule = new Border();
                rule.Classes.Add("md-rule");
                return rule;

            default:
                return null;
        }
    }

    private static TextBlock CreateInlineTextBlock()
    {
        return new TextBlock { TextWrapping = TextWrapping.Wrap };
    }

    private static void AppendInlines(TextBlock textBlock, string text)
    {
        var inlines = new InlineCollection();
        var buffer = new StringBuilder();

        void Flush()
        {
            if (buffer.Length > 0)
            {
                inlines.Add(new Run(buffer.ToString()));
                buffer.Clear();
            }
        }

        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '\n')
            {
                Flush();
                inlines.Add(new LineBreak());
                i++;
                continue;
            }

            if (c == '`')
            {
                int end = text.IndexOf('`', i + 1);
                if (end > i)
                {
                    Flush();
                    inlines.Add(new Run(text[(i + 1)..end]) { FontFamily = CodeFont });
                    i = end + 1;
                    continue;
                }
            }

            if (c == '*' && i + 1 < text.Length && text[i + 1] == '*')
            {
                int end = text.IndexOf("**", i + 2, StringComparison.Ordinal);
                if (end > i)
                {
                    Flush();
                    inlines.Add(new Run(text[(i + 2)..end]) { FontWeight = FontWeight.Bold });
                    i = end + 2;
                    continue;
                }
            }

            if (c == '*')
            {
                int end = text.IndexOf('*', i + 1);
                if (end > i + 1)
                {
                    Flush();
                    inlines.Add(new Run(text[(i + 1)..end]) { FontStyle = FontStyle.Italic });
                    i = end + 1;
                    continue;
                }
            }

            buffer.Append(c);
            i++;
        }

        Flush();
        textBlock.Inlines = inlines;
    }
}
