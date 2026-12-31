using System.Globalization;
using System.Text;

namespace TechieRag.Terminals.Screen;

/// <summary>
/// Rebuilds the visible screen from the bytes a program writes (REQ-FN-077): UTF-8 decoded across reads, the C0
/// controls, cursor moves, erasing, inserting and deleting, scroll regions, saved cursors and the alternate screen
/// of full-screen programs. Stripping escape codes alone would lose every full-screen update; this keeps the screen
/// the program meant. Colours and styles are dropped: chat gets plain text. Not thread-safe; the session serialises.
/// </summary>
internal sealed class TerminalScreen
{
    private const string Blank = " ";
    private const string WideTail = "";

    // Marks a cell whose character came from a private key line. The mark travels with the cell through scrolling,
    // resizing and insertion; a marked cell is shown only as part of a mask, and a new character written there clears it.
    private const char SecretMark = '\uE000';

    // The same, set at the end of a chunk on a line that may still go on; cleared when the next chunk starts.
    private const char ProvisionalMark = '\uE001';

    private bool hasProvisional;

    // Rows of the main screen the current line wrapped through, not yet recorded: a wrapped line is recorded whole at
    // its line end, after the session marked it, not row by row as it wraps. Bounded by the screen height.
    private readonly List<string[]> openRows = new();
    private readonly Decoder decoder = new UTF8Encoding(false, false).GetDecoder();
    private readonly char[] decoded = new char[16384];
    private readonly StringBuilder sequence = new();
    private readonly Action<byte[]>? reply;
    private readonly Action<string, bool>? lineCommitted;
    private Buffer main;
    private Buffer alternate;
    private Buffer active;
    private ParserState state;
    private char pendingHigh;
    private bool autowrap = true;
    private bool originMode;

    /// <summary>Creates a blank screen.</summary>
    /// <param name="columns">Width in cells.</param>
    /// <param name="rows">Height in cells.</param>
    /// <param name="reply">Receives the bytes a real terminal would send back to a query (cursor position, device
    /// attributes); null when the host's own terminal window answers them.</param>
    /// <param name="lineCommitted">Receives each row of the main screen as a line feed leaves it, and whether it carries on
    /// in the next row (the program wrote past the edge, so the row is not trimmed).</param>
    public TerminalScreen(int columns, int rows, Action<byte[]>? reply = null, Action<string, bool>? lineCommitted = null)
    {
        Columns = Math.Max(2, columns);
        Rows = Math.Max(2, rows);
        this.reply = reply;
        this.lineCommitted = lineCommitted;
        main = new Buffer(Columns, Rows);
        alternate = new Buffer(Columns, Rows);
        active = main;
    }

    private enum ParserState
    {
        Ground,
        Escape,
        EscapeIntermediate,
        Csi,
        Osc,
        OscEscape,
        Ignore,
        IgnoreEscape,
    }

    /// <summary>Width in cells.</summary>
    public int Columns { get; private set; }

    /// <summary>Height in cells.</summary>
    public int Rows { get; private set; }

    /// <summary>Whether the program switched to the alternate (full-screen) buffer.</summary>
    public bool IsAlternateScreen => ReferenceEquals(active, alternate);

    /// <summary>The window title the program set, if any.</summary>
    public string? Title { get; private set; }

    /// <summary>The cursor row, from 0.</summary>
    public int CursorRow => active.Row;

    /// <summary>The cursor column, from 0.</summary>
    public int CursorColumn => Math.Min(active.Column, Columns - 1);

    /// <summary>Whether the program asked for application cursor keys (arrows sent as ESC O A rather than ESC [ A).</summary>
    public bool ApplicationCursorKeys { get; private set; }

    /// <summary>Whether the program asked for bracketed paste.</summary>
    public bool BracketedPaste { get; private set; }

    /// <summary>Feeds bytes as they came from the terminal; a character split across two calls is joined.</summary>
    /// <param name="data">The bytes.</param>
    public void Feed(ReadOnlySpan<byte> data)
    {
        while (!data.IsEmpty)
        {
            var take = Math.Min(data.Length, decoded.Length / 2);
            var count = decoder.GetChars(data[..take], decoded, false);
            for (var i = 0; i < count; i++)
            {
                Process(decoded[i]);
            }

            data = data[take..];
        }
    }

