using System.Reflection;
using Xunit;

namespace TechieRag.Media.Tests;

/// <summary>REQ-RAG-185 to REQ-RAG-188: one interface, one input type per kind of work, the factory and the two engines.</summary>
public sealed class MediaGeneratorFactoryTests
{
    private static readonly Uri Hub = new("https://huggingface.co/");
    private readonly string folder = TestFolder.New("media-factory");

    /// <summary>
    /// Each built-in generator describes itself: route, input types, outputs, limits, platform, files with their source
    /// and revision, and engine.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-185 GeneratorsDescribeThemselves")]
    public void GeneratorsDescribeThemselves()
    {
        var picture = MediaGeneratorFactory.CreateForModel("sd-turbo").Description;
        Assert.Equal("sd-turbo", picture.Route);
        Assert.Equal([typeof(PictureFromTextInput)], picture.Inputs);
        Assert.Equal(MediaOutputs.Picture, picture.Outputs);
        Assert.Equal(64, picture.Limits.SizeMultiple);
        Assert.Contains("Apple Silicon", picture.Platform, StringComparison.Ordinal);
        Assert.Equal(new MediaModelFile("stabilityai/sd-turbo", MediaModel.SdTurbo.Revision, "sd_turbo.safetensors"), Assert.Single(picture.Files));
        Assert.Equal("stable-diffusion.cpp", picture.Engine.Name);
        Assert.Equal("MIT", picture.Engine.License);

        var video = MediaGeneratorFactory.CreateForModel("MiniMax-H3").Description;
        Assert.Equal("MiniMax-H3", video.Route);
        Assert.Equal([typeof(TalkingClipInput), typeof(ClipFromPictureInput)], video.Inputs);
        Assert.Equal(MediaOutputs.Video | MediaOutputs.Sound, video.Outputs);
        Assert.Equal((9, 3, 12), (video.Limits.MaxPictures, video.Limits.MaxVoices, video.Limits.MaxReferences));
        Assert.Equal((2d, 15d, 15d), (video.Limits.MinVoiceSeconds, video.Limits.MaxVoiceSeconds, video.Limits.MaxVoiceSecondsTogether));
        Assert.Equal(MediaModel.MiniMaxH3Talking.Folders, video.Files.Select(f => f.Path));
        Assert.All(video.Files, f => Assert.Equal(("MiniMaxAI/MiniMax-H3", MediaModel.MiniMaxH3Talking.Revision), (f.Repository, f.Revision)));
        Assert.StartsWith("h3.c", video.Engine.Name, StringComparison.Ordinal);
    }

    /// <summary>
    /// The H3 generator takes a talking clip and a clip from a picture: both pass its checks and reach the hub and the
    /// engine, which here finds only a scripted file and says so.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(DisplayName = "REQ-RAG-186 VideoGeneratorTakesTalkingAndPictureClips")]
    public async Task VideoGeneratorTakesTalkingAndPictureClips()
    {
        var picture = Touch("p.png");
        var voice = TestAudio.WriteVoice(Path.Combine(folder, "v.wav"), 2.5);
        MediaInput[] inputs =
        [
            new TalkingClipInput { Prompt = "x", OutputPath = Path.Combine(folder, "a.mp4"), Pictures = [picture], Voices = [voice] },
            new ClipFromPictureInput { Prompt = "x", OutputPath = Path.Combine(folder, "b.mp4"), Picture = picture },
        ];
        foreach (var input in inputs)
        {
            var hub = new ScriptedHub(new Dictionary<string, byte[]> { ["Ref2VA/a.safetensors"] = [1] });
            // Each input gets its own model folder: a folder whose files are already in place sends nothing (REQ-RAG-203).
            var root = Path.Combine(folder, input.GetType().Name);
            var generator = MediaGeneratorFactory.CreateForModel("MiniMax-H3", new MediaGeneratorOptions { ModelRoot = root }, hub, Hub, () => true);
            await Assert.ThrowsAsync<MediaGenerationException>(() => generator.GenerateAsync(input));
            Assert.NotEmpty(hub.Requests);
        }
    }

    /// <summary>
    /// No on-disk model makes a clip from text alone, so the built-in generators refuse it, naming what they take; a
    /// generator an app registers takes it through the same call.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(DisplayName = "REQ-RAG-186 ClipFromTextIsTakenByARegisteredGenerator")]
    public async Task ClipFromTextIsTakenByARegisteredGenerator()
    {
        var input = new ClipFromTextInput { Prompt = "a boat at sea", OutputPath = Path.Combine(folder, "boat.mp4") };
        var refused = await Assert.ThrowsAsync<ArgumentException>(() => MediaGeneratorFactory.CreateForModel("MiniMax-H3").GenerateAsync(input));
        Assert.Contains("TalkingClipInput", refused.Message, StringComparison.Ordinal);

        MediaGeneratorFactory.Register("test-clip-from-text", _ => new RecordingGenerator("test-clip-from-text", typeof(ClipFromTextInput)));
        var result = await MediaGeneratorFactory.CreateForModel("test-clip-from-text").GenerateAsync(input);
        Assert.Equal(input.OutputPath, result.FilePath);
    }

