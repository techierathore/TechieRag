using System.Diagnostics;
using System.Runtime.InteropServices;
using TechieRag.Tests;
using Xunit;

namespace TechieRag.Media.Tests;

/// <summary>
/// REQ-RAG-180 and REQ-RAG-183 with the real models: a talking clip with sound, through the public call and through
/// the proof program. Each run is short (one second, few steps) and guarded by free memory.
/// </summary>
public sealed class LiveClipTests
{
    private const string Direction = "A smiling man looks at the camera and says hello in a bright living room.";

    /// <summary>
    /// <see cref="MediaGenerator.GenerateVideoAsync"/> with a picture and a voice sample writes an MP4 that holds a
    /// video stream and a sound stream, and reports progress.
    /// </summary>
    /// <returns>A task.</returns>
    [LiveClipRunFact(DisplayName = "REQ-RAG-180 TalkingClipIsWrittenWithSound")]
    public async Task TalkingClipIsWrittenWithSound()
    {
        var folder = NewFolder();
        var generator = new MediaGenerator();
        var picture = Path.Combine(folder, "person.png");
        await generator.GeneratePictureAsync(new PictureRequest { Prompt = "Portrait of a smiling man, front view, plain room", OutputPath = picture });
        var voice = Path.Combine(folder, "voice.wav");
        WriteTone(voice, seconds: 2.5);
        var stages = new List<string>();
        using var guard = MemoryGuard.StopBelow(25);

        var result = await generator.GenerateVideoAsync(
            new VideoRequest { Prompt = Direction, Pictures = [picture], Voices = [voice], OutputPath = Path.Combine(folder, "clip.mp4"), Seconds = 1, Steps = 4 },
            new Progress<MediaProgress>(p => stages.Add(p.Stage)),
            guard.Token);

        Assert.Equal(["audio", "video"], Streams(result.FilePath));
        Assert.NotEmpty(stages);
    }

    /// <summary>The proof program, run as a program, writes a real PNG picture and then a real MP4 clip with sound from it.</summary>
    [LiveClipRunFact(DisplayName = "REQ-RAG-183 ProofProgramWritesPictureAndClip")]
    public void ProofProgramWritesPictureAndClip()
    {
        var proof = ProofProgram();
        Assert.True(File.Exists(proof), $"The proof program is not built at {proof}: build samples/TechieRag.MediaProof first (bash .tfcore/utils/tf-build.sh build samples/TechieRag.MediaProof/TechieRag.MediaProof.csproj).");
        var folder = NewFolder();
        var picture = Path.Combine(folder, "picture.png");
        var clip = Path.Combine(folder, "clip.mp4");
        var direction = Path.Combine(folder, "direction.txt");
        var voice = Path.Combine(folder, "voice.wav");
        File.WriteAllText(direction, Direction);
        WriteTone(voice, seconds: 2.5);

        Run(proof, "picture", picture, "Portrait of a smiling man, front view, plain room");
        Assert.Equal("PNG", System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(picture), 1, 3));

        using var guard = MemoryGuard.StopBelow(25);
        Run(proof, guard.Token, "video", clip, "1", direction, picture, "--", voice);
        Assert.Equal(["audio", "video"], Streams(clip));
    }

    /// <summary>Writes a mono 16-bit WAV holding a 220 Hz tone, the stand-in for a voice sample (the engine wants 2 s or more).</summary>
    internal static void WriteTone(string path, double seconds)
    {
        const int Rate = 24000;
        var samples = (int)(Rate * seconds);
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write("RIFF"u8);
        writer.Write(36 + (samples * 2));
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(Rate);
        writer.Write(Rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(samples * 2);
        for (var i = 0; i < samples; i++)
        {
            writer.Write((short)(Math.Sin(2 * Math.PI * 220 * i / Rate) * 8000));
        }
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

    private static string NewFolder() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "techierag-clip-" + Guid.NewGuid().ToString("N"))).FullName;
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
