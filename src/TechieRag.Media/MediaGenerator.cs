using System.Diagnostics;
using System.Runtime.InteropServices;
using TechieRag.Media.Interop;

namespace TechieRag.Media;

/// <summary>
/// Makes pictures and talking video inside the app: one call each, a file back, progress on the way. The model's
/// files download from Hugging Face the first time, into TechieRag's model folder.
/// </summary>
/// <remarks>
/// <para><b>Engines.</b> Pictures run on stable-diffusion.cpp and video on the MiniMax H3 engine (antirez/h3.c).
/// Both are C and C++ sources carried in this package and built with it into native libraries loaded in this
/// process; no other program is started, except FFmpeg, which the H3 engine writes the MP4 through.</para>
/// <para><b>One at a time.</b> Generations in one process run one after another: each engine takes the GPU and
/// most of the memory it can.</para>
/// <para><b>Platforms.</b> Video needs macOS on Apple Silicon (Metal). Pictures are built for macOS here; the
/// sources also build elsewhere, which this version does not package.</para>
/// </remarks>
public sealed class MediaGenerator
{
    private const int ErrorSize = 2048;
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

    private readonly MediaGeneratorOptions options;
    private readonly HuggingFaceDownloader downloader;

    /// <summary>Creates a generator.</summary>
    /// <param name="options">The settings; <see langword="null"/> uses the defaults.</param>
    public MediaGenerator(MediaGeneratorOptions? options = null)
        : this(options, null, null)
    {
    }

    /// <summary>Creates a generator that downloads through a given handler and hub address (tests).</summary>
    /// <param name="options">The settings.</param>
    /// <param name="handler">The HTTP handler, or <see langword="null"/> for the guarded one.</param>
    /// <param name="hubAddress">The hub's address, or <see langword="null"/> for huggingface.co.</param>
    internal MediaGenerator(MediaGeneratorOptions? options, HttpMessageHandler? handler, Uri? hubAddress)
    {
        this.options = options ?? new MediaGeneratorOptions();
        downloader = new HuggingFaceDownloader(handler, hubAddress, this.options.HuggingFaceToken, this.options.ParallelDownloads);
    }

    /// <summary>Gets the number of frames the H3 engine makes for a length: 24 a second, on its 5 + 17k grid.</summary>
    /// <param name="seconds">The length wanted.</param>
    /// <returns>The frame count, between 5 and 362.</returns>
    public static int FramesFor(double seconds)
    {
        var wanted = Math.Max(5, (int)Math.Round(seconds * 24));
        var remainder = (wanted - 5) % 17;
        var frames = remainder == 0 ? wanted : wanted + 17 - remainder;
        return Math.Min(frames, 362);
    }

    /// <summary>Gets the folder a model's files land in under this generator's model root.</summary>
    /// <param name="model">The model.</param>
    /// <returns>The absolute folder.</returns>
    public string GetModelDirectory(MediaModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return model.GetDirectory(options.ModelRoot);
    }

    /// <summary>Downloads whatever files of a model are missing; does nothing when all are in place.</summary>
    /// <param name="model">The model.</param>
    /// <param name="progress">Receives <c>download</c> reports in bytes; may be <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels; partial files are kept and resumed next time.</param>
    /// <returns>A task that completes when the model is ready.</returns>
    /// <exception cref="HttpRequestException">Hugging Face refused a request (a gated model needs a token).</exception>
    /// <exception cref="InvalidDataException">A file arrived with the wrong size or SHA-256.</exception>
    public Task EnsureModelAsync(MediaModel model, IProgress<MediaProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        return downloader.DownloadAsync(model, GetModelDirectory(model), progress, cancellationToken);
    }

