using System.Text.RegularExpressions;
using TechieRag.Terminals.Pty;

namespace TechieRag.Terminals;

/// <summary>What kind of input the screen seems to be waiting for.</summary>
public enum TerminalPromptKind
{
    /// <summary>No sign of a wait on screen. Silence alone proves nothing.</summary>
    None,

    /// <summary>A prompt or question at the cursor: the program may be waiting for an answer.</summary>
    Question,

    /// <summary>A password, passphrase or code: only the owner may answer.</summary>
    Secret,

    /// <summary>A request to allow, approve, trust or confirm: only the owner may answer.</summary>
    Permission,
}

/// <summary>Evidence of a possible wait for input (REQ-FN-079): what the screen shows at the cursor.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="CursorLine">The line at the cursor.</param>
/// <param name="Lines">The relevant lines for the owner: the cursor line and up to four lines above it.</param>
/// <param name="Fingerprint">Changes when the prompt changes; used to drop stale agent input.</param>
public sealed record TerminalPrompt(TerminalPromptKind Kind, string CursorLine, IReadOnlyList<string> Lines, string Fingerprint)
{
    /// <summary>Whether the screen shows a possible wait.</summary>
    public bool IsPossibleWait => Kind != TerminalPromptKind.None;

    /// <summary>Whether only the owner may answer it.</summary>
    public bool OwnerOnly => Kind is TerminalPromptKind.Secret or TerminalPromptKind.Permission;
}

/// <summary>Reads the screen for signs that the program waits for input. It never uses silence as evidence.</summary>
internal static class PromptDetector
{
    private static readonly TimeSpan Limit = TimeSpan.FromMilliseconds(100);

    private static readonly Regex SecretPrompt = new(
        @"(?i)(password|passphrase|passcode|\bpin\b|one[- ]time code|verification code|\botp\b|security code|secret|api key|token)[^\n]{0,60}[:?>]\s*$",
        RegexOptions.CultureInvariant, Limit);

    private static readonly Regex PermissionPrompt = new(
        @"(?i)(\ballow\b|\bapprove\b|permission|\bgrant\b|\btrust\b|authori[sz]e|\bsudo\b|do you want to|are you sure|\bproceed\b|\boverwrite\b|\bdelete\b|\[y/n\]|\(y/n\)|\by/n\b|yes/no|\[yes/no\])",
        RegexOptions.CultureInvariant, Limit);

    private static readonly Regex YesNo = new(@"(?i)(\[y/n\]|\(y/n\)|\by/n\b|yes/no)", RegexOptions.CultureInvariant, Limit);

    private static readonly Regex QuestionEnd = new(
        @"([?:>$#%\]\)»❯›→]|press (enter|return|any key)[^\n]*)\s*$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, Limit);

    /// <summary>Looks at the screen and the terminal's line mode.</summary>
    /// <param name="lines">The screen lines.</param>
    /// <param name="cursorRow">The cursor row.</param>
    /// <param name="mode">The line mode, where known.</param>
    /// <returns>The evidence.</returns>
    public static TerminalPrompt Detect(IReadOnlyList<string> lines, int cursorRow, TerminalInputMode mode)
    {
        cursorRow = Math.Clamp(cursorRow, 0, Math.Max(0, lines.Count - 1));
        var cursorLine = lines.Count == 0 ? string.Empty : lines[cursorRow];
        var context = new List<string>();
        for (var row = Math.Max(0, cursorRow - 4); row <= cursorRow && row < lines.Count; row++)
        {
            if (lines[row].Length > 0)
            {
                context.Add(lines[row]);
            }
        }

        var kind = TerminalPromptKind.None;
        if (mode.LooksLikeHiddenEntry || Matches(SecretPrompt, cursorLine))
        {
            kind = TerminalPromptKind.Secret;
        }
        else if (context.Skip(Math.Max(0, context.Count - 4)).Any(line => Matches(PermissionPrompt, line) && (line.Contains('?', StringComparison.Ordinal) || Matches(YesNo, line))))
        {
            kind = TerminalPromptKind.Permission;
        }
        else if (cursorLine.Length > 0 && Matches(QuestionEnd, cursorLine))
        {
            kind = TerminalPromptKind.Question;
        }

        // The kind, the cursor's place and every line the decision looked at: a changed question above an unchanged
        // "[y/n]" line, or the same line turning into a password prompt, is a new prompt.
        var fingerprint = $"{kind}|{cursorRow}|{string.Join('\n', context)}|{cursorLine}";
        return new TerminalPrompt(kind, cursorLine, context, fingerprint);
    }

    private static bool Matches(Regex pattern, string text)
    {
        try
        {
            return pattern.IsMatch(text);
        }
        catch (RegexMatchTimeoutException)
        {
            // Unknown counts as a possible wait for the owner rather than a free pass for the agent.
            return true;
        }
    }
}
