using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace TechieRag.Media.Tests;

/// <summary>REQ-RAG-191 and REQ-RAG-188: the scene of 24 December made again through the factory, and checked.</summary>
public sealed class LiveFactoryClipTests
{
    /// <summary>
    /// The H3 generator from the factory makes the scene from both pictures, the direction and the voice sample with
    /// the model files on disk; the clip and its check (words with times, other sound, model, engine, time of each
    /// part) are written under tests/.artifacts/media-factory, and the clip passes the check.
    /// </summary>
    /// <returns>A task.</returns>
    [LiveClipRunFact(DisplayName = "REQ-RAG-191 FactoryRemakeOfTheSceneSpeaksTheAskedLine")]
    public async Task FactoryRemakeOfTheSceneSpeaksTheAskedLine()
    {
        var scene = ClipScene.Read();
        var missing = ModelFiles.Missing(MediaModel.MiniMaxH3Talking);
        Assert.True(missing.Count == 0, $"Required model files are missing and nothing is downloaded: {string.Join(", ", missing)}");
        using var speech = await ClipScene.OpenSpeechAsync();
        var folder = TestFolder.New("media-factory");
        var generator = MediaGeneratorFactory.CreateForModel(MediaGeneratorFactory.MiniMaxH3Route, null, new NoDownloadHandler(), null, null);
        var watch = Stopwatch.StartNew();
        var parts = new Dictionary<string, double>();
        var progress = new InlineProgress(p =>
        {
            lock (parts)
            {
                parts.TryAdd(p.Stage, Math.Round(watch.Elapsed.TotalSeconds, 1));
            }
        });
        using var guard = MemoryGuard.StopBelow(25);

        var result = await generator.GenerateAsync(
            new TalkingClipInput
            {
                Prompt = scene.Direction,
                Pictures = [scene.Picture1, scene.Picture2],
                Voices = [scene.Voice],
                OutputPath = Path.Combine(folder, "clip.mp4"),
                Width = 480,
                Height = 864,
                Seconds = scene.Seconds,
                Steps = 20,
                Seed = 42,
                LowMemory = true,
            },
            progress,
            guard.Token);
        var made = watch.Elapsed.TotalSeconds;
        var check = await ClipChecker.CheckAsync(speech, result.FilePath, scene.Line, scene.Language);

        // Each part runs from its first report to the next part's first report.
        var starts = parts.OrderBy(p => p.Value).ToList();
        var seconds = starts.Select((p, i) => new { Part = p.Key, StartsAtSecond = p.Value, Seconds = Math.Round((i + 1 < starts.Count ? starts[i + 1].Value : made) - p.Value, 1) });
        await File.WriteAllTextAsync(
            Path.Combine(folder, "check.json"),
            JsonSerializer.Serialize(
                new
                {
                    clip = result.FilePath,
                    route = generator.Description.Route,
                    model = generator.Description.Files[0],
                    engine = generator.Description.Engine,
                    speechCheck = check.Engine,
                    verdict = check.Verdict.ToString(),
                    asked = check.Line,
                    heard = check.Heard,
                    words = check.Words.Select(w => new { w.Asked, w.Heard, w.Start, w.End, verdict = w.Verdict.ToString(), w.Note }),
                    unwantedSound = check.UnwantedSound,
                    parts = seconds,
                    generationSeconds = Math.Round(result.Elapsed.TotalSeconds, 1),
                    speechCheckSeconds = Math.Round(watch.Elapsed.TotalSeconds - made, 1),
                },
                new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        Assert.True(check.Verdict == ClipVerdict.Pass, check.Table());
    }
}

/// <summary>Reports on the calling thread, so a test can act at the moment of a report.</summary>
internal sealed class InlineProgress(Action<MediaProgress> action) : IProgress<MediaProgress>
{
    /// <inheritdoc/>
    public void Report(MediaProgress value) => action(value);
}
