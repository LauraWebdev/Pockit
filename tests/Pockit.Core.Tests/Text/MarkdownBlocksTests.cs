using Pockit.Core.Text;

namespace Pockit.Core.Tests.Text;

public class MarkdownBlocksTests
{
    [Fact]
    public void Parse_ReadsHeadingsNestedBulletsAndParagraphs()
    {
        const string markdown = """
            ## General

            - New: Support for Analogue DAC

              - Sync Lock: Dynamically matches video timing
            - New: Hotkey Combo setting

              You can disable the Down\+Select hotkey combo
              when using controllers.

            ##  Dock

            * Fix: Pairing issues
            """;

        var blocks = MarkdownBlocks.Parse(markdown);

        Assert.Equal(
        [
            new MarkdownBlock(MarkdownBlockKind.Heading, "General"),
            new MarkdownBlock(MarkdownBlockKind.Bullet, "New: Support for Analogue DAC"),
            new MarkdownBlock(MarkdownBlockKind.Bullet, "Sync Lock: Dynamically matches video timing", 1),
            new MarkdownBlock(MarkdownBlockKind.Bullet, "New: Hotkey Combo setting"),
            new MarkdownBlock(MarkdownBlockKind.Paragraph, "You can disable the Down+Select hotkey combo when using controllers.", 1),
            new MarkdownBlock(MarkdownBlockKind.Heading, "Dock"),
            new MarkdownBlock(MarkdownBlockKind.Bullet, "Fix: Pairing issues"),
        ], blocks);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \n\n ")]
    public void Parse_GivesNothingForEmptyNotes(string? markdown)
    {
        Assert.Empty(MarkdownBlocks.Parse(markdown));
    }

    [Theory]
    [InlineData("**New:** Dock support", "New: Dock support")]
    [InlineData("See [the manual](https://example.test) for `L3`", "See the manual for L3")]
    [InlineData(@"Down\+Select \*not bold\*", "Down+Select *not bold*")]
    [InlineData("Tom &amp; Jerry <br> ~~old~~ new", "Tom & Jerry old new")]
    public void Parse_RemovesInlineMarkdown(string markdown, string expected)
    {
        Assert.Equal([new MarkdownBlock(MarkdownBlockKind.Paragraph, expected)], MarkdownBlocks.Parse(markdown));
    }

    [Fact]
    public void Parse_ReadsGitHubReadmes()
    {
        const string markdown = """
            # Core

            <img src="logo.png">

            > Needs firmware 2.0

            1. Copy the files
            2. Restart

            ---

            | Button | Action |
            | ------ | ------ |
            | A      | Jump   |

            - [x] Done
            """;

        var blocks = MarkdownBlocks.Parse(markdown);

        Assert.Equal(
        [
            new MarkdownBlock(MarkdownBlockKind.Heading, "Core"),
            new MarkdownBlock(MarkdownBlockKind.Paragraph, "Needs firmware 2.0"),
            new MarkdownBlock(MarkdownBlockKind.Bullet, "Copy the files"),
            new MarkdownBlock(MarkdownBlockKind.Bullet, "Restart"),
            new MarkdownBlock(MarkdownBlockKind.Paragraph, "Button"),
            new MarkdownBlock(MarkdownBlockKind.Paragraph, "Action"),
            new MarkdownBlock(MarkdownBlockKind.Paragraph, "A"),
            new MarkdownBlock(MarkdownBlockKind.Paragraph, "Jump"),
            new MarkdownBlock(MarkdownBlockKind.Bullet, "Done"),
        ], blocks);
    }
}
