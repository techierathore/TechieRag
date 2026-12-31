using System.Text.Json;
using TechieRag.Abstractions;
using TechieRag.Models;
using Xunit;

namespace TechieRag.Media.Tests;

/// <summary>
/// REQ-RAG-180, REQ-RAG-183, REQ-RAG-191: the clip check on made sounds and a stand-in recogniser. A made tone can no
/// longer pass as a voice.
/// </summary>
public sealed class ClipCheckerTests
{
    private const string Line = "एक… दो… तीन… आ रहा हूँ!";
    private static readonly string[] Words = ["एक,", "दो,", "तीन", "आ", "रहा", "हूँ"];
    private readonly string folder = TestFolder.New("clip-check");

    /// <summary>A pure tone as the sound of a talking clip never passes, even when a recogniser claims the whole line over it.</summary>
    [Fact(DisplayName = "REQ-RAG-180 MadeToneNeverPasses")]
    public async Task MadeToneNeverPasses()
    {
        var tone = TestAudio.Write(Path.Combine(folder, "tone.wav"), TestAudio.Tone(3, 220, 0.25));
        var claimed = await CheckAsync(tone, Words.Select((w, i) => (w, i * 0.5, (i * 0.5) + 0.45)).ToArray());
        Assert.Equal(ClipVerdict.Fail, claimed.Verdict);
        Assert.NotEmpty(claimed.UnwantedSound);

        var silent = await CheckAsync(tone, []);
        Assert.NotEqual(ClipVerdict.Pass, silent.Verdict);

        var misheard = await CheckAsync(tone, [("करते", 0.0, 0.5), ("हैं", 0.5, 0.54)]);
        Assert.Equal(ClipVerdict.Fail, misheard.Verdict);
    }

    /// <summary>The proof program's clip is judged by the same check, so a tone given as its voice sample and copied into the clip fails it.</summary>
    [Fact(DisplayName = "REQ-RAG-183 ToneClipWithSoundStreamDoesNotPass")]
    public async Task ToneClipWithSoundStreamDoesNotPass()
    {
        var tone = TestAudio.Write(Path.Combine(folder, "tone.wav"), TestAudio.Tone(2.5, 440, 0.25));
        var result = await CheckAsync(tone, [("एक", 0.1, 0.6)]);
        Assert.Equal(ClipVerdict.Fail, result.Verdict);
    }

    /// <summary>Speech-like words with every asked word timed and silence around them pass.</summary>
    [Fact(DisplayName = "REQ-RAG-191 TimedWordsAndNoOtherSoundPass")]
    public async Task TimedWordsAndNoOtherSoundPass()
    {
        var (clip, times) = Speech(TestAudio.Silence(1));
        var result = await CheckAsync(clip, times);
        Assert.True(result.Verdict == ClipVerdict.Pass, result.Table());
    }

    /// <summary>A tone after the last word is found and fails the clip although every word is right.</summary>
    [Fact(DisplayName = "REQ-RAG-191 TailToneFailsAClipWithRightWords")]
    public async Task TailToneFailsAClipWithRightWords()
    {
        var (clip, times) = Speech(TestAudio.Join(TestAudio.Silence(0.2), TestAudio.Tone(0.8, 984, 0.01)));
        var result = await CheckAsync(clip, times);
        Assert.Equal(ClipVerdict.Fail, result.Verdict);
        Assert.Contains(result.UnwantedSound, f => f.Contains("outside the words", StringComparison.Ordinal));
        Assert.All(result.Words, w => Assert.Equal(ClipVerdict.Pass, w.Verdict));
    }

    /// <summary>
    /// The clip of 24 December, kept as a failing example (Fixtures/clip-24-december.mp4), with its own sound and the
    /// word times the speech check service heard in it on 25 December: every word is right, and the music after the
    /// last word (from about 3.6 s to the end, notes near 220, 330, 440, 588 and 990 Hz) still fails it.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(DisplayName = "REQ-RAG-191 MusicAfterTheWordsOf24DecemberFails")]
    public async Task MusicAfterTheWordsOf24DecemberFails()
    {
        var clip = Path.Combine(TestFolder.Root, "tests", "TechieRag.Media.Tests", "Fixtures", "clip-24-december.mp4");
        (string, double, double)[] heard = [("एक,", 0.15, 0.75), ("दो,", 0.75, 1.27), ("तीन", 1.29, 1.97), ("आ", 1.97, 2.37), ("रहा", 2.37, 2.63), ("हूँ", 2.63, 2.97)];
        var result = await CheckAsync(clip, heard);
        Assert.Equal(ClipVerdict.Fail, result.Verdict);
        Assert.All(result.Words, w => Assert.Equal(ClipVerdict.Pass, w.Verdict));
        Assert.Contains(result.UnwantedSound, f => f.StartsWith("tone or music outside the words, 3.", StringComparison.Ordinal));
    }

