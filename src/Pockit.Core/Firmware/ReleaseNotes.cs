using System.Text;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Pockit.Core.Firmware;

public enum ReleaseNoteKind
{
    Heading,
    Bullet,
    Paragraph,
}

/// <summary>One line or paragraph of release notes</summary>
/// <param name="Level">How deep it's nested: 0 for the top level, 1 under a bullet</param>
public sealed record ReleaseNoteBlock(ReleaseNoteKind Kind, string Text, int Level = 0);

/// <summary>
/// Turns Analogue's release notes (Markdown with headings, nested bullets and paragraphs) into plain blocks the UI can show
/// </summary>
public static partial class ReleaseNotes
{
    private const int MaxLevel = 3;

    // GitHub flavored
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UseAdvancedExtensions().Build();

    public static IReadOnlyList<ReleaseNoteBlock> Parse(string? markdown)
    {
        var blocks = new List<ReleaseNoteBlock>();
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return blocks;
        }

        foreach (var block in Markdown.Parse(markdown, Pipeline))
        {
            AddBlock(block, 0, blocks);
        }

        return blocks;
    }

    private static void AddBlock(Block block, int level, List<ReleaseNoteBlock> blocks)
    {
        switch (block)
        {
            case HeadingBlock heading:
                Add(blocks, ReleaseNoteKind.Heading, heading.Inline, 0);
                break;

            case ListBlock list:
                foreach (var item in list.OfType<ListItemBlock>())
                {
                    AddListItem(item, level, blocks);
                }
                break;

            case ParagraphBlock paragraph:
                Add(blocks, ReleaseNoteKind.Paragraph, paragraph.Inline, level);
                break;

            case CodeBlock code:
                Add(blocks, ReleaseNoteKind.Paragraph, code.Lines.ToString(), level);
                break;

            case ContainerBlock container:
                foreach (var child in container)
                {
                    AddBlock(child, level, blocks);
                }
                break;
        }
    }

    private static void AddListItem(ListItemBlock item, int level, List<ReleaseNoteBlock> blocks)
    {
        var inner = Math.Min(level + 1, MaxLevel);

        for (var i = 0; i < item.Count; i++)
        {
            // The first paragraph is the bullet, anything after it belongs under the bullet
            if (i == 0 && item[i] is ParagraphBlock paragraph)
            {
                Add(blocks, ReleaseNoteKind.Bullet, paragraph.Inline, level);
            }
            else
            {
                AddBlock(item[i], inner, blocks);
            }
        }
    }

    private static void Add(List<ReleaseNoteBlock> blocks, ReleaseNoteKind kind, ContainerInline? inline, int level)
    {
        var text = new StringBuilder();
        AppendText(inline, text);
        Add(blocks, kind, text.ToString(), level);
    }

    private static void Add(List<ReleaseNoteBlock> blocks, ReleaseNoteKind kind, string text, int level)
    {
        var plain = WhitespacePattern().Replace(text, " ").Trim();
        if (plain.Length > 0)
        {
            blocks.Add(new ReleaseNoteBlock(kind, plain, level));
        }
    }

    private static void AppendText(ContainerInline? container, StringBuilder text)
    {
        if (container is null)
        {
            return;
        }

        foreach (var inline in container)
        {
            switch (inline)
            {
                case LiteralInline literal:
                    text.Append(literal.Content);
                    break;
                case CodeInline code:
                    text.Append(code.Content);
                    break;
                case AutolinkInline autolink:
                    text.Append(autolink.Url);
                    break;
                case HtmlEntityInline entity:
                    text.Append(entity.Transcoded);
                    break;
                case LineBreakInline:
                    text.Append(' ');
                    break;
                case ContainerInline nested:
                    AppendText(nested, text);
                    break;
            }
        }
    }

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhitespacePattern();
}
