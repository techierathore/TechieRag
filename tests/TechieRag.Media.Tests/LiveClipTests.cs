using System.Diagnostics;
using System.Runtime.InteropServices;
using TechieRag.Tests;
using Xunit;

namespace TechieRag.Media.Tests;

/// <summary>
/// REQ-RAG-180 and REQ-RAG-183 with the real models: the talking scene of 24 December, with its pictures and its real
/// voice sample, through the public call and through the proof program. A clip passes only when the clip check hears
/// the asked words with their times and finds no sound that was not asked for; a sound stream alone proves nothing.
/// </summary>
public sealed class LiveClipTests
{
    /// <summary>
    /// <see cref="MediaGenerator.GenerateVideoAsync"/> with the scene's pictures and voice sample writes an MP4 with
    /// picture and sound, reports progress, and speaks the asked line.
    /// </summary>
    /// <returns>A task.</returns>
    [LiveClipRunFact(DisplayName = "REQ-RAG-180 TalkingClipSpeaksTheAskedLine")]
    public async Task TalkingClipSpeaksTheAskedLine()
    {
        var scene = ClipScene.Read();
        AssertModelOnDisk(MediaModel.MiniMaxH3Talking);
        using var speech = await ClipScene.OpenSpeechAsync();
        var folder = TestFolder.New("media-factory");
        var generator = new MediaGenerator(new MediaGeneratorOptions(), new NoDownloadHandler(), null);
        var stages = new List<string>();
        using var guard = MemoryGuard.StopBelow(25);

        var result = await generator.GenerateVideoAsync(
            new VideoRequest
            {
                Prompt = scene.Direction,
                Pictures = [scene.Picture1, scene.Picture2],
                Voices = [scene.Voice],
                OutputPath = Path.Combine(folder, "clip.mp4"),
                Seconds = scene.Seconds,
            },
            new Progress<MediaProgress>(p => stages.Add(p.Stage)),
            guard.Token);

        Assert.Equal(["audio", "video"], Streams(result.FilePath));
        Assert.NotEmpty(stages);
        await AssertSpokenAsync(speech, result.FilePath, scene);
    }

    /// <summary>The proof program, run as a program, writes a real PNG picture and then the talking clip, which speaks the asked line.</summary>
    /// <returns>A task.</returns>
    [LiveClipRunFact(DisplayName = "REQ-RAG-183 ProofProgramClipSpeaksTheAskedLine")]
    public async Task ProofProgramClipSpeaksTheAskedLine()
    {
        var proof = ProofProgram();
        Assert.True(File.Exists(proof), $"The proof program is not built at {proof}: build samples/TechieRag.MediaProof first (bash .tfcore/utils/tf-build.sh build samples/TechieRag.MediaProof/TechieRag.MediaProof.csproj).");
        var scene = ClipScene.Read();
        AssertModelOnDisk(MediaModel.SdTurbo);
        AssertModelOnDisk(MediaModel.MiniMaxH3Talking);
        using var speech = await ClipScene.OpenSpeechAsync();
        var folder = TestFolder.New("media-factory");
        var picture = Path.Combine(folder, "picture.png");
        var clip = Path.Combine(folder, "clip.mp4");
        var direction = Path.Combine(folder, "direction.txt");
        File.WriteAllText(direction, scene.Direction);

        Run(proof, "picture", picture, "Portrait of a smiling man, front view, plain room");
        Assert.Equal("PNG", System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(picture), 1, 3));