    /// <summary>
    /// A fifth kind of input that exists in this test alone runs through a generator this test registers, and
    /// <see cref="IMediaGenerator"/> still has exactly the members it had: a new kind adds a type and changes nothing.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(DisplayName = "REQ-RAG-186 AFifthKindAddsATypeAndChangesNothing")]
    public async Task AFifthKindAddsATypeAndChangesNothing()
    {
        MediaGeneratorFactory.Register("test-first-last", _ => new RecordingGenerator("test-first-last", typeof(FirstAndLastFrameInput)));
        var input = new FirstAndLastFrameInput { Prompt = "x", OutputPath = Path.Combine(folder, "c.mp4"), FirstFrame = "a.png", LastFrame = "b.png" };
        var generator = MediaGeneratorFactory.CreateForModel("test-first-last");

        var result = await generator.GenerateAsync(input);

        Assert.Equal(input.OutputPath, result.FilePath);
        var members = typeof(IMediaGenerator).GetMembers()
            .Select(m => m is MethodInfo method
                ? $"{method.ReturnType} {method.Name}({string.Join(", ", method.GetParameters().Select(p => p.ParameterType.ToString()))})"
                : $"{((PropertyInfo)m).PropertyType} {m.Name}")
            .Order(StringComparer.Ordinal)
            .ToList();
        Assert.Equal(
            new[]
            {
                "System.Threading.Tasks.Task`1[TechieRag.Media.MediaResult] GenerateAsync(TechieRag.Media.MediaInput, System.IProgress`1[TechieRag.Media.MediaProgress], System.Threading.CancellationToken)",
                "TechieRag.Media.MediaGeneratorDescription Description",
                "TechieRag.Media.MediaGeneratorDescription get_Description()",
            },
            members);
    }

    /// <summary>The factory returns an app's own generator for its route, in any letter case.</summary>
    [Fact(DisplayName = "REQ-RAG-187 RegisteredGeneratorIsReturnedForItsRoute")]
    public void RegisteredGeneratorIsReturnedForItsRoute()
    {
        var own = new RecordingGenerator("test-own-route", typeof(PictureFromTextInput));
        MediaGeneratorFactory.Register("test-own-route", _ => own);
        Assert.Same(own, MediaGeneratorFactory.CreateForModel("TEST-OWN-ROUTE"));
        Assert.Contains("test-own-route", MediaGeneratorFactory.Routes);
    }

    /// <summary>An unknown route is refused and the message lists the known ones; a built-in route cannot be taken over.</summary>
    [Fact(DisplayName = "REQ-RAG-187 UnknownRouteListsTheKnownOnes")]
    public void UnknownRouteListsTheKnownOnes()
    {
        var error = Assert.Throws<InvalidOperationException>(() => MediaGeneratorFactory.CreateForModel("wan-2"));
        Assert.Contains("sd-turbo, MiniMax-H3", error.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => MediaGeneratorFactory.Register("Sd-Turbo", _ => null!));
    }

    /// <summary>Each of the two implementations refuses the other's input and checks its own limits.</summary>
    /// <returns>A task.</returns>
    [Fact(DisplayName = "REQ-RAG-188 EachEngineChecksItsOwnInput")]
    public async Task EachEngineChecksItsOwnInput()
    {
        var picture = MediaGeneratorFactory.CreateForModel("sd-turbo");
        var video = MediaGeneratorFactory.CreateForModel("MiniMax-H3");
        var output = Path.Combine(folder, "o");

        var offGrid = await Assert.ThrowsAsync<ArgumentException>(
            () => picture.GenerateAsync(new PictureFromTextInput { Prompt = "x", OutputPath = output, Width = 480 }));
        Assert.Contains("64", offGrid.Message, StringComparison.Ordinal);
        var clipToPicture = await Assert.ThrowsAsync<ArgumentException>(
            () => picture.GenerateAsync(new TalkingClipInput { Prompt = "x", OutputPath = output, Pictures = [] }));
        Assert.Contains(nameof(PictureFromTextInput), clipToPicture.Message, StringComparison.Ordinal);

        var videoGrid = await Assert.ThrowsAsync<ArgumentException>(
            () => video.GenerateAsync(new TalkingClipInput { Prompt = "x", OutputPath = output, Pictures = [Touch("p.png")], Width = 500 }));
        Assert.Contains("32", videoGrid.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<ArgumentException>(() => video.GenerateAsync(new PictureFromTextInput { Prompt = "x", OutputPath = output }));
    }

    private string Touch(string name)
    {
        var path = Path.Combine(folder, name);
        File.WriteAllBytes(path, [0]);
        return path;
    }

    /// <summary>A kind of work this test alone knows.</summary>
    private sealed class FirstAndLastFrameInput : MediaInput
    {
        public required string FirstFrame { get; init; }

        public required string LastFrame { get; init; }
    }

    /// <summary>A generator an app registers: it takes one input type and says which file it would make.</summary>
    private sealed class RecordingGenerator(string route, Type takes) : IMediaGenerator
    {
        public MediaGeneratorDescription Description { get; } =
            new(route, [takes], MediaOutputs.Video, new MediaLimits(), "any", [], new MediaEngine("test", "1", "MIT"));

        public Task<MediaResult> GenerateAsync(MediaInput input, IProgress<MediaProgress>? progress = null, CancellationToken cancellationToken = default) =>
            takes.IsInstanceOfType(input)
                ? Task.FromResult(new MediaResult(input.OutputPath, TimeSpan.Zero))
                : throw new ArgumentException($"{route} takes {takes.Name}.", nameof(input));
    }
}