    /// <summary>The screen as plain text lines, trailing spaces removed.</summary>
    /// <returns>One string per row.</returns>
    public IReadOnlyList<string> Lines() => Enumerable.Range(0, Rows).Select(row => active.RowText(row)).ToList();

    /// <summary>Marks the text just written before the cursor as secret (REQ-NFR-009). The session calls this before
    /// every line break and cursor move, so a key line is marked while it is still where it was drawn; the mark then
    /// travels with each cell through scrolling, resizing and insertion. Rows that carry on into the cursor row count as
    /// one line.</summary>
    /// <param name="text">The key line written so far.</param>
    /// <param name="provisional">True at the end of a read chunk, where the line may still go on: the mark hides it,
    /// also through a resize, until the line is judged at the next step (<see cref="SettleProvisionalSecrets"/>), so
    /// the final marks do not depend on where chunks were cut.</param>
    public void MarkSecretAtCursor(string text, bool provisional)
    {
        if (text.Length >= 4)
        {
            hasProvisional |= provisional;
            active.MarkBeforeCursor(text, provisional ? ProvisionalMark : SecretMark);
        }
    }

    /// <summary>Settles the marks set at the end of an earlier chunk once the line has been judged: kept for good when
    /// it is a key line, removed when it is not.</summary>
    /// <param name="keep">True when the line is a key line.</param>
    public void SettleProvisionalSecrets(bool keep)
    {
        if (hasProvisional)
        {
            hasProvisional = false;
            main.ClearMark(ProvisionalMark, keep ? SecretMark : null);
            alternate.ClearMark(ProvisionalMark, keep ? SecretMark : null);
        }
    }

    /// <summary>For each row, whether its text carries on in the next row.</summary>
    /// <returns>One flag per row.</returns>
    public IReadOnlyList<bool> WrappedRows() => Enumerable.Range(0, Rows).Select(active.IsWrapped).ToList();

    /// <summary>The text of the row the cursor is on, up to the end of what was written.</summary>
    /// <returns>The cursor line.</returns>
    public string CursorLine() => active.RowText(active.Row);

    /// <summary>Changes the size, keeping the content at the top and the cursor on screen.</summary>
    /// <param name="columns">New width.</param>
    /// <param name="rows">New height.</param>
    public void Resize(int columns, int rows)
    {
        columns = Math.Max(2, columns);
        rows = Math.Max(2, rows);
        foreach (var open in openRows)
        {
            lineCommitted?.Invoke(Buffer.TextOf(open, trim: false), true);
        }

        openRows.Clear();
        var wasAlternate = IsAlternateScreen;
        var lift = Math.Max(0, main.Row - (rows - 1));
        main = main.Resized(columns, rows, lift);
        alternate = alternate.Resized(columns, rows, Math.Max(0, alternate.Row - (rows - 1)));
        active = wasAlternate ? alternate : main;

        Columns = columns;
        Rows = rows;
    }

    private static bool IsMarked(string cell) => cell.Length > 0 && cell[0] is SecretMark or ProvisionalMark;

    private static int CellWidth(string grapheme)
    {
        var rune = Rune.GetRuneAt(grapheme, 0);
        var value = rune.Value;
        if (value < 0x1100)
        {
            return 1;
        }

        var wide = value is (>= 0x1100 and <= 0x115F) or (>= 0x2E80 and <= 0x303E) or (>= 0x3041 and <= 0x33FF)
            or (>= 0x3400 and <= 0x4DBF) or (>= 0x4E00 and <= 0x9FFF) or (>= 0xA000 and <= 0xA4CF) or (>= 0xAC00 and <= 0xD7A3)
            or (>= 0xF900 and <= 0xFAFF) or (>= 0xFE30 and <= 0xFE4F) or (>= 0xFF00 and <= 0xFF60) or (>= 0xFFE0 and <= 0xFFE6)
            or (>= 0x1F300 and <= 0x1F64F) or (>= 0x1F900 and <= 0x1F9FF) or (>= 0x20000 and <= 0x3FFFD);
        return wide ? 2 : 1;
    }

    private static bool IsCombining(string text)
    {
        var category = CharUnicodeInfo.GetUnicodeCategory(text, 0);
        return category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark
            || text[0] == '\u200D' || text[0] is >= '\uFE00' and <= '\uFE0F';
    }

