using System.Globalization;
using System.Runtime.InteropServices;
using TechieRag.Media.Interop;

namespace TechieRag.Media.Engines;

/// <summary>Talking clips on the carried H3 engine (REQ-RAG-188); the frame grid and the low-memory choice are its own.</summary>
/// <remarks>
/// <para>The limits are the engine's (<c>native/h3/h3.c</c>): 9 pictures, 3 audio inputs and 12 references
/// (<c>h3_validate</c>); each voice at least 2 seconds (<c>h3_ffmpeg_read_audio_f32</c>, MIN_SAMPLES 64000 at
/// 32 kHz, on the voice path as well as the soundtrack path) and 15 seconds in all.</para>
/// <para>A clip from text alone needs the FL2VA transformer, which this model's file list does not fetch.</para>
/// </remarks>
internal sealed class H3VideoGenerator : IMediaGenerator
{
    internal const string KnownRepository = "MiniMaxAI/MiniMax-H3";

    private const int ErrorSize = 2048;
    private const int MaxPictures = 9;
    private const int MaxVoices = 3;
    private const int MaxReferences = 12;
    private const double MinVoiceSeconds = 2;
    private const double MaxVoiceSeconds = 15;
    private const double MaxSeconds = 15;
    private const int MinSteps = 2;

    private readonly MediaModel model;
    private readonly MediaGeneratorOptions options;
    private readonly HuggingFaceDownloader downloader;
    private readonly Func<bool> isAppleSilicon;

    internal H3VideoGenerator(MediaModel model, MediaGeneratorOptions options, HuggingFaceDownloader downloader, Func<bool>? isAppleSilicon)
    {
        this.model = model;
        this.options = options;
        this.downloader = downloader;
        this.isAppleSilicon = isAppleSilicon ?? NativeRun.IsAppleSilicon;
        Description = new MediaGeneratorDescription(
            model == MediaModel.MiniMaxH3Talking ? MediaGeneratorFactory.MiniMaxH3Route : model.Name,
            [typeof(TalkingClipInput), typeof(ClipFromPictureInput)],
            MediaOutputs.Video | MediaOutputs.Sound,
            new MediaLimits
            {
                SizeMultiple = 32,
                MinSteps = MinSteps,
                MaxSeconds = MaxSeconds,
                MaxPictures = MaxPictures,
                MaxVoices = MaxVoices,
                MaxReferences = MaxReferences,
                MinVoiceSeconds = MinVoiceSeconds,
                MaxVoiceSeconds = MaxVoiceSeconds,
                MaxVoiceSecondsTogether = MaxVoiceSeconds,
            },
            NativeRun.Platform,
            model.Folders.Select(f => new MediaModelFile(model.Repository, model.Revision, f)).ToList(),
            new MediaEngine("h3.c (antirez)", "0.1.0-dev, files of 2026-08-11, with TechieRag's two patches", "MIT"));
    }

    /// <inheritdoc/>
    public MediaGeneratorDescription Description { get; }

    /// <summary>Gets the number of frames for a length: 24 a second, on the engine's 5 + 17k grid, at most 362.</summary>
    internal static int FramesFor(double seconds)
    {
        var wanted = Math.Max(5, (int)Math.Round(seconds * 24));
        var remainder = (wanted - 5) % 17;
        var frames = remainder == 0 ? wanted : wanted + 17 - remainder;
        return Math.Min(frames, 362);
    }

