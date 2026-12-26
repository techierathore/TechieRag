using Xunit;
namespace TechieRag.Media.Tests;

/// <summary>REQ-RAG-179, REQ-RAG-180, REQ-RAG-184: requests are checked before anything downloads.</summary>
public sealed class MediaGeneratorTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "trmedia-" + Guid.NewGuid().ToString("N"));

    /// <summary>Creates the scratch folder.</summary>
    public MediaGeneratorTests()
    {
        Directory.CreateDirectory(folder);
    }

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(folder, recursive: true);

    /// <summary>A length becomes H3's frame count: 24 a second, rounded up onto the 5 + 17k grid, within 5 to 362.</summary>
    [Theory(DisplayName = "REQ-RAG-180 FramesForAlignsToTheEngineGrid")]
    [InlineData(4.45, 107)]
    [InlineData(4.5, 124)]
    [InlineData(0.1, 5)]
    [InlineData(6, 158)]
    [InlineData(60, 362)]
    public void FramesForAlignsToTheEngineGrid(double seconds, int expected) =>
        Assert.Equal(expected, MediaGenerator.FramesFor(seconds));

    /// <summary>A clip without a reference picture is refused at once, naming the reason.</summary>
    [Fact(DisplayName = "REQ-RAG-180 VideoWithoutPictureIsRefused")]
    public void VideoWithoutPictureIsRefused()
    {
        var error = Assert.Throws<ArgumentException>(() => MediaGenerator.ValidateVideo(Video([], [])));
        Assert.Contains("picture", error.Message, StringComparison.Ordinal);
    }

    /// <summary>A missing voice file is refused at once and named.</summary>
    [Fact(DisplayName = "REQ-RAG-180 VideoWithMissingVoiceIsRefused")]
    public void VideoWithMissingVoiceIsRefused()
    {
        var picture = Touch("p.png");
        var missing = Path.Combine(folder, "nope.wav");
        var error = Assert.Throws<ArgumentException>(() => MediaGenerator.ValidateVideo(Video([picture], [missing])));
        Assert.Contains(missing, error.Message, StringComparison.Ordinal);
    }

    /// <summary>More than three voice samples, or a size off the 32-pixel grid, is refused.</summary>
    [Fact(DisplayName = "REQ-RAG-180 VideoLimitsAreChecked")]
    public void VideoLimitsAreChecked()
    {
        var picture = Touch("p.png");
        var voice = TestAudio.WriteVoice(Path.Combine(folder, "v.wav"), 2.5);
        Assert.Throws<ArgumentException>(() => MediaGenerator.ValidateVideo(Video([picture], [voice, voice, voice, voice])));
        Assert.Throws<ArgumentException>(() => MediaGenerator.ValidateVideo(new VideoRequest
        {
            Prompt = "x", Pictures = [picture], OutputPath = Path.Combine(folder, "o.mp4"), Width = 500,
        }));
        MediaGenerator.ValidateVideo(Video([picture], [voice]));
    }

    /// <summary>A picture request with the video model, or a size off the 64-pixel grid, is refused.</summary>
    [Fact(DisplayName = "REQ-RAG-179 PictureLimitsAreChecked")]
    public void PictureLimitsAreChecked()
    {
        Assert.Throws<ArgumentException>(() => MediaGenerator.ValidatePicture(new PictureRequest
        {
            Prompt = "x", OutputPath = "o.png", Model = MediaModel.MiniMaxH3Talking,
        }));
        Assert.Throws<ArgumentException>(() => MediaGenerator.ValidatePicture(new PictureRequest
        {
            Prompt = "x", OutputPath = "o.png", Width = 500,
        }));
        MediaGenerator.ValidatePicture(new PictureRequest { Prompt = "x", OutputPath = "o.png" });
    }

    /// <summary>An invalid video request fails before the hub is asked for anything.</summary>
    [Fact(DisplayName = "REQ-RAG-184 InvalidVideoDownloadsNothing")]
    public async Task InvalidVideoDownloadsNothing()
    {
        var hub = new ScriptedHub(new Dictionary<string, byte[]> { ["Ref2VA/a.safetensors"] = [1] });
        var generator = new MediaGenerator(new MediaGeneratorOptions { ModelRoot = folder }, hub, new Uri("https://huggingface.co/"));
        await Assert.ThrowsAsync<ArgumentException>(() => generator.GenerateVideoAsync(Video([], [])));
        Assert.Empty(hub.Requests);
    }

    /// <summary>Model files land in the model root's media folder, under the model's name.</summary>
    [Fact(DisplayName = "REQ-RAG-181 ModelFolderIsUnderTheModelRoot")]
    public void ModelFolderIsUnderTheModelRoot()
    {
        var generator = new MediaGenerator(new MediaGeneratorOptions { ModelRoot = folder });
        Assert.Equal(Path.Combine(folder, "media", "MiniMax-H3"), generator.GetModelDirectory(MediaModel.MiniMaxH3Talking));
        Assert.Equal(Path.Combine(folder, "media", "sd-turbo"), generator.GetModelDirectory(MediaModel.SdTurbo));
    }

    private VideoRequest Video(string[] pictures, string[] voices) => new()
    {
        Prompt = "Papa says hello.",
        Pictures = pictures,
        Voices = voices,
        OutputPath = Path.Combine(folder, "out.mp4"),
    };

    private string Touch(string name)
    {
        var path = Path.Combine(folder, name);
        File.WriteAllBytes(path, [0]);
        return path;
    }
}