    private void Process(char character)
    {
        switch (state)
        {
            case ParserState.Ground:
                Ground(character);
                break;
            case ParserState.Escape:
                Escape(character);
                break;
            case ParserState.EscapeIntermediate:
                // ESC ( B and the like: the character set is not modelled; one character ends it.
                if (sequence.Length > 0 && sequence[0] == '#' && character == '8')
                {
                    active.Fill('E');
                }

                state = ParserState.Ground;
                break;
            case ParserState.Csi:
                if (character is >= '\u0040' and <= '\u007E')
                {
                    Csi(character);
                    state = ParserState.Ground;
                }
                else if (character == '\u001B')
                {
                    state = ParserState.Escape;
                }
                else if (character < ' ')
                {
                    Control(character);
                }
                else
                {
                    sequence.Append(character);
                }

                break;
            case ParserState.Osc:
                if (character == '\u0007')
                {
                    Osc();
                    state = ParserState.Ground;
                }
                else if (character == '\u001B')
                {
                    state = ParserState.OscEscape;
                }
                else if (sequence.Length < 4096)
                {
                    sequence.Append(character);
                }

                break;
            case ParserState.OscEscape:
                Osc();
                state = ParserState.Ground;
                if (character != '\\')
                {
                    Process(character);
                }

                break;
            case ParserState.Ignore:
                if (character == '\u001B')
                {
                    state = ParserState.IgnoreEscape;
                }
                else if (character == '\u0007')
                {
                    state = ParserState.Ground;
                }

                break;
            case ParserState.IgnoreEscape:
                state = character == '\\' ? ParserState.Ground : ParserState.Ignore;
                break;
        }
    }

    private void Ground(char character)
    {
        if (character < ' ' || character == '\u007F')
        {
            Control(character);
            return;
        }

        if (character is >= '\u0080' and <= '\u009F')
        {
            return;
        }

        if (char.IsHighSurrogate(character))
        {
            pendingHigh = character;
            return;
        }

        string text;
        if (char.IsLowSurrogate(character))
        {
            if (pendingHigh == '\0')
            {
                return;
            }

            text = new string(new[] { pendingHigh, character });
            pendingHigh = '\0';
        }
        else
        {
            text = character.ToString();
        }

        Print(text);
    }

    private void Print(string text)
    {
        if (IsCombining(text))
        {
            active.AppendToPrevious(text);
            return;
        }

        var width = CellWidth(text);
        if (active.PendingWrap)
        {
            if (autowrap)
            {
                active.Column = 0;
                LineFeed(soft: true);
            }

            active.PendingWrap = false;
        }

        if (width == 2 && active.Column == Columns - 1)
        {
            active.Set(active.Row, active.Column, Blank);
            if (autowrap)
            {
                active.Column = 0;
                LineFeed(soft: true);
            }
        }

        active.Set(active.Row, active.Column, text);
        if (width == 2 && active.Column + 1 < Columns)
        {
            active.Set(active.Row, active.Column + 1, WideTail);
        }

        var next = active.Column + width;
        if (next >= Columns)
        {
            active.Column = Columns - 1;
            active.PendingWrap = true;
        }
        else
        {
            active.Column = next;
        }
    }

    private void Control(char character)
    {
        switch (character)
        {
            case '\u001B':
                sequence.Clear();
                state = ParserState.Escape;
                break;
            case '\r':
                active.Column = 0;
                active.PendingWrap = false;
                break;
            case '\n':
            case '\u000B':
            case '\u000C':
                LineFeed();
                break;
            case '\b':
                active.PendingWrap = false;
                active.Column = Math.Max(0, Math.Min(active.Column, Columns - 1) - 1);
                break;
            case '\t':
                active.PendingWrap = false;
                active.Column = Math.Min(Columns - 1, ((active.Column / 8) + 1) * 8);
                break;
            default:
                break;
        }
    }

    private void LineFeed(bool soft = false)
    {
        if (!IsAlternateScreen)
        {
            if (soft)
            {
                openRows.Add(active.RowCells(active.Row));
                if (openRows.Count >= Rows)
                {
                    // Longer than the screen: the oldest part is recorded now as a piece of the line.
                    lineCommitted?.Invoke(Buffer.TextOf(openRows[0], trim: false), true);
                    openRows.RemoveAt(0);
                }
            }
            else
            {
                var text = string.Concat(openRows.Select(row => Buffer.TextOf(row, trim: false))) + active.RowText(active.Row);
                openRows.Clear();
                lineCommitted?.Invoke(text, false);
            }
        }

        active.SetWrapped(active.Row, soft);
        active.PendingWrap = false;
        if (active.Row == active.ScrollBottom)
        {
            active.ScrollUp(active.ScrollTop, active.ScrollBottom, 1);
        }
        else if (active.Row < Rows - 1)
        {
            active.Row++;
        }
    }

