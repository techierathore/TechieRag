using Xunit;

namespace TechieRag.Media.Tests;

/// <summary>REQ-RAG-191 with the real speech check service, on the saved voice sample and on the clip of 24 December.</summary>
public sealed class LiveSpeechCheckTests
{
    private static readonly string Clip24 = Path.Combine(TestFolder.Root, "tests", ".artifacts", "picture-and-video-models", "Delivery", "clip.mp4");

    /// <summary>The service hears the saved voice sample as the asked line, word by word with times, and finds no other sound.</summary>
    [LiveSpeechFact(DisplayName = "REQ-RAG-191 SavedVoiceSampleIsHeardWithTimes")]
    public async Task SavedVoiceSampleIsHeardWithTimes()
    {
        var scene = ClipScene.Read();
        using var speech = await ClipScene.OpenSpeechAsync();
        var result = await ClipChecker.CheckAsync(speech, scene.Voice, scene.Line, scene.Language);
        Assert.True(result.Verdict == ClipVerdict.Pass, result.Table());
        Assert.All(result.Words, w => Assert.True(w.End > w.Start));
    }

    /// <summary>
    /// The clip of 24 December, whose words the service hears but whose listener heard no voice, does not pass: the
    /// tone after the last word is found, and each disputed word stays unresolved.
    /// </summary>
    [LiveSpeechFact(true, DisplayName = "REQ-RAG-191 ClipOf24DecemberDoesNotPass")]
    public async Task ClipOf24DecemberDoesNotPass()
    {
        var scene = ClipScene.Read();
        using var speech = await ClipScene.OpenSpeechAsync();
        var disputed = scene.Line.Split([' ', '…'], StringSplitOptions.RemoveEmptyEntries);
        var result = await ClipChecker.CheckAsync(speech, Clip24, scene.Line, scene.Language, disputed);
        await File.WriteAllTextAsync(Path.Combine(TestFolder.New("clip-check"), "clip-24-december.txt"), result.Table());
        Assert.True(result.Verdict == ClipVerdict.Fail, result.Table());
        Assert.Contains(result.UnwantedSound, f => f.StartsWith("tone or music outside the words, 3.", StringComparison.Ordinal));
        Assert.All(result.Words.Where(w => w.Asked is not null), w => Assert.Equal(ClipVerdict.Unresolved, w.Verdict));
    }

    /// <summary>Runs when the scene and the service are there.</summary>
    private sealed class LiveSpeechFactAttribute : FactAttribute
    {
        public LiveSpeechFactAttribute(bool needsClip = false) =>
            Skip = ClipScene.SkipReason() ?? (needsClip && !File.Exists(Clip24) ? $"The clip of 24 December is not at {Clip24}." : null);
    }
}