    /// <summary>Makes one picture from a line of text and writes it as PNG.</summary>
    /// <param name="request">What to make.</param>
    /// <param name="progress">Receives download and sampling reports; may be <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the download, or the wait before the engine starts.</param>
    /// <returns>The file and how long the picture took.</returns>
    /// <exception cref="ArgumentException">The request is not valid.</exception>
    /// <exception cref="MediaGenerationException">The engine failed, or its library was not built.</exception>
    public async Task<MediaResult> GeneratePictureAsync(PictureRequest request, IProgress<MediaProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ValidatePicture(request);
        await EnsureModelAsync(request.Model, progress, cancellationToken).ConfigureAwait(false);
        var modelPath = Path.Combine(GetModelDirectory(request.Model), request.Model.Folders[0]);
        var output = PrepareOutput(request.OutputPath);
        return await RunAsync(callback =>
        {
            var error = new byte[ErrorSize];
            var code = SdNative.TextToImage(modelPath, request.Prompt, request.Width, request.Height, request.Steps,
                request.GuidanceScale, request.Seed, output, callback, error, error.Length);
            return (code, H3Native.ReadError(error));
        }, output, "picture", progress, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Makes one talking clip with sound from a direction, reference pictures and voice samples.</summary>
    /// <param name="request">What to make.</param>
    /// <param name="progress">Receives download and engine reports; may be <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the download or the generation (at the engine's next step).</param>
    /// <returns>The MP4 and how long the clip took.</returns>
    /// <exception cref="ArgumentException">The request is not valid or a file it names is missing.</exception>
    /// <exception cref="PlatformNotSupportedException">This is not macOS on Apple Silicon.</exception>
    /// <exception cref="MediaGenerationException">The engine failed.</exception>
    /// <exception cref="OperationCanceledException">The generation was cancelled.</exception>
    public async Task<MediaResult> GenerateVideoAsync(VideoRequest request, IProgress<MediaProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ValidateVideo(request);
        if (!OperatingSystem.IsMacOS() || RuntimeInformation.ProcessArchitecture != Architecture.Arm64)
        {
            throw new PlatformNotSupportedException("The H3 video engine needs macOS on Apple Silicon (Metal).");
        }

        await EnsureModelAsync(request.Model, progress, cancellationToken).ConfigureAwait(false);
        NativeEnvironment.PrepareH3();
        var modelDirectory = GetModelDirectory(request.Model);
        var output = PrepareOutput(request.OutputPath);
        var frames = FramesFor(request.Seconds);
        return await RunAsync(callback =>
        {
            var images = request.Pictures.Select(p => Marshal.StringToCoTaskMemUTF8(Path.GetFullPath(p))).ToArray();
            var audios = request.Voices.Select(v => Marshal.StringToCoTaskMemUTF8(Path.GetFullPath(v))).ToArray();
            try
            {
                var error = new byte[ErrorSize];
                var code = H3Native.Generate(modelDirectory, request.Prompt, request.Width, request.Height, frames, request.Steps,
                    unchecked((ulong)request.Seed), output, images, images.Length, audios.Length == 0 ? [IntPtr.Zero] : audios,
                    audios.Length, request.LowMemory ? 1 : 0, callback, error, error.Length);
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

    /// <summary>Checks a picture request before anything is downloaded.</summary>
    /// <param name="request">The request.</param>
    /// <exception cref="ArgumentException">The request is not valid.</exception>
    internal static void ValidatePicture(PictureRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Prompt);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.OutputPath);
        if (request.Model.Kind != MediaModelKind.Picture)
        {
            throw new ArgumentException($"{request.Model.Name} does not make pictures.", nameof(request));
        }

        if (request.Width <= 0 || request.Height <= 0 || request.Width % 64 != 0 || request.Height % 64 != 0)
        {
            throw new ArgumentException("Width and height must be positive multiples of 64.", nameof(request));
        }

        if (request.Steps < 1)
        {
            throw new ArgumentException("Steps must be at least 1.", nameof(request));
        }
    }

    /// <summary>Checks a video request before anything is downloaded.</summary>
    /// <param name="request">The request.</param>
    /// <exception cref="ArgumentException">The request is not valid or a file it names is missing.</exception>
    internal static void ValidateVideo(VideoRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Prompt);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.OutputPath);
        if (request.Model.Kind != MediaModelKind.TalkingVideo)
        {
            throw new ArgumentException($"{request.Model.Name} does not make video.", nameof(request));
        }

        if (request.Pictures is null || request.Pictures.Count == 0)
        {
            throw new ArgumentException("A talking clip needs at least one reference picture.", nameof(request));
        }

        if (request.Voices.Count > 3)
        {
            throw new ArgumentException("At most three voice samples are accepted.", nameof(request));
        }

        if (request.Width <= 0 || request.Height <= 0 || request.Width % 32 != 0 || request.Height % 32 != 0)
        {
            throw new ArgumentException("Width and height must be positive multiples of 32.", nameof(request));
        }

        if (request.Seconds <= 0 || request.Seconds > 15 || request.Steps < 2)
        {
            throw new ArgumentException("Seconds must be above 0 and at most 15, and steps at least 2.", nameof(request));
        }

        var missing = request.Pictures.Concat(request.Voices).FirstOrDefault(f => !File.Exists(f));
        if (missing is not null)
        {
            throw new ArgumentException($"The file does not exist: {missing}", nameof(request));
        }
    }

    private static string PrepareOutput(string outputPath)
    {
        var output = Path.GetFullPath(outputPath);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        return output;
    }

    private static async Task<MediaResult> RunAsync(
        Func<NativeProgress, (int Code, string Error)> run,
        string output,
        string what,
        IProgress<MediaProgress>? progress,
        CancellationToken cancellationToken)
    {
        await OneAtATime.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            NativeProgress callback = (phase, completed, total) =>
            {
                progress?.Report(new MediaProgress(Marshal.PtrToStringUTF8(phase) ?? string.Empty, completed, total));
                return cancellationToken.IsCancellationRequested ? 1 : 0;
            };
            var watch = Stopwatch.StartNew();
            (int Code, string Error) result;
            try
            {
                result = await Task.Factory.StartNew(() => run(callback), cancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default)
                    .ConfigureAwait(false);
            }
            catch (DllNotFoundException exception)
            {
                throw new MediaGenerationException($"The native {what} library is not built for this platform: {exception.Message}", exception);
            }
            finally
            {
                GC.KeepAlive(callback);
            }

            watch.Stop();
            cancellationToken.ThrowIfCancellationRequested();
            if (result.Code != 0 || !File.Exists(output))
            {
                throw new MediaGenerationException($"The {what} engine failed ({result.Code}): {result.Error}");
            }

            return new MediaResult(output, watch.Elapsed);
        }
        finally
        {
            OneAtATime.Release();
        }
    }
}
