using Xunit;
namespace TechieRag.Media.Tests;

/// <summary>REQ-RAG-179: a real picture through the public call, when the model is on this machine.</summary>
public sealed class LivePictureTests
{
    /// <summary>GeneratePictureAsync writes a 512 x 512 PNG with SD-Turbo and reports sampling progress.</summary>
    [LivePictureFact(DisplayName = "REQ-RAG-179 PictureIsWrittenWithProgress")]
    public async Task PictureIsWrittenWithProgress()
    {
        var output = Path.Combine(Path.GetTempPath(), "trmedia-live-" + Guid.NewGuid().ToString("N") + ".png");
        var stages = new List<string>();
        var progress = new InlineProgress(p =>
        {
            lock (stages)
            {
                stages.Add(p.Stage);
            }
        });
        try
        {
            var result = await new MediaGenerator().GeneratePictureAsync(new PictureRequest { Prompt = "a red apple on a wooden table", OutputPath = output }, progress);
            var header = File.ReadAllBytes(result.FilePath)[..24];
            Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, header[..4]);
            Assert.Equal(512, (header[16] << 24) | (header[17] << 16) | (header[18] << 8) | header[19]);
            Assert.Contains("sampling", stages);
        }
        finally
        {
            File.Delete(output);
        }
    }

    /// <summary>The factory's <c>sd-turbo</c> generator writes a picture from a picture-from-text input, with the model already on disk.</summary>
    [LivePictureFact(DisplayName = "REQ-RAG-188 FactoryPictureGeneratorWritesItsFile")]
    public async Task FactoryPictureGeneratorWritesItsFile()
    {
        AssertModelOnDisk();
        var output = Path.Combine(TestFolder.New("media-factory"), "picture.png");
        var generator = MediaGeneratorFactory.CreateForModel("sd-turbo", null, new NoDownloadHandler(), null, null);

        var result = await generator.GenerateAsync(new PictureFromTextInput { Prompt = "a red apple on a wooden table", OutputPath = output });

        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, File.ReadAllBytes(result.FilePath)[..4]);
    }

    /// <summary>
    /// A cancel given at the first sampling report reaches the engine: it stops at its next step, so far fewer than
    /// the 20 steps asked are reported, the call ends as cancelled and no picture is written.
    /// </summary>
    [LivePictureFact(DisplayName = "REQ-RAG-191 CancelDuringAPictureStopsTheEngine")]
    public async Task CancelDuringAPictureStopsTheEngine()
    {
        AssertModelOnDisk();
        const int Steps = 20;
        var output = Path.Combine(TestFolder.New("media-factory"), "cancelled.png");
        var generator = MediaGeneratorFactory.CreateForModel("sd-turbo", null, new NoDownloadHandler(), null, null);
        using var cancel = new CancellationTokenSource();
        var reports = new List<MediaProgress>();
        var progress = new InlineProgress(p =>
        {
            lock (reports)
            {
                reports.Add(p);
            }

            if (p.Stage == "sampling" && p.Completed >= 1)
            {
                cancel.Cancel();
            }
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => generator.GenerateAsync(
            new PictureFromTextInput { Prompt = "a red apple on a wooden table", OutputPath = output, Steps = Steps }, progress, cancel.Token));

        var sampled = reports.Where(r => r.Stage == "sampling").Select(r => r.Completed).ToList();
        File.WriteAllLines(Path.ChangeExtension(output, ".txt"), reports.Select(r => $"{r.Stage} {r.Completed}/{r.Total}"));
        Assert.NotEmpty(sampled);
        Assert.True(sampled.Max() <= 3, $"The engine went on to step {sampled.Max()} of {Steps}.");
        Assert.False(File.Exists(output));
    }

    private static void AssertModelOnDisk()
    {
        var missing = ModelFiles.Missing(MediaModel.SdTurbo);
        Assert.True(missing.Count == 0, $"Required model files are missing and nothing is downloaded: {string.Join(", ", missing)}");
    }
}
