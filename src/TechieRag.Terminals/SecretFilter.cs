using System.Text;
using System.Text.RegularExpressions;

namespace TechieRag.Terminals;

/// <summary>
/// Hides secrets in text bound for the model or a log (REQ-NFR-009): provider keys and tokens by their shapes,
/// name-and-value pairs such as <c>password=…</c> or <c>API_KEY: …</c>, bearer tokens, credentials in a URL, private
/// key blocks, and the exact strings the host says are secret. Control characters other than line breaks are removed,
/// so no raw terminal byte reaches the model. A filter by pattern can miss a secret of an unknown shape: the host adds
/// its own keys to <see cref="TerminalOptions.KnownSecrets"/>.
/// </summary>
public sealed class SecretFilter
{
    /// <summary>The text that replaces a secret.</summary>
    public const string Mask = "[secret hidden]";

    private static readonly TimeSpan Limit = TimeSpan.FromMilliseconds(250);

    private static readonly (Regex Pattern, string Replacement)[] BuiltIn =
    {
        (new Regex(@"-----BEGIN [A-Z0-9 ]*PRIVATE KEY-----[\s\S]*?(?:-----END [A-Z0-9 ]*PRIVATE KEY-----|\z)", RegexOptions.CultureInvariant, Limit), Mask),
        (new Regex(@"(?i)\b([a-z][a-z0-9+.\-]*://)[^\s/:@]+:[^\s/@]+@", RegexOptions.CultureInvariant, Limit), "$1" + Mask + "@"),
        (new Regex(@"(?i)\b(bearer|token|basic)\s+[A-Za-z0-9._\-~+/]{16,}=*", RegexOptions.CultureInvariant, Limit), "$1 " + Mask),
        (new Regex(@"(?i)\b([A-Za-z0-9_.\-]*(?:password|passwd|passphrase|pwd|secret|token|api[_\-]?key|apikey|access[_\-]?key|private[_\-]?key|client[_\-]?secret|auth)[A-Za-z0-9_.\-]*)(\s*[:=]\s*)(""[^""\r\n]*""|'[^'\r\n]*'|[^\s""']+)", RegexOptions.CultureInvariant, Limit), "$1$2" + Mask),
        // A flag named for a secret, then its value as the next word: "--password hunter2", "--api-key abc".
        (new Regex(@"(?i)(?<![A-Za-z0-9])(--?[A-Za-z0-9_\-]*(?:password|passwd|passphrase|pwd|secret|token|api[_\-]?key|apikey|access[_\-]?key|private[_\-]?key|client[_\-]?secret|auth)[A-Za-z0-9_\-]*)(\s+)(""[^""\r\n]*""|'[^'\r\n]*'|[^\s""']+)", RegexOptions.CultureInvariant, Limit), "$1$2" + Mask),
        // A line that is only a long base64 run of mixed case and digits: the body of a key or certificate whose BEGIN
        // line is not in the text (scrolled away, or before the read's cursor). Hex hashes are one case, so they stay.
        (new Regex(@"(?m)^[ \t]*(?=[A-Za-z0-9+/]*[A-Z])(?=[A-Za-z0-9+/]*[a-z])(?=[A-Za-z0-9+/]*[0-9])[A-Za-z0-9+/]{40,}={0,2}[ \t]*$", RegexOptions.CultureInvariant, Limit), Mask),
        (new Regex(@"\bsk-(?:ant-|proj-|live-|test-|or-)?[A-Za-z0-9_\-]{16,}", RegexOptions.CultureInvariant, Limit), Mask),
        (new Regex(@"\b(?:gh[pousr]_[A-Za-z0-9]{20,}|github_pat_[A-Za-z0-9_]{20,}|glpat-[A-Za-z0-9_\-]{20,}|hf_[A-Za-z0-9]{20,}|xox[abprs]-[A-Za-z0-9\-]{10,}|AIza[0-9A-Za-z_\-]{30,}|AKIA[0-9A-Z]{16}|npm_[A-Za-z0-9]{30,})\b", RegexOptions.CultureInvariant, Limit), Mask),
        (new Regex(@"\beyJ[A-Za-z0-9_\-]{8,}\.[A-Za-z0-9_\-]{8,}\.[A-Za-z0-9_\-]{8,}", RegexOptions.CultureInvariant, Limit), Mask),
    };

    private readonly IReadOnlyList<string> knownSecrets;
    private readonly IReadOnlyList<Regex> extra;

    // Lines the sessions saw inside a private key block, newest last, bounded: hidden wherever they appear later, in
    // any model-bound string, whether or not the block's BEGIN line is still in that string (REQ-NFR-009).
    private const int KeyLineLimit = 4096;
    private readonly LinkedList<string> keyLines = new();
    private readonly HashSet<string> keyLineSet = new(StringComparer.Ordinal);
    private string[] keyLinesLongestFirst = Array.Empty<string>();

