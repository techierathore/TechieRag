using Xunit;

namespace TechieRag.Media.Tests;

/// <summary>
/// REQ-RAG-190: every refusal names what is supported and makes no request at all to the stand-in download server,
/// not even the file listing.
/// </summary>
public sealed class RefusalTests
{
    private static readonly Uri HubAddress = new("https://huggingface.co/");
    private readonly string folder = TestFolder.New("media-factory");
    private readonly ScriptedHub hub = new(new Dictionary<string, byte[]> { ["Ref2VA/a.safetensors"] = [1], ["sd_turbo.safetensors"] = [1] });

    /// <summary>A video model the H3 engine does not know is refused, although it is marked as a talking-video model.</summary>
    /// <returns>A task.</returns>
    [Fact(DisplayName = "REQ-RAG-190 UnknownVideoModelIsRefused")]
    public async Task UnknownVideoModelIsRefused()
    {
        var other = new MediaModel("wan", MediaModelKind.TalkingVideo, "someone/wan", "main", ["wan.safetensors"]);
        var error = await Refused(() => Generator().GenerateVideoAsync(
            new VideoRequest { Prompt = "x", Pictures = [Picture()], OutputPath = Out(), Model = other }));
        Assert.Contains("MiniMaxAI/MiniMax-H3", error.Message, StringComparison.Ordinal);
    }

    /// <summary>A picture model that is not one model file stable-diffusion.cpp reads is refused.</summary>
    /// <returns>A task.</returns>
    [Fact(DisplayName = "REQ-RAG-190 UnknownPictureModelIsRefused")]
    public async Task UnknownPictureModelIsRefused()
    {
        var other = MediaModel.MiniMaxH3Talking with { Kind = MediaModelKind.Picture };
        var error = await Refused(() => Generator().GeneratePictureAsync(new PictureRequest { Prompt = "x", OutputPath = Out(), Model = other }));
        Assert.Contains("sd-turbo", error.Message, StringComparison.Ordinal);
        Assert.Contains(".safetensors", error.Message, StringComparison.Ordinal);
    }

