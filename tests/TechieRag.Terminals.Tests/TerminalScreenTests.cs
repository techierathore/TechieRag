using System.Text;
using TechieRag.Terminals.Screen;
using Xunit;

namespace TechieRag.Terminals.Tests;

/// <summary>
/// REQ-FN-077 / BRD-296: the screen is rebuilt from terminal controls, not by stripping escape codes: cursor moves,
/// overwritten text, UTF-8 split across reads, the alternate screen, scroll regions and the queries a full-screen
/// program sends. All offline; bytes go straight into <see cref="TerminalScreen"/>.
/// </summary>
public sealed class TerminalScreenTests
{
    private static TerminalScreen Feed(string text, int columns = 20, int rows = 5, Action<byte[]>? reply = null, Action<string>? line = null)
    {
        var screen = new TerminalScreen(columns, rows, reply, line is null ? null : (text, _) => line(text));
        screen.Feed(Encoding.UTF8.GetBytes(text));
        return screen;
    }

    /// <summary>Text written, the cursor moved back and the text overwritten: the screen shows the final text only,
    /// which stripping the escape codes would get wrong ("progress 30%progress 90%").</summary>
    [Fact(DisplayName = "REQ-FN-077 OverwrittenTextShowsFinalState")]
    public void OverwrittenTextShowsFinalState()
    {
        var screen = Feed("progress 30%\rprogress 90%\u001B[2;1Hsecond\u001B[1;10H6");
        Assert.Equal("progress 60%", screen.Lines()[0]);
        Assert.Equal("second", screen.Lines()[1]);
    }

    /// <summary>A UTF-8 character split across two reads arrives whole; a wide character takes two cells.</summary>
    [Fact(DisplayName = "REQ-FN-077 SplitUtf8CharacterJoinsAcrossReads")]
    public void SplitUtf8CharacterJoinsAcrossReads()
    {
        var screen = new TerminalScreen(20, 3);
        var bytes = Encoding.UTF8.GetBytes("café 漢字|");
        var split = Array.IndexOf(bytes, (byte)0xC3) + 1;
        screen.Feed(bytes.AsSpan(0, split));
        screen.Feed(bytes.AsSpan(split, 3));
        screen.Feed(bytes.AsSpan(split + 3));
        Assert.Equal("café 漢字|", screen.Lines()[0]);
        Assert.Equal(10, screen.CursorColumn);
    }

    /// <summary>A full-screen program switches to the alternate screen and draws; the read shows its screen; when it
    /// leaves, the main screen and cursor come back as they were.</summary>
    [Fact(DisplayName = "REQ-FN-077 AlternateScreenRestoresMainScreen")]
    public void AlternateScreenRestoresMainScreen()
    {
        var screen = Feed("$ top\r\n");
        screen.Feed(Encoding.ASCII.GetBytes("\u001B[?1049h\u001B[2J\u001B[HTOP SCREEN\u001B[3;5Hrow three"));
        Assert.True(screen.IsAlternateScreen);
        Assert.Equal("TOP SCREEN", screen.Lines()[0]);
        Assert.Equal("    row three", screen.Lines()[2]);
        screen.Feed(Encoding.ASCII.GetBytes("\u001B[?1049l"));
        Assert.False(screen.IsAlternateScreen);
        Assert.Equal("$ top", screen.Lines()[0]);
        Assert.Equal(1, screen.CursorRow);
    }

    /// <summary>Erase to end of line, erase display, insert and delete characters and lines behave as a terminal.</summary>
    [Fact(DisplayName = "REQ-FN-077 EraseInsertAndDeleteEditTheScreen")]
    public void EraseInsertAndDeleteEditTheScreen()
    {
        var screen = Feed("abcdef\u001B[1;3H\u001B[K\r\nline2\r\nline3\u001B[2;1H\u001B[M\u001B[1;1H\u001B[2@");
        Assert.Equal("  ab", screen.Lines()[0]);
        Assert.Equal("line3", screen.Lines()[1]);
        screen.Feed(Encoding.ASCII.GetBytes("\u001B[1;1H\u001B[2P\u001B[2J"));
        Assert.All(screen.Lines(), line => Assert.Equal(string.Empty, line));
    }

    /// <summary>Lines past the bottom scroll; a scroll region keeps the rows outside it in place.</summary>
    [Fact(DisplayName = "REQ-FN-077 ScrollRegionKeepsHeaderAndFooter")]
    public void ScrollRegionKeepsHeaderAndFooter()
    {
        var screen = Feed("HEADER\u001B[5;1HFOOTER\u001B[2;4r\u001B[2;1Ha\r\nb\r\nc\r\nd");
        var lines = screen.Lines();
        Assert.Equal("HEADER", lines[0]);
        Assert.Equal("b", lines[1]);
        Assert.Equal("c", lines[2]);
        Assert.Equal("d", lines[3]);
        Assert.Equal("FOOTER", lines[4]);
    }

    /// <summary>Text past the right edge wraps to the next row; with wrapping off it stays on the last cell.</summary>
    [Fact(DisplayName = "REQ-FN-077 LongLinesWrapAtTheEdge")]
    public void LongLinesWrapAtTheEdge()
    {
        var screen = Feed("0123456789abc", columns: 10);
        Assert.Equal("0123456789", screen.Lines()[0]);
        Assert.Equal("abc", screen.Lines()[1]);
        var noWrap = Feed("\u001B[?7l0123456789abc", columns: 10);
        Assert.Equal("012345678c", noWrap.Lines()[0]);
    }

    /// <summary>A cursor position query, a device attribute query and a colour query are answered, so a program that
    /// asks (as full-screen programs do at start) does not wait forever.</summary>
    [Fact(DisplayName = "REQ-FN-077 QueriesAreAnswered")]
    public void QueriesAreAnswered()
    {
        var replies = new List<string>();
        Feed("ab\u001B[6n\u001B[c\u001B]11;?\u0007\u001B[18t", reply: r => replies.Add(Encoding.ASCII.GetString(r)));
        Assert.Equal("\u001B[1;3R", replies[0]);
        Assert.StartsWith("\u001B[?62", replies[1], StringComparison.Ordinal);
        Assert.StartsWith("\u001B]11;rgb:", replies[2], StringComparison.Ordinal);
        Assert.Equal("\u001B[8;5;20t", replies[3]);
    }

    /// <summary>Completed lines of the main screen are numbered into the history; lines a full-screen program draws are not.</summary>
    [Fact(DisplayName = "REQ-FN-077 OnlyMainScreenLinesAreCommitted")]
    public void OnlyMainScreenLinesAreCommitted()
    {
        var lines = new List<string>();
        Feed("one\r\ntwo\r\n\u001B[?1049hdrawn\r\nagain\r\n\u001B[?1049lthree\r\n", line: lines.Add);
        Assert.Equal(new[] { "one", "two", "three" }, lines);
    }

    /// <summary>Resizing keeps the text and the cursor on screen; the title and colours never reach the text.</summary>
    [Fact(DisplayName = "REQ-FN-077 ResizeKeepsCursorOnScreen")]
    public void ResizeKeepsCursorOnScreen()
    {
        var screen = Feed("\u001B]0;my title\u0007\u001B[31mred\u001B[0m\r\n2\r\n3\r\n4\r\n5", columns: 10, rows: 5);
        screen.Resize(6, 3);
        Assert.Equal("my title", screen.Title);
        Assert.Equal(new[] { "3", "4", "5" }, screen.Lines());
        Assert.Equal(2, screen.CursorRow);
    }
}