    /// <inheritdoc/>
    public async Task<MediaResult> GenerateAsync(MediaInput input, IProgress<MediaProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var clip = input switch
        {
            TalkingClipInput talking => talking,
            ClipFromPictureInput picture => new TalkingClipInput
            {
                Prompt = picture.Prompt,
                OutputPath = picture.OutputPath,
                Seed = picture.Seed,
                Pictures = string.IsNullOrWhiteSpace(picture.Picture) ? [] : [picture.Picture],
                Width = picture.Width,
                Height = picture.Height,
                Seconds = picture.Seconds,
                Steps = picture.Steps,
                LowMemory = picture.LowMemory,
            },
            _ => throw new ArgumentException(
                $"{Description.Route} does not take {input.GetType().Name}; it takes {string.Join(" and ", Description.Inputs.Select(t => t.Name))}.",
                nameof(input)),
        };

        Check(model, clip, nameof(input));
        if (!isAppleSilicon())
        {
            throw new PlatformNotSupportedException($"The H3 video engine is supported on {NativeRun.Platform} only.");
        }

        var modelDirectory = model.GetDirectory(options.ModelRoot);
        await downloader.DownloadAsync(model, modelDirectory, progress, cancellationToken).ConfigureAwait(false);
        NativeEnvironment.PrepareH3();
        var output = NativeRun.PrepareOutput(clip.OutputPath);
        var frames = FramesFor(clip.Seconds);
        return await NativeRun.RunAsync(callback =>
        {
            var images = clip.Pictures.Select(p => Marshal.StringToCoTaskMemUTF8(Path.GetFullPath(p))).ToArray();
            var audios = clip.Voices.Select(v => Marshal.StringToCoTaskMemUTF8(Path.GetFullPath(v))).ToArray();
            try
            {
                var error = new byte[ErrorSize];
                var code = H3Native.Generate(modelDirectory, clip.Prompt, clip.Width, clip.Height, frames, clip.Steps,
                    unchecked((ulong)clip.Seed), output, images, images.Length, audios.Length == 0 ? [IntPtr.Zero] : audios,
                    audios.Length, clip.LowMemory ? 1 : 0, callback, error, error.Length);
                return (code, H3Native.ReadError(error));
            }
            finally
            {
                foreach (var pointer in images.Concat(audios))
                {
                    Marshal.FreeCoTaskMem(pointer);
                }
            }
        }, output, "video", progress, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Checks the model and the input before anything is downloaded.</summary>
    internal static void Check(MediaModel model, TalkingClipInput input, string parameter)
    {
        if (!model.Repository.Equals(KnownRepository, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                $"The H3 engine does not know the model {model.Name} ({model.Repository}); it runs {KnownRepository} (route {MediaGeneratorFactory.MiniMaxH3Route}).",
                parameter);
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(input.Prompt, parameter);
        ArgumentException.ThrowIfNullOrWhiteSpace(input.OutputPath, parameter);
        if (input.Pictures is null || input.Pictures.Count == 0)
        {
            throw new ArgumentException("A talking clip needs at least one reference picture.", parameter);
        }

        var voices = input.Voices ?? [];
        if (input.Pictures.Count > MaxPictures || voices.Count > MaxVoices || input.Pictures.Count + voices.Count > MaxReferences)
        {
            throw new ArgumentException(
                $"Too many reference files ({input.Pictures.Count} pictures, {voices.Count} voices): the H3 engine takes at most "
                + $"{MaxPictures} pictures, at most three voice samples and {MaxReferences} reference files together.",
                parameter);
        }

        if (input.Width <= 0 || input.Height <= 0 || input.Width % 32 != 0 || input.Height % 32 != 0)
        {
            throw new ArgumentException("Width and height must be positive multiples of 32.", parameter);
        }

        if (input.Seconds <= 0 || input.Seconds > MaxSeconds || input.Steps < MinSteps)
        {
            throw new ArgumentException("Seconds must be above 0 and at most 15, and steps at least 2.", parameter);
        }

        var missing = input.Pictures.Concat(voices).FirstOrDefault(f => !File.Exists(f));
        if (missing is not null)
        {
            throw new ArgumentException($"The file does not exist: {missing}", parameter);
        }

        CheckVoiceLengths(voices, parameter);
    }

    private static void CheckVoiceLengths(IReadOnlyList<string> voices, string parameter)
    {
        var allowed = $"each voice sample must be {MinVoiceSeconds} to {MaxVoiceSeconds} seconds, and {MaxVoiceSeconds} seconds together";
        var total = 0.0;
        foreach (var voice in voices)
        {
            var seconds = VoiceSample.Seconds(voice, MaxVoiceSeconds);
            if (seconds <= 0)
            {
                throw new ArgumentException($"The voice sample cannot be read as sound: {voice}; {allowed}.", parameter);
            }

            if (seconds < MinVoiceSeconds || seconds > MaxVoiceSeconds)
            {
                var length = seconds > MaxVoiceSeconds
                    ? $"is longer than {MaxVoiceSeconds} seconds"
                    : $"is {seconds.ToString("0.##", CultureInfo.InvariantCulture)} seconds long";
                throw new ArgumentException($"The voice sample {voice} {length}: {allowed}.", parameter);
            }

            total += seconds;
        }

        if (total > MaxVoiceSeconds)
        {
            throw new ArgumentException(
                $"The voice samples are {total.ToString("0.##", CultureInfo.InvariantCulture)} seconds together: {allowed}.", parameter);
        }
    }
}
