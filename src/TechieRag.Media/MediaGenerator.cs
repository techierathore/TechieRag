using TechieRag.Media.Engines;

namespace TechieRag.Media;

/// <summary>
/// Makes pictures and talking video inside the app: one call each, a file back, progress on the way. The model's
/// files download from Hugging Face the first time, into TechieRag's model folder.
/// </summary>
/// <remarks>
/// <para><b>Engines.</b> Pictures run on stable-diffusion.cpp and video on the MiniMax H3 engine (antirez/h3.c).
/// Both are C and C++ sources carried in this package and built with it into native libraries loaded in this
/// process; no other program is started, except FFmpeg, which reads the voice samples and writes the H3 MP4.</para>
/// <para><b>One implementation each.</b> The calls here pass the work to the generators of
/// <see cref="MediaGeneratorFactory"/> (REQ-RAG-189).</para>
/// <para><b>One at a time.</b> Generations in one process run one after another: each engine takes the GPU and
/// most of the memory it can.</para>
/// <para><b>Platforms.</b> Video needs macOS on Apple Silicon (Metal), in a macOS app or a Mac Catalyst app
/// (REQ-RAG-202). Pictures are built for macOS here; the
/// sources also build elsewhere, which this version does not package.</para>
/// </remarks>
public sealed class MediaGenerator
{
    private readonly MediaGeneratorOptions options;
    private readonly HuggingFaceDownloader downloader;
    private readonly Func<bool>? isAppleSilicon;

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
    /// <param name="isAppleSilicon">The platform answer, or <see langword="null"/> to ask this machine.</param>
    internal MediaGenerator(MediaGeneratorOptions? options, HttpMessageHandler? handler, Uri? hubAddress, Func<bool>? isAppleSilicon = null)
    {
        this.options = options ?? new MediaGeneratorOptions();
        this.isAppleSilicon = isAppleSilicon;
        downloader = new HuggingFaceDownloader(handler, hubAddress, this.options.HuggingFaceToken, this.options.ParallelDownloads);
    }

    /// <summary>Gets the number of frames the H3 engine makes for a length: 24 a second, on its 5 + 17k grid.</summary>
    /// <param name="seconds">The length wanted.</param>
    /// <returns>The frame count, between 5 and 362.</returns>
    public static int FramesFor(double seconds) => H3VideoGenerator.FramesFor(seconds);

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

    /// <summary>
    /// REQ-RAG-201 / BRD-291: tells what a model still needs before <see cref="EnsureModelAsync"/> runs: each required
    /// file with its size, whether it is present, partly downloaded or missing, the bytes it still needs, and the total
    /// a download would still fetch. Only Hugging Face's file list is requested; no model file is downloaded.
    /// </summary>
    /// <param name="model">The model.</param>
    /// <param name="cancellationToken">Cancels the listing.</param>
    /// <returns>The model's file status. Present means present at the listed size, not verified: SHA-256 is checked
    /// by <see cref="EnsureModelAsync"/> when a file downloads.</returns>
    /// <exception cref="HttpRequestException">Hugging Face refused the listing (a gated model needs a token).</exception>
    public Task<MediaModelStatus> GetModelStatusAsync(MediaModel model, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        return downloader.GetStatusAsync(model, GetModelDirectory(model), cancellationToken);
    }

    /// <summary>Makes one picture from a line of text and writes it as PNG.</summary>
    /// <param name="request">What to make.</param>
    /// <param name="progress">Receives download and sampling reports; may be <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the download, or the generation at the engine's next step.</param>
    /// <returns>The file and how long the picture took.</returns>
    /// <exception cref="ArgumentException">The request is not valid.</exception>
    /// <exception cref="PlatformNotSupportedException">This is not macOS on Apple Silicon.</exception>
    /// <exception cref="MediaGenerationException">The engine failed, or its library was not built.</exception>
    /// <exception cref="OperationCanceledException">The generation was cancelled.</exception>
    public async Task<MediaResult> GeneratePictureAsync(PictureRequest request, IProgress<MediaProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ValidatePicture(request);
        var generator = MediaGeneratorFactory.CreateForEngine(request.Model, options, downloader, isAppleSilicon);
        return await generator.GenerateAsync(ToInput(request), progress, cancellationToken).ConfigureAwait(false);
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
        var generator = MediaGeneratorFactory.CreateForEngine(request.Model, options, downloader, isAppleSilicon);
        return await generator.GenerateAsync(ToInput(request), progress, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Checks a picture request before anything is downloaded.</summary>
    /// <param name="request">The request.</param>
    /// <exception cref="ArgumentException">The request is not valid.</exception>
    internal static void ValidatePicture(PictureRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Model.Kind != MediaModelKind.Picture)
        {
            throw new ArgumentException($"{request.Model.Name} does not make pictures.", nameof(request));
        }

        StableDiffusionPictureGenerator.Check(request.Model, ToInput(request), nameof(request));
    }

    /// <summary>Checks a video request before anything is downloaded.</summary>
    /// <param name="request">The request.</param>
    /// <exception cref="ArgumentException">The request is not valid or a file it names is missing.</exception>
    internal static void ValidateVideo(VideoRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Model.Kind != MediaModelKind.TalkingVideo)
        {
            throw new ArgumentException($"{request.Model.Name} does not make video.", nameof(request));
        }

        H3VideoGenerator.Check(request.Model, ToInput(request), nameof(request));
    }

    private static PictureFromTextInput ToInput(PictureRequest request) => new()
    {
        Prompt = request.Prompt,
        OutputPath = request.OutputPath,
        Width = request.Width,
        Height = request.Height,
        Steps = request.Steps,
        GuidanceScale = request.GuidanceScale,
        Seed = request.Seed,
    };

    private static TalkingClipInput ToInput(VideoRequest request) => new()
    {
        Prompt = request.Prompt,
        OutputPath = request.OutputPath,
        Pictures = request.Pictures,
        Voices = request.Voices,
        Width = request.Width,
        Height = request.Height,
        Seconds = request.Seconds,
        Steps = request.Steps,
        Seed = request.Seed,
        LowMemory = request.LowMemory,
    };
}
