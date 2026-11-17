using Pockit.Core.Firmware;

namespace Pockit.Core.Tests.Firmware;

public class ReleaseNotesTests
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

        var blocks = ReleaseNotes.Parse(markdown);

        Assert.Equal(
        [
            new ReleaseNoteBlock(ReleaseNoteKind.Heading, "General"),
            new ReleaseNoteBlock(ReleaseNoteKind.Bullet, "New: Support for Analogue DAC"),
            new ReleaseNoteBlock(ReleaseNoteKind.Bullet, "Sync Lock: Dynamically matches video timing", 1),
            new ReleaseNoteBlock(ReleaseNoteKind.Bullet, "New: Hotkey Combo setting"),
            new ReleaseNoteBlock(ReleaseNoteKind.Paragraph, "You can disable the Down+Select hotkey combo when using controllers.", 1),
            new ReleaseNoteBlock(ReleaseNoteKind.Heading, "Dock"),
            new ReleaseNoteBlock(ReleaseNoteKind.Bullet, "Fix: Pairing issues"),
        ], blocks);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \n\n ")]
    public void Parse_GivesNothingForEmptyNotes(string? markdown)
    {
        Assert.Empty(ReleaseNotes.Parse(markdown));
    }

    [Theory]
    [InlineData("**New:** Dock support", "New: Dock support")]
    [InlineData("See [the manual](https://example.test) for `L3`", "See the manual for L3")]
    [InlineData(@"Down\+Select \*not bold\*", "Down+Select *not bold*")]
    [InlineData("Tom &amp; Jerry <br> ~~old~~ new", "Tom & Jerry old new")]
    public void Parse_RemovesInlineMarkdown(string markdown, string expected)
    {
        Assert.Equal([new ReleaseNoteBlock(ReleaseNoteKind.Paragraph, expected)], ReleaseNotes.Parse(markdown));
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

        var blocks = ReleaseNotes.Parse(markdown);

        Assert.Equal(
        [
            new ReleaseNoteBlock(ReleaseNoteKind.Heading, "Core"),
            new ReleaseNoteBlock(ReleaseNoteKind.Paragraph, "Needs firmware 2.0"),
            new ReleaseNoteBlock(ReleaseNoteKind.Bullet, "Copy the files"),
            new ReleaseNoteBlock(ReleaseNoteKind.Bullet, "Restart"),
            new ReleaseNoteBlock(ReleaseNoteKind.Paragraph, "Button"),
            new ReleaseNoteBlock(ReleaseNoteKind.Paragraph, "Action"),
            new ReleaseNoteBlock(ReleaseNoteKind.Paragraph, "A"),
            new ReleaseNoteBlock(ReleaseNoteKind.Paragraph, "Jump"),
            new ReleaseNoteBlock(ReleaseNoteKind.Bullet, "Done"),
        ], blocks);
    }
}