    /// <summary>A route nothing is registered for is refused with the known routes.</summary>
    [Fact(DisplayName = "REQ-RAG-190 UnknownRouteIsRefused")]
    public void UnknownRouteIsRefused()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => MediaGeneratorFactory.CreateForModel("unknown-model", Options(), hub, HubAddress, () => true));
        Assert.Contains("MiniMax-H3", error.Message, StringComparison.Ordinal);
        Assert.Empty(hub.Requests);
    }

    /// <summary>An input the model does not take is refused with the input types it takes.</summary>
    /// <returns>A task.</returns>
    [Fact(DisplayName = "REQ-RAG-190 InputNotTakenIsRefused")]
    public async Task InputNotTakenIsRefused()
    {
        var video = await Refused(() => Engine("MiniMax-H3").GenerateAsync(new ClipFromTextInput { Prompt = "x", OutputPath = Out() }));
        Assert.Contains("TalkingClipInput and ClipFromPictureInput", video.Message, StringComparison.Ordinal);
        var picture = await Refused(() => Engine("sd-turbo").GenerateAsync(new ClipFromTextInput { Prompt = "x", OutputPath = Out() }));
        Assert.Contains("PictureFromTextInput", picture.Message, StringComparison.Ordinal);
    }

    /// <summary>More reference files than the engine allows are refused, and the message says how many it takes.</summary>
    /// <param name="pictures">How many pictures.</param>
    /// <param name="voices">How many voice samples.</param>
    /// <returns>A task.</returns>
    [Theory(DisplayName = "REQ-RAG-190 TooManyReferenceFilesAreRefused")]
    [InlineData(17, 0)]
    [InlineData(14, 3)]
    [InlineData(10, 0)]
    [InlineData(1, 4)]
    public async Task TooManyReferenceFilesAreRefused(int pictures, int voices)
    {
        var voice = Voice("v.wav", 2.5);
        var error = await Refused(() => Clip(Enumerable.Repeat(Picture(), pictures).ToArray(), Enumerable.Repeat(voice, voices).ToArray()));
        Assert.Contains("at most 9 pictures, at most three voice samples and 12 reference files together", error.Message, StringComparison.Ordinal);
    }

    /// <summary>A voice sample shorter than 2 or longer than 15 seconds is refused with the allowed length.</summary>
    /// <param name="seconds">The sample's length.</param>
    /// <returns>A task.</returns>
    [Theory(DisplayName = "REQ-RAG-190 VoiceOutsideTheAllowedLengthIsRefused")]
    [InlineData(1.9)]
    [InlineData(15.5)]
    [InlineData(40)]
    public async Task VoiceOutsideTheAllowedLengthIsRefused(double seconds)
    {
        var error = await Refused(() => Clip([Picture()], [Voice("v.wav", seconds)]));
        Assert.Contains("2 to 15 seconds", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Voice samples that are each allowed but longer than 15 seconds together are refused.</summary>
    /// <returns>A task.</returns>
    [Fact(DisplayName = "REQ-RAG-190 VoicesOverFifteenSecondsTogetherAreRefused")]
    public async Task VoicesOverFifteenSecondsTogetherAreRefused()
    {
        var error = await Refused(() => Clip([Picture()], [Voice("a.wav", 8), Voice("b.wav", 8)]));
        Assert.Contains("15 seconds together", error.Message, StringComparison.Ordinal);
    }

    /// <summary>A voice file that holds no sound is refused.</summary>
    /// <returns>A task.</returns>
    [Fact(DisplayName = "REQ-RAG-190 UnreadableVoiceIsRefused")]
    public async Task UnreadableVoiceIsRefused()
    {
        var error = await Refused(() => Clip([Picture()], [Picture()]));
        Assert.Contains("cannot be read as sound", error.Message, StringComparison.Ordinal);
    }

    /// <summary>A platform that is not Apple Silicon macOS is refused by both engines, through both ways in.</summary>
    /// <returns>A task.</returns>
    [Fact(DisplayName = "REQ-RAG-190 UnsupportedPlatformIsRefused")]
    public async Task UnsupportedPlatformIsRefused()
    {
        var generator = new MediaGenerator(Options(), hub, HubAddress, () => false);
        Func<Task>[] calls =
        [
            () => generator.GeneratePictureAsync(new PictureRequest { Prompt = "x", OutputPath = Out() }),
            () => generator.GenerateVideoAsync(new VideoRequest { Prompt = "x", Pictures = [Picture()], OutputPath = Out() }),
            () => MediaGeneratorFactory.CreateForModel("sd-turbo", Options(), hub, HubAddress, () => false)
                .GenerateAsync(new PictureFromTextInput { Prompt = "x", OutputPath = Out() }),
            () => MediaGeneratorFactory.CreateForModel("MiniMax-H3", Options(), hub, HubAddress, () => false)
                .GenerateAsync(new TalkingClipInput { Prompt = "x", OutputPath = Out(), Pictures = [Picture()] }),
        ];
        foreach (var call in calls)
        {
            var error = await Assert.ThrowsAsync<PlatformNotSupportedException>(call);
            Assert.Contains("macOS on Apple Silicon", error.Message, StringComparison.Ordinal);
        }

        Assert.Empty(hub.Requests);
    }

    private async Task<ArgumentException> Refused(Func<Task> call)
    {
        var error = await Assert.ThrowsAsync<ArgumentException>(call);
        Assert.Empty(hub.Requests);
        return error;
    }

    private Task Clip(string[] pictures, string[] voices) => Generator().GenerateVideoAsync(
        new VideoRequest { Prompt = "x", Pictures = pictures, Voices = voices, OutputPath = Out() });

    private MediaGeneratorOptions Options() => new() { ModelRoot = folder };

    private MediaGenerator Generator() => new(Options(), hub, HubAddress, () => true);

    private IMediaGenerator Engine(string route) => MediaGeneratorFactory.CreateForModel(route, Options(), hub, HubAddress, () => true);

    private string Out() => Path.Combine(folder, "out.bin");

    private string Voice(string name, double seconds) => TestAudio.WriteVoice(Path.Combine(folder, name), seconds);

    private string Picture()
    {
        var path = Path.Combine(folder, "p.png");
        if (!File.Exists(path))
        {
            File.WriteAllBytes(path, [0]);
        }

        return path;
    }
}
