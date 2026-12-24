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

    private sealed class InlineProgress(Action<MediaProgress> action) : IProgress<MediaProgress>
    {
        public void Report(MediaProgress value) => action(value);
    }
}
