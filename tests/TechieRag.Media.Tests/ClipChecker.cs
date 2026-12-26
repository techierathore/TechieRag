using System.Globalization;
using System.Text;
using TechieRag.Abstractions;
using TechieRag.Models;

namespace TechieRag.Media.Tests;

/// <summary>What a clip check decided.</summary>
internal enum ClipVerdict
{
    /// <summary>Every asked word was heard with its time, and no sound was found that was not asked for.</summary>
    Pass,

    /// <summary>Confirmed wrong words, or unwanted sound.</summary>
    Fail,

    /// <summary>Evidence is missing or a word is disputed; this is not a pass.</summary>
    Unresolved,
}

/// <summary>One asked word beside what was heard.</summary>
/// <param name="Asked">The asked word; <see langword="null"/> for a word heard that was not asked for.</param>
/// <param name="Heard">The heard word, when there is one.</param>
/// <param name="Start">When it starts, in seconds, when the service says.</param>
/// <param name="End">When it ends, in seconds, when the service says.</param>
/// <param name="Verdict">This word's own verdict.</param>
/// <param name="Note">Why it is not a pass.</param>
internal sealed record ClipWord(string? Asked, string? Heard, double? Start, double? End, ClipVerdict Verdict, string Note);

/// <summary>The result of a clip check: the line asked for beside the transcript.</summary>
internal sealed record ClipCheck(
    ClipVerdict Verdict, string Line, string Heard, IReadOnlyList<ClipWord> Words, IReadOnlyList<string> UnwantedSound, string Engine)
{
    /// <summary>Lays the asked words beside the heard ones, then the sound findings.</summary>
    public string Table()
    {
        var table = new StringBuilder().AppendLine(CultureInfo.InvariantCulture, $"{Verdict}. Asked: {Line} | Heard: {Heard}");
        foreach (var word in Words)
        {
            table.AppendLine(CultureInfo.InvariantCulture, $"{word.Asked ?? "-"} | {word.Heard ?? "-"} | {word.Start} - {word.End} | {word.Verdict} {word.Note}");
        }

        foreach (var finding in UnwantedSound)
        {
            table.AppendLine(finding);
        }

        return table.ToString();
    }
}

/// <summary>Checks a clip's spoken words through <see cref="ISpeechToText"/>, and its other sound apart (REQ-RAG-191).</summary>
internal static class ClipChecker
{
    /// <summary>Checks one clip.</summary>
    /// <param name="speech">What hears the words.</param>
    /// <param name="clip">The MP4 or sound file.</param>
    /// <param name="line">The line asked for.</param>
    /// <param name="language">The language code.</param>
    /// <param name="disputed">Asked words a person disputes having heard; each stays unresolved.</param>
    /// <returns>The check.</returns>
    public static async Task<ClipCheck> CheckAsync(
        ISpeechToText speech, string clip, string line, string language, IReadOnlyCollection<string>? disputed = null)
    {
        var wav = Path.Combine(TestFolder.New("clip-check"), "sound.wav");
        ClipSound.Extract(clip, wav);
        SpeechTranscript transcript;
        await using (var audio = File.OpenRead(wav))
        {
            transcript = await speech.TranscribeAsync(audio, "sound.wav", new SpeechRecognitionOptions { Language = language }).ConfigureAwait(false);
        }

        var asked = Split(line);
        var heard = transcript.Segments.Count > 0
            ? transcript.Segments.Where(s => Normalize(s.Text).Length > 0)
                .Select(s => (Text: s.Text.Trim(), Start: (double?)s.Start.TotalSeconds, End: (double?)s.End.TotalSeconds)).ToList()
            : Split(transcript.Text).Select(w => (Text: w, Start: (double?)null, End: (double?)null)).ToList();
        var words = Compare(asked, heard, (transcript as SpeechCheckTranscript)?.HeardPieces, disputed ?? []);

        var timed = heard.Count > 0 && heard.All(h => h.Start is not null && h.End > h.Start);
        var samples = ClipSound.Read(wav);
        var unwanted = ClipSound.Unwanted(samples, timed ? heard.Select(h => (h.Start!.Value, h.End!.Value)).ToList() : null);

        var verdict = unwanted.Count > 0 || words.Any(w => w.Verdict == ClipVerdict.Fail) ? ClipVerdict.Fail
            : !timed || words.Count == 0 || words.Any(w => w.Verdict == ClipVerdict.Unresolved) ? ClipVerdict.Unresolved
            : ClipVerdict.Pass;
        return new ClipCheck(verdict, line, transcript.Text, words, unwanted, $"{speech.Name}, {speech.ModelName}");
    }