    private void Escape(char character)
    {
        switch (character)
        {
            case '[':
                sequence.Clear();
                state = ParserState.Csi;
                return;
            case ']':
                sequence.Clear();
                state = ParserState.Osc;
                return;
            case 'P':
            case '_':
            case '^':
            case 'X':
                state = ParserState.Ignore;
                return;
            case '(':
            case ')':
            case '*':
            case '+':
            case '#':
            case '%':
                sequence.Clear().Append(character);
                state = ParserState.EscapeIntermediate;
                return;
            case '7':
                active.Save();
                break;
            case '8':
                active.Restore();
                break;
            case 'D':
                IndexDown();
                break;
            case 'E':
                active.Column = 0;
                IndexDown();
                break;
            case 'M':
                active.PendingWrap = false;
                if (active.Row == active.ScrollTop)
                {
                    active.ScrollDown(active.ScrollTop, active.ScrollBottom, 1);
                }
                else if (active.Row > 0)
                {
                    active.Row--;
                }

                break;
            case 'c':
                main = new Buffer(Columns, Rows);
                alternate = new Buffer(Columns, Rows);
                active = main;
                autowrap = true;
                originMode = false;
                Title = null;
                break;
            default:
                break;
        }

        state = ParserState.Ground;
    }

    private void IndexDown()
    {
        active.PendingWrap = false;
        if (active.Row == active.ScrollBottom)
        {
            active.ScrollUp(active.ScrollTop, active.ScrollBottom, 1);
        }
        else if (active.Row < Rows - 1)
        {
            active.Row++;
        }
    }