        using var guard = MemoryGuard.StopBelow(25);
        var seconds = scene.Seconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Run(proof, guard.Token, "video", clip, seconds, direction, scene.Picture1, scene.Picture2, "--", scene.Voice);
        Assert.Equal(["audio", "video"], Streams(clip));
        await AssertSpokenAsync(speech, clip, scene);
    }

    private static void AssertModelOnDisk(MediaModel model)
    {
        var missing = ModelFiles.Missing(model);
        Assert.True(missing.Count == 0, $"Required model files are missing and nothing is downloaded: {string.Join(", ", missing)}");
    }

    private static async Task AssertSpokenAsync(SpeechCheckServiceSpeechToText speech, string clip, ClipScene scene)
    {
        var check = await ClipChecker.CheckAsync(speech, clip, scene.Line, scene.Language);
        Assert.True(check.Verdict == ClipVerdict.Pass, check.Table());
    }

    /// <summary>Lists an MP4's stream kinds with ffprobe, sorted.</summary>
    private static List<string> Streams(string path)
    {
        var output = Exec("ffprobe", CancellationToken.None, "-v", "error", "-show_entries", "stream=codec_type", "-of", "csv=p=0", path);
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().Order().ToList();
    }

    private static void Run(string proof, params string[] arguments) => Run(proof, CancellationToken.None, arguments);

    private static void Run(string proof, CancellationToken stop, params string[] arguments) =>
        Exec(DotnetHost(), stop, [proof, .. arguments]);

    private static string Exec(string program, CancellationToken stop, params string[] arguments)
    {
        var start = new ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        using var kill = stop.Register(() => process.Kill(entireProcessTree: true));
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.False(stop.IsCancellationRequested, "Stopped: free memory fell under 25 percent.");
        Assert.True(process.ExitCode == 0, $"{Path.GetFileName(program)} exited {process.ExitCode}: {error.Result}{output}");
        return output;
    }

    /// <summary>The proof program's build output, beside this test project's in either build layout.</summary>
    private static string ProofProgram()
    {
        var here = AppContext.BaseDirectory;
        var artifacts = here.Replace($"{Path.DirectorySeparatorChar}TechieRag.Media.Tests{Path.DirectorySeparatorChar}", $"{Path.DirectorySeparatorChar}TechieRag.MediaProof{Path.DirectorySeparatorChar}", StringComparison.Ordinal);
        var classic = here.Replace($"tests{Path.DirectorySeparatorChar}TechieRag.Media.Tests", $"samples{Path.DirectorySeparatorChar}TechieRag.MediaProof", StringComparison.Ordinal);
        return new[] { artifacts, classic }.Select(f => Path.Combine(f, "TechieRag.MediaProof.dll")).FirstOrDefault(File.Exists)
            ?? Path.Combine(artifacts, "TechieRag.MediaProof.dll");
    }

    private static string DotnetHost()
    {
        var root = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));
        var host = Path.Combine(root, "dotnet");
        return File.Exists(host) ? host : "dotnet";
    }
}

/// <summary>
/// Runs a real talking-clip test only when it is switched on (<c>Live:TechieRagLiveClipRun</c> = 1 in
/// tests/verify/testsettings.Local.json), on Apple Silicon macOS with both models on disk, and with more than half
/// of the memory free (owner's rule, 24 Dec 2026). A clip takes minutes, so the everyday suite skips it.
/// </summary>
public sealed class LiveClipRunFactAttribute : FactAttribute
{
    /// <summary>The test setting that switches the real clip tests on.</summary>
    public const string OptInKey = "Live:TechieRagLiveClipRun";

    /// <summary>Sets <see cref="FactAttribute.Skip"/> when the clip run is off or cannot run here.</summary>
    public LiveClipRunFactAttribute()
    {
        if (!TestSettings.IsOn(OptInKey))
        {
            Skip = $"A real talking clip takes minutes; set {OptInKey} to 1 in tests/verify/testsettings.Local.json to run it.";
        }
        else if (new LiveVideoModelFactAttribute().Skip is { } video)
        {
            Skip = video;
        }
        else if (new LivePictureFactAttribute().Skip is { } picture)
        {
            Skip = picture;
        }
        else if (ClipScene.SkipReason() is { } scene)
        {
            Skip = scene;
        }
        else if (MemoryGuard.FreePercent() is var free and <= 50)
        {
            Skip = $"Only {free}% of memory is free; a real clip runs only above 50%.";
        }
    }
}

/// <summary>Reads macOS's free-memory figure and stops a run when it falls too low.</summary>
internal sealed class MemoryGuard : IDisposable
{
    private readonly CancellationTokenSource source = new();
    private readonly Timer timer;

    private MemoryGuard(int percent) =>
        timer = new Timer(_ =>
        {
            if (FreePercent() < percent)
            {
                source.Cancel();
            }
        }, null, TimeSpan.Zero, TimeSpan.FromSeconds(5));

    /// <summary>Gets the token that is cancelled when free memory falls under the limit.</summary>
    public CancellationToken Token => source.Token;

    /// <summary>Starts watching free memory every five seconds.</summary>
    /// <param name="percent">The free percentage under which the run is stopped.</param>
    /// <returns>The guard; dispose it when the run ends.</returns>
    public static MemoryGuard StopBelow(int percent) => new(percent);

    /// <summary>Gets the system-wide free memory percentage that <c>memory_pressure</c> prints; 0 when it cannot be read, so an unknown figure never lets a run start.</summary>
    /// <returns>The percentage.</returns>
    public static int FreePercent()
    {
        var start = new ProcessStartInfo("memory_pressure") { RedirectStandardOutput = true, UseShellExecute = false };
        using var process = Process.Start(start)!;
        var line = process.StandardOutput.ReadToEnd().Split('\n').FirstOrDefault(l => l.Contains("free percentage", StringComparison.Ordinal));
        process.WaitForExit();
        return line is not null && int.TryParse(line.Split(':')[1].Trim().TrimEnd('%'), out var value) ? value : 0;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        timer.Dispose();
        source.Dispose();
    }
}