    /// <summary>Words heard without times stay unresolved.</summary>
    [Fact(DisplayName = "REQ-RAG-191 MissingTimesStayUnresolved")]
    public async Task MissingTimesStayUnresolved()
    {
        var (clip, _) = Speech(TestAudio.Silence(1));
        var result = await ClipChecker.CheckAsync(new FakeSpeech(Line, []), clip, Line, "hi");
        Assert.True(result.Verdict == ClipVerdict.Unresolved, result.Table());
        Assert.All(result.Words, w => Assert.Equal(ClipVerdict.Unresolved, w.Verdict));
    }

    /// <summary>A word a listener disputes stays unresolved and prevents a pass.</summary>
    [Fact(DisplayName = "REQ-RAG-191 DisputedWordStaysUnresolved")]
    public async Task DisputedWordStaysUnresolved()
    {
        var (clip, times) = Speech(TestAudio.Silence(1));
        var result = await CheckAsync(clip, times, ["तीन"]);
        Assert.Equal(ClipVerdict.Unresolved, result.Verdict);
        Assert.Equal(ClipVerdict.Unresolved, Assert.Single(result.Words, w => w.Asked!.StartsWith("तीन", StringComparison.Ordinal)).Verdict);
    }

    /// <summary>A wrong word, or a word that was not asked for, fails the clip.</summary>
    [Fact(DisplayName = "REQ-RAG-191 WrongWordFails")]
    public async Task WrongWordFails()
    {
        var (clip, times) = Speech(TestAudio.Silence(1));
        var wrong = times.ToArray();
        wrong[2] = ("पांच", wrong[2].Item2, wrong[2].Item3);
        Assert.Equal(ClipVerdict.Fail, (await CheckAsync(clip, wrong)).Verdict);
        Assert.Equal(ClipVerdict.Fail, (await CheckAsync(clip, [.. times, ("पापा", 2.6, 2.7)])).Verdict);
    }

    /// <summary>When the service's two readings of a word differ, the word is disputed, not passed and not confirmed wrong.</summary>
    [Fact(DisplayName = "REQ-RAG-191 DisagreeingReadingsStayUnresolved")]
    public async Task DisagreeingReadingsStayUnresolved()
    {
        var (clip, times) = Speech(TestAudio.Silence(1));
        var result = await ClipChecker.CheckAsync(new FakeSpeech(Line, times, "एक दो पांच आ रहा हूं"), clip, Line, "hi");
        Assert.True(result.Verdict == ClipVerdict.Unresolved, result.Table());
    }

    /// <summary>The service's answer becomes a transcript with timed words.</summary>
    [Fact(DisplayName = "REQ-RAG-191 ServiceAnswerBecomesTimedSegments")]
    public void ServiceAnswerBecomesTimedSegments()
    {
        using var answer = JsonDocument.Parse("""{"heard":"एक, दो","times":[["एक,",0.0,0.7],["दो",0.7,1.2]],"heardPieces":"एक, दो","timesPieces":[["एक,",0.15,0.7],["दो",0.7,1.2]]}""");
        var transcript = SpeechCheckServiceSpeechToText.Read(answer.RootElement, "hi");
        Assert.Equal(2, transcript.Segments.Count);
        Assert.Equal(TimeSpan.FromSeconds(0.15), transcript.Segments[0].Start);
        Assert.Equal("एक, दो", transcript.HeardPieces);
    }

    private Task<ClipCheck> CheckAsync(string clip, (string Word, double Start, double End)[] times, string[]? disputed = null) =>
        ClipChecker.CheckAsync(new FakeSpeech(string.Join(' ', times.Select(t => t.Word)), times), clip, Line, "hi", disputed);

    /// <summary>Six speech-like bursts with gaps, then a tail.</summary>
    private (string Clip, (string Word, double Start, double End)[] Times) Speech(float[] tail)
    {
        var parts = new List<float[]> { TestAudio.Silence(0.1) };
        var times = new List<(string, double, double)>();
        var at = 0.1;
        for (var i = 0; i < Words.Length; i++)
        {
            parts.Add(TestAudio.Burst(0.3, 130 + (i % 3 * 40)));
            parts.Add(TestAudio.Silence(0.1));
            times.Add((Words[i], at, at + 0.3));
            at += 0.4;
        }

        parts.Add(tail);
        return (TestAudio.Write(Path.Combine(folder, "speech.wav"), TestAudio.Join([.. parts])), [.. times]);
    }

    private sealed class FakeSpeech(string text, (string Word, double Start, double End)[] times, string? pieces = null) : ISpeechToText
    {
        public string Name => "stand-in";

        public string ModelName => "none";

        public IReadOnlyList<string> SupportedExtensions => [".wav"];

        public bool SupportsSegments => true;

        public Task<SpeechTranscript> TranscribeAsync(
            Stream audio, string fileName, SpeechRecognitionOptions? options = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<SpeechTranscript>(new SpeechCheckTranscript
            {
                Text = text,
                HeardPieces = pieces,
                Segments = times.Select((t, i) => new TranscriptSegment
                {
                    Index = i,
                    Text = t.Word,
                    Start = TimeSpan.FromSeconds(t.Start),
                    End = TimeSpan.FromSeconds(t.End),
                }).ToList(),
            });
    }
}