    private void Csi(char final)
    {
        var text = sequence.ToString();
        var prefix = text.Length > 0 && text[0] is '?' or '>' or '<' or '=' ? text[0] : '\0';
        var body = prefix == '\0' ? text : text[1..];
        var intermediate = body.Length > 0 && body[^1] is >= ' ' and <= '/' ? body[^1] : '\0';
        if (intermediate != '\0')
        {
            body = body.TrimEnd(' ', '!', '"', '#', '$', '%', '&', '\'', '(', ')', '*', '+', ',', '-', '.', '/');
        }

        var parameters = body.Split(';', ':').Select(p => int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0).ToArray();
        int Arg(int index, int fallback) => index < parameters.Length && parameters[index] > 0 ? parameters[index] : fallback;

        if (intermediate != '\0')
        {
            return;
        }

        if (prefix == '?')
        {
            switch (final)
            {
                case 'h':
                case 'l':
                    foreach (var mode in parameters)
                    {
                        PrivateMode(mode, final == 'h');
                    }

                    break;
                case 'n' when Arg(0, 0) == 6:
                    Reply($"\u001B[?{CursorRow + 1};{CursorColumn + 1}R");
                    break;
                default:
                    break;
            }

            return;
        }

        if (prefix == '>')
        {
            if (final == 'c')
            {
                Reply("\u001B[>0;10;1c");
            }

            return;
        }

        if (prefix != '\0')
        {
            return;
        }

        if (final is not ('m' or 'n' or 'c' or 't'))
        {
            active.PendingWrap = false;
        }

        var top = originMode ? active.ScrollTop : 0;
        var bottom = originMode ? active.ScrollBottom : Rows - 1;
        switch (final)
        {
            case 'A':
                active.Row = Math.Max(active.Row >= active.ScrollTop ? active.ScrollTop : 0, active.Row - Arg(0, 1));
                break;
            case 'B':
            case 'e':
                active.Row = Math.Min(active.Row <= active.ScrollBottom ? active.ScrollBottom : Rows - 1, active.Row + Arg(0, 1));
                break;
            case 'C':
            case 'a':
                active.Column = Math.Min(Columns - 1, active.Column + Arg(0, 1));
                break;
            case 'D':
                active.Column = Math.Max(0, Math.Min(active.Column, Columns - 1) - Arg(0, 1));
                break;
            case 'E':
                active.Row = Math.Min(Rows - 1, active.Row + Arg(0, 1));
                active.Column = 0;
                break;
            case 'F':
                active.Row = Math.Max(0, active.Row - Arg(0, 1));
                active.Column = 0;
                break;
            case 'G':
            case '`':
                active.Column = Math.Clamp(Arg(0, 1) - 1, 0, Columns - 1);
                break;
            case 'd':
                active.Row = Math.Clamp(top + Arg(0, 1) - 1, top, bottom);
                break;
            case 'H':
            case 'f':
                active.Row = Math.Clamp(top + Arg(0, 1) - 1, top, bottom);
                active.Column = Math.Clamp(Arg(1, 1) - 1, 0, Columns - 1);
                break;
            case 'J':
                EraseDisplay(parameters.Length > 0 ? parameters[0] : 0);
                break;
            case 'K':
                EraseLine(parameters.Length > 0 ? parameters[0] : 0);
                break;
            case 'L':
                if (active.Row >= active.ScrollTop && active.Row <= active.ScrollBottom)
                {
                    active.ScrollDown(active.Row, active.ScrollBottom, Arg(0, 1));
                    active.Column = 0;
                }

                break;
            case 'M':
                if (active.Row >= active.ScrollTop && active.Row <= active.ScrollBottom)
                {
                    active.ScrollUp(active.Row, active.ScrollBottom, Arg(0, 1));
                    active.Column = 0;
                }

                break;
            case 'P':
                active.DeleteCells(Arg(0, 1));
                break;
            case '@':
                active.InsertCells(Arg(0, 1));
                break;
            case 'X':
                active.EraseCells(Arg(0, 1));
                break;
            case 'S':
                active.ScrollUp(active.ScrollTop, active.ScrollBottom, Arg(0, 1));
                break;
            case 'T' when parameters.Length <= 1:
                active.ScrollDown(active.ScrollTop, active.ScrollBottom, Arg(0, 1));
                break;
            case 'r':
                var newTop = Arg(0, 1) - 1;
                var newBottom = Arg(1, Rows) - 1;
                if (newTop < newBottom && newBottom < Rows)
                {
                    active.ScrollTop = newTop;
                    active.ScrollBottom = newBottom;
                    active.Row = originMode ? newTop : 0;
                    active.Column = 0;
                }

                break;
            case 's':
                active.Save();
                break;
            case 'u':
                active.Restore();
                break;
            case 'n':
                if (Arg(0, 0) == 6)
                {
                    Reply($"\u001B[{CursorRow + 1 - top};{CursorColumn + 1}R");
                }
                else if (Arg(0, 0) == 5)
                {
                    Reply("\u001B[0n");
                }

                break;
            case 'c':
                if (Arg(0, 0) == 0)
                {
                    Reply("\u001B[?62;22c");
                }

                break;
            case 't':
                if (Arg(0, 0) == 18)
                {
                    Reply($"\u001B[8;{Rows};{Columns}t");
                }

                break;
            default:
                break;
        }
    }

    private void PrivateMode(int mode, bool on)
    {
        switch (mode)
        {
            case 1049:
                if (on && !IsAlternateScreen)
                {
                    main.Save();
                    alternate = new Buffer(Columns, Rows);
                    active = alternate;
                }
                else if (!on && IsAlternateScreen)
                {
                    active = main;
                    main.Restore();
                }

                break;
            case 47:
            case 1047:
                if (on && !IsAlternateScreen)
                {
                    alternate = new Buffer(Columns, Rows);
                    active = alternate;
                }
                else if (!on && IsAlternateScreen)
                {
                    active = main;
                }

                break;
            case 1:
                ApplicationCursorKeys = on;
                break;
            case 7:
                autowrap = on;
                break;
            case 6:
                originMode = on;
                active.Row = on ? active.ScrollTop : 0;
                active.Column = 0;
                break;
            case 2004:
                BracketedPaste = on;
                break;
            default:
                break;
        }
    }

    private void EraseDisplay(int mode)
    {
        switch (mode)
        {
            case 0:
                active.ClearRow(active.Row, Math.Min(active.Column, Columns - 1), Columns - 1);
                for (var row = active.Row + 1; row < Rows; row++)
                {
                    active.ClearRow(row, 0, Columns - 1);
                }

                break;
            case 1:
                for (var row = 0; row < active.Row; row++)
                {
                    active.ClearRow(row, 0, Columns - 1);
                }

                active.ClearRow(active.Row, 0, Math.Min(active.Column, Columns - 1));
                break;
            default:
                for (var row = 0; row < Rows; row++)
                {
                    active.ClearRow(row, 0, Columns - 1);
                }

                break;
        }
    }