    /// <summary>Gets a word without punctuation, with the two nasal marks Hindi writes interchangeably made one.</summary>
    public static string Normalize(string word) => new(word.Normalize(NormalizationForm.FormC)
        .Where(c => !char.IsPunctuation(c) && !char.IsSymbol(c) && !char.IsWhiteSpace(c))
        .Select(c => c == 'ँ' ? 'ं' : char.ToLowerInvariant(c))
        .ToArray());

    private static List<string> Split(string text) =>
        text.Split([' ', '…', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries).Where(w => Normalize(w).Length > 0).ToList();

    private static List<ClipWord> Compare(
        List<string> asked, List<(string Text, double? Start, double? End)> heard, string? heardPieces, IReadOnlyCollection<string> disputed)
    {
        var disputedWords = disputed.Select(Normalize).ToHashSet();
        var second = heardPieces is null ? null : Align(asked, Split(heardPieces)).Where(p => p.Asked is not null).ToDictionary(p => p.Asked!.Value, p => p.Matches);
        var words = new List<ClipWord>();
        foreach (var (a, h, matches) in Align(asked, heard.Select(w => w.Text).ToList()))
        {
            var word = a is null ? null : asked[a.Value];
            var said = h is null ? default : heard[h.Value];
            var (verdict, note) =
                word is not null && disputedWords.Contains(Normalize(word)) ? (ClipVerdict.Unresolved, "disputed by a listener")
                : heard.Count == 0 ? (ClipVerdict.Unresolved, "nothing was heard")
                : a is not null && second is not null && second[a.Value] != matches ? (ClipVerdict.Unresolved, "the two readings disagree")
                : !matches ? (ClipVerdict.Fail, word is null ? "not asked for" : "wrong or missing word")
                : said.Start is null || said.End is null ? (ClipVerdict.Unresolved, "no time given")
                : (ClipVerdict.Pass, string.Empty);
            words.Add(new ClipWord(word, said.Text, said.Start, said.End, verdict, note));
        }

        return words;
    }

    /// <summary>Pairs asked and heard words with the fewest changes.</summary>
    private static List<(int? Asked, int? Heard, bool Matches)> Align(List<string> asked, List<string> heard)
    {
        bool Same(int a, int h) => Normalize(asked[a]) == Normalize(heard[h]);
        var cost = new int[asked.Count + 1, heard.Count + 1];
        for (var a = 0; a <= asked.Count; a++)
        {
            for (var h = 0; h <= heard.Count; h++)
            {
                cost[a, h] = a == 0 ? h : h == 0 ? a : Math.Min(
                    cost[a - 1, h - 1] + (Same(a - 1, h - 1) ? 0 : 1), Math.Min(cost[a - 1, h], cost[a, h - 1]) + 1);
            }
        }

        var pairs = new List<(int?, int?, bool)>();
        for (int a = asked.Count, h = heard.Count; a > 0 || h > 0;)
        {
            if (a > 0 && h > 0 && cost[a, h] == cost[a - 1, h - 1] + (Same(a - 1, h - 1) ? 0 : 1))
            {
                pairs.Add((a - 1, h - 1, Same(a - 1, h - 1)));
                a--;
                h--;
            }
            else if (a > 0 && cost[a, h] == cost[a - 1, h] + 1)
            {
                pairs.Add((a - 1, null, false));
                a--;
            }
            else
            {
                pairs.Add((null, h - 1, false));
                h--;
            }
        }

        pairs.Reverse();
        return pairs;
    }
}