    /// <summary>Creates a filter.</summary>
    /// <param name="knownSecrets">Exact secret strings from the host; strings shorter than four characters are ignored.</param>
    /// <param name="patterns">Extra patterns from the host.</param>
    public SecretFilter(IEnumerable<string>? knownSecrets = null, IEnumerable<string>? patterns = null)
    {
        this.knownSecrets = (knownSecrets ?? Array.Empty<string>()).Where(s => !string.IsNullOrEmpty(s) && s.Length >= 4).OrderByDescending(s => s.Length).ToList();
        extra = (patterns ?? Array.Empty<string>()).Select(p => new Regex(p, RegexOptions.CultureInvariant, Limit)).ToList();
    }

    /// <summary>Returns the text with secrets masked and control characters removed.</summary>
    /// <param name="text">The text.</param>
    /// <returns>Safe text.</returns>
    public string Filter(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var result = RemoveControls(text);
        foreach (var secret in knownSecrets)
        {
            result = result.Replace(secret, Mask, StringComparison.Ordinal);
        }

        foreach (var line in Volatile.Read(ref keyLinesLongestFirst))
        {
            result = result.Replace(line, Mask, StringComparison.Ordinal);
        }

        foreach (var (pattern, replacement) in BuiltIn)
        {
            result = Replace(pattern, result, replacement);
        }

        foreach (var pattern in extra)
        {
            result = Replace(pattern, result, Mask);
        }

        return result;
    }

    /// <summary>Filters a program's argument list: each argument as text, and the argument after a flag named for a
    /// secret (<c>--password</c>, <c>--api-key</c>, <c>--token</c> …) is hidden whole, since the pair is two separate
    /// arguments that no single-text pattern sees together (REQ-NFR-009).</summary>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The filtered arguments.</returns>
    public IReadOnlyList<string> FilterArguments(IReadOnlyList<string> arguments)
    {
        var result = new List<string>(arguments.Count);
        for (var i = 0; i < arguments.Count; i++)
        {
            // The value after a secret-named flag is hidden even when it begins with a hyphen ("--password -x9"):
            // hiding a following flag by mistake costs less than showing a password.
            var hide = i > 0 && SecretFlag.IsMatch(arguments[i - 1]);
            result.Add(hide ? Mask : Filter(arguments[i]));
        }

        return result;
    }

    /// <summary>Remembers a line seen inside a private key block, so it is hidden wherever it shows up later.</summary>
    /// <param name="line">The line; shorter than 4 characters is ignored.</param>
    internal void AddKeyLine(string line)
    {
        line = line.Trim();
        if (line.Length < 4 || line == Mask)
        {
            return;
        }

        lock (keyLines)
        {
            if (!keyLineSet.Add(line))
            {
                return;
            }

            keyLines.AddLast(line);
            if (keyLines.Count > KeyLineLimit)
            {
                keyLineSet.Remove(keyLines.First!.Value);
                keyLines.RemoveFirst();
            }

            Volatile.Write(ref keyLinesLongestFirst, keyLines.OrderByDescending(l => l.Length).ToArray());
        }
    }

    /// <summary>Whether a line can be part of a private key block's body: base64, a PEM header, or empty. Any other
    /// line ends the block, so a key printed without its END line does not hide all later output.</summary>
    /// <param name="line">The trimmed line.</param>
    /// <returns>True when it can be key material.</returns>
    internal static bool IsKeyBody(string line) => line.Length == 0 || KeyBody.IsMatch(line);

    private static readonly Regex KeyBody = new(@"^(?:[A-Za-z0-9+/=]+|(?:Proc-Type|DEK-Info): .*)$", RegexOptions.CultureInvariant, Limit);

    /// <summary>The first line of a private key block.</summary>
    internal static readonly Regex PrivateKeyBegin = new(@"-----BEGIN [A-Z0-9 ]*PRIVATE KEY-----", RegexOptions.CultureInvariant, Limit);

    /// <summary>The last line of a private key block.</summary>
    internal static readonly Regex PrivateKeyEnd = new(@"-----END [A-Z0-9 ]*PRIVATE KEY-----", RegexOptions.CultureInvariant, Limit);

    private static readonly Regex SecretFlag = new(@"(?i)^--?[A-Za-z0-9_\-]*(?:password|passwd|passphrase|pwd|secret|token|api[_\-]?key|apikey|access[_\-]?key|private[_\-]?key|client[_\-]?secret|auth)[A-Za-z0-9_\-]*$", RegexOptions.CultureInvariant, Limit);

    private static string Replace(Regex pattern, string text, string replacement)
    {
        try
        {
            return pattern.Replace(text, replacement);
        }
        catch (RegexMatchTimeoutException)
        {
            // A pattern that cannot finish in time must not let the text through unfiltered.
            return Mask;
        }
    }

    private static string RemoveControls(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            if (character == '\n' || character == '\t' || (character >= ' ' && character != '\u007F' && character is not (>= '\u0080' and <= '\u009F')))
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }
}