    private void EraseLine(int mode)
    {
        var column = Math.Min(active.Column, Columns - 1);
        switch (mode)
        {
            case 0:
                active.ClearRow(active.Row, column, Columns - 1);
                break;
            case 1:
                active.ClearRow(active.Row, 0, column);
                break;
            default:
                active.ClearRow(active.Row, 0, Columns - 1);
                break;
        }
    }

    private void Osc()
    {
        var text = sequence.ToString();
        var split = text.IndexOf(';');
        var code = split < 0 ? text : text[..split];
        var value = split < 0 ? string.Empty : text[(split + 1)..];
        if (code is "0" or "2")
        {
            Title = value;
        }
        else if (code is "10" or "11" && value == "?")
        {
            Reply($"\u001B]{code};rgb:{(code == "10" ? "ffff/ffff/ffff" : "0000/0000/0000")}\u001B\\");
        }
    }

    private void Reply(string text) => reply?.Invoke(Encoding.ASCII.GetBytes(text));

    /// <summary>One screen buffer (main or alternate) with its cursor and scroll region.</summary>
    private sealed class Buffer
    {
        private string[][] cells;
        private bool[] wrapped;
        private (int Row, int Column, bool Wrap) saved;

        public Buffer(int columns, int rows)
        {
            ColumnCount = columns;
            RowCount = rows;
            cells = Enumerable.Range(0, rows).Select(_ => NewRow(columns)).ToArray();
            wrapped = new bool[rows];
            ScrollBottom = rows - 1;
        }

        public int ColumnCount { get; }

        public int RowCount { get; }

        public int Row { get; set; }

        public int Column { get; set; }

        public bool PendingWrap { get; set; }

        public int ScrollTop { get; set; }

        public int ScrollBottom { get; set; }

        public static string[] NewRow(int columns) => Enumerable.Repeat(Blank, columns).ToArray();

        public void Set(int row, int column, string text)
        {
            if (row >= 0 && row < RowCount && column >= 0 && column < ColumnCount)
            {
                if (cells[row][column] == WideTail && column > 0 && text != WideTail)
                {
                    cells[row][column - 1] = Blank;
                }

                cells[row][column] = text;
            }
        }

        public void AppendToPrevious(string text)
        {
            var column = PendingWrap ? Column : Column - 1;
            while (column > 0 && cells[Row][column] == WideTail)
            {
                column--;
            }

            if (column >= 0)
            {
                cells[Row][column] += text;
            }
        }

        public string RowText(int row, bool trim = true) => TextOf(cells[row], trim);

        public string[] RowCells(int row) => cells[row];

        public static string TextOf(string[] rowCells, bool trim)
        {
            var builder = new StringBuilder();
            var inSecret = false;
            foreach (var cell in rowCells)
            {
                if (IsMarked(cell))
                {
                    if (!inSecret)
                    {
                        builder.Append(SecretFilter.Mask);
                        inSecret = true;
                    }

                    continue;
                }

                if (cell != WideTail)
                {
                    inSecret = false;
                    builder.Append(cell);
                }
            }

            return trim ? builder.ToString().TrimEnd() : builder.ToString();
        }

        public void MarkBeforeCursor(string text, char mark)
        {
            var lastRow = Math.Clamp(Row, 0, RowCount - 1);
            var end = PendingWrap ? ColumnCount : Math.Min(Column, ColumnCount);
            var firstRow = lastRow;
            while (firstRow > 0 && wrapped[firstRow - 1])
            {
                firstRow--;
            }

            // The line's characters up to the cursor, each with its cell, marks left out.
            var line = new StringBuilder();
            var owners = new List<(int Row, int Column)>();
            for (var row = firstRow; row <= lastRow; row++)
            {
                for (var column = 0; column < (row == lastRow ? end : ColumnCount); column++)
                {
                    var cell = cells[row][column];
                    if (cell == WideTail)
                    {
                        continue;
                    }

                    foreach (var character in IsMarked(cell) ? cell[1..] : cell)
                    {
                        line.Append(character);
                        owners.Add((row, column));
                    }
                }
            }

            // Not found when a resize cut or moved the line while it was written: everything written on it before the
            // cursor is marked instead (more is hidden, nothing is shown).
            var at = line.ToString().LastIndexOf(text, StringComparison.Ordinal);
            var length = text.Length;
            if (at < 0)
            {
                at = 0;
                length = owners.Count;
            }

            for (var i = at; i < at + length; i++)
            {
                var (row, column) = owners[i];
                var cell = cells[row][column];
                if (!IsMarked(cell) && cell != Blank)
                {
                    cells[row][column] = mark + cell;
                }
                else if (cell[0] == ProvisionalMark && mark == SecretMark)
                {
                    cells[row][column] = mark + cell[1..];
                }
            }
        }

