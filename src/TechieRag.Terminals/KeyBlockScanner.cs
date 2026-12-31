using System.Text;

namespace TechieRag.Terminals;

/// <summary>
/// The one entrance filter for private key blocks (REQ-NFR-009): it reads the program's output bytes as they arrive,
/// before the screen model can scroll, overwrite or drop a line, and hands every line of a block to the secret filter,
/// which then hides it in every model-bound string. Escape sequences are skipped (colours, titles), cursor moves to
/// another row end a line as a line break does, and a line split across reads is joined. A block runs from its BEGIN
/// line to its END line, or to the first line that cannot be key material.
/// </summary>
internal sealed class KeyBlockScanner
{
    private readonly Action<string> keyLine;
    private readonly StringBuilder line = new();
    private State state;
    private bool inside;
    private int dashRun;
    private bool fiveDashes;

    /// <summary>Initializes a new instance of the <see cref="KeyBlockScanner"/> class.</summary>
    /// <param name="keyLine">Receives each complete line of a key block.</param>
    public KeyBlockScanner(Action<string> keyLine) => this.keyLine = keyLine;

    private enum State
    {
        Text,
        Escape,
        EscapeIntermediate,
        ControlSequence,
        StringSequence,
        StringEscape,
    }

    /// <summary>Reads the next output bytes.</summary>
    /// <param name="data">The bytes, split anywhere.</param>
    public void Feed(ReadOnlySpan<byte> data)
    {
        foreach (var b in data)
        {
            Step(b);
        }
    }

    /// <summary>Whether this byte can end a line or move the cursor away from it (a line break, or the start of an
    /// escape sequence): the screen is fed up to such a byte, and the key line drawn so far is marked before it.</summary>
    /// <param name="b">The byte.</param>
    /// <returns>True at a step boundary.</returns>
    public static bool IsBoundary(byte b) => b is (byte)'\n' or (byte)'\r' or 0x0B or 0x0C or 0x1B;

    /// <summary>Whether the line written so far can be judged now: false while inside an escape sequence.</summary>
    public bool CanJudge => state == State.Text;

    /// <summary>The key line being written right now, as far as it goes (the cursor sits at its end); null when the
    /// current line is not part of a key block.</summary>
    /// <returns>The text, at least 4 characters, or null.</returns>
    public string? Partial()
    {
        if ((!inside && !fiveDashes) || line.Length < 4 || state != State.Text)
        {
            return null;
        }

        var partial = line.ToString().Trim();
        return partial.Length >= 4 && (SecretFilter.PrivateKeyBegin.IsMatch(partial) || (inside && SecretFilter.IsKeyBody(partial))) ? partial : null;
    }

    private void Step(byte b)
    {
        switch (state)
        {
            case State.Text:
                Text(b);
                break;
            case State.Escape:
                state = State.Text;
                if (b == '[')
                {
                    state = State.ControlSequence;
                }
                else if (b is (byte)']' or (byte)'P' or (byte)'_' or (byte)'^' or (byte)'X')
                {
                    state = State.StringSequence;
                }
                else if (b is (byte)'(' or (byte)')' or (byte)'*' or (byte)'+' or (byte)'#' or (byte)'%' or (byte)' ')
                {
                    state = State.EscapeIntermediate;
                }
                else if (b is (byte)'M' or (byte)'D' or (byte)'E')
                {
                    EndLine();
                }

                break;
            case State.EscapeIntermediate:
                state = State.Text;
                break;
            case State.ControlSequence:
                if (b is >= 0x40 and <= 0x7E)
                {
                    state = State.Text;

                    // Moves to another row (absolute position, up, down, next or previous line, row) end the line.
                    if (b is (byte)'H' or (byte)'f' or (byte)'A' or (byte)'B' or (byte)'E' or (byte)'F' or (byte)'d')
                    {
                        EndLine();
                    }
                }

                break;
            case State.StringSequence:
                if (b == 0x07)
                {
                    state = State.Text;
                }
                else if (b == 0x1B)
                {
                    state = State.StringEscape;
                }

                break;
            case State.StringEscape:
                state = b == '\\' ? State.Text : State.StringSequence;
                break;
        }
    }

    private void Text(byte b)
    {
        if (b == 0x1B)
        {
            state = State.Escape;
        }
        else if (b is (byte)'\n' or (byte)'\r' or 0x0B or 0x0C)
        {
            EndLine();
        }
        else if (b == '\t')
        {
            line.Append(' ');
        }
        else if (b == 0x08)
        {
            if (line.Length > 0)
            {
                line.Length--;
            }
        }
        else if (b is >= 0x20 and < 0x7F)
        {
            line.Append((char)b);
            dashRun = b == '-' ? dashRun + 1 : 0;
            fiveDashes |= dashRun >= 5;
        }
        else if (b >= 0x80)
        {
            // Not ASCII: never key material.
            line.Append('\u00B7');
        }

        if (line.Length > 4096)
        {
            // A line this long is no key line; keep the end, which is what a block could continue with.
            line.Remove(0, line.Length - 1024);
        }
    }

    private void EndLine()
    {
        var text = line.ToString().Trim();
        line.Clear();
        dashRun = 0;
        fiveDashes = false;
        if (SecretFilter.PrivateKeyBegin.IsMatch(text))
        {
            keyLine(text);
            inside = !SecretFilter.PrivateKeyEnd.IsMatch(text);
        }
        else if (inside)
        {
            if (SecretFilter.PrivateKeyEnd.IsMatch(text))
            {
                keyLine(text);
                inside = false;
            }
            else if (SecretFilter.IsKeyBody(text))
            {
                if (text.Length > 0)
                {
                    keyLine(text);
                }
            }
            else
            {
                inside = false;
            }
        }
    }
}