        public void ClearMark(char mark, char? replacement)
        {
            foreach (var row in cells)
            {
                for (var column = 0; column < row.Length; column++)
                {
                    if (row[column].Length > 0 && row[column][0] == mark)
                    {
                        row[column] = replacement + row[column][1..];
                    }
                }
            }
        }

        public bool IsWrapped(int row) => row >= 0 && row < RowCount && wrapped[row];

        public void SetWrapped(int row, bool value)
        {
            if (row >= 0 && row < RowCount)
            {
                wrapped[row] = value;
            }
        }

        public void ClearRow(int row, int from, int to)
        {
            for (var column = Math.Max(0, from); column <= Math.Min(to, ColumnCount - 1); column++)
            {
                cells[row][column] = Blank;
            }
        }

        public void Fill(char character)
        {
            foreach (var row in cells)
            {
                Array.Fill(row, character.ToString());
            }
        }

        public void ScrollUp(int top, int bottom, int count)
        {
            count = Math.Min(count, bottom - top + 1);
            for (var i = 0; i < count; i++)
            {
                for (var row = top; row < bottom; row++)
                {
                    cells[row] = cells[row + 1];
                    wrapped[row] = wrapped[row + 1];
                }

                cells[bottom] = NewRow(ColumnCount);
                wrapped[bottom] = false;
            }
        }

        public void ScrollDown(int top, int bottom, int count)
        {
            count = Math.Min(count, bottom - top + 1);
            for (var i = 0; i < count; i++)
            {
                for (var row = bottom; row > top; row--)
                {
                    cells[row] = cells[row - 1];
                    wrapped[row] = wrapped[row - 1];
                }

                cells[top] = NewRow(ColumnCount);
                wrapped[top] = false;
            }
        }

        public void DeleteCells(int count)
        {
            var row = cells[Row];
            var column = Math.Min(Column, ColumnCount - 1);
            count = Math.Min(count, ColumnCount - column);
            Array.Copy(row, column + count, row, column, ColumnCount - column - count);
            Array.Fill(row, Blank, ColumnCount - count, count);
        }

        public void InsertCells(int count)
        {
            var row = cells[Row];
            var column = Math.Min(Column, ColumnCount - 1);
            count = Math.Min(count, ColumnCount - column);
            Array.Copy(row, column, row, column + count, ColumnCount - column - count);
            Array.Fill(row, Blank, column, count);
        }

        public void EraseCells(int count) => ClearRow(Row, Math.Min(Column, ColumnCount - 1), Math.Min(Column, ColumnCount - 1) + count - 1);

        public void Save() => saved = (Row, Column, PendingWrap);

        public void Restore()
        {
            Row = Math.Clamp(saved.Row, 0, RowCount - 1);
            Column = Math.Clamp(saved.Column, 0, ColumnCount - 1);
            PendingWrap = saved.Wrap;
        }

        public Buffer Resized(int columns, int rows, int lift)
        {
            var resized = new Buffer(columns, rows);
            for (var row = 0; row < rows && row + lift < RowCount; row++)
            {
                var source = cells[row + lift];
                resized.wrapped[row] = wrapped[row + lift] && columns == ColumnCount;
                for (var column = 0; column < columns && column < ColumnCount; column++)
                {
                    resized.cells[row][column] = source[column];
                }
            }

            resized.Row = Math.Clamp(Row - lift, 0, rows - 1);
            resized.Column = Math.Clamp(Column, 0, columns - 1);
            resized.saved = (Math.Clamp(saved.Row - lift, 0, rows - 1), Math.Clamp(saved.Column, 0, columns - 1), false);
            return resized;
        }
    }
}
