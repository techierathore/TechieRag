using TechieRag.Media.Interop;

namespace TechieRag.Media.Engines;

/// <summary>Pictures from text on the carried stable-diffusion.cpp (REQ-RAG-188).</summary>
internal sealed class StableDiffusionPictureGenerator : IMediaGenerator
{
    private const int ErrorSize = 2048;
    private static readonly string[] ModelFileExtensions = [".safetensors", ".ckpt", ".gguf", ".sft"];

    private readonly MediaModel model;
    private readonly MediaGeneratorOptions options;
    private readonly HuggingFaceDownloader downloader;
    private readonly Func<bool> isAppleSilicon;

    internal StableDiffusionPictureGenerator(MediaModel model, MediaGeneratorOptions options, HuggingFaceDownloader downloader, Func<bool>? isAppleSilicon)
    {
        this.model = model;
        this.options = options;
        this.downloader = downloader;
        this.isAppleSilicon = isAppleSilicon ?? NativeRun.IsAppleSilicon;
        Description = new MediaGeneratorDescription(
            model == MediaModel.SdTurbo ? MediaGeneratorFactory.SdTurboRoute : model.Name,
            [typeof(PictureFromTextInput)],
            MediaOutputs.Picture,
            new MediaLimits { SizeMultiple = 64, MinSteps = 1 },
            NativeRun.Platform,
            model.Folders.Select(f => new MediaModelFile(model.Repository, model.Revision, f)).ToList(),
            new MediaEngine("stable-diffusion.cpp", "master-1292-3375dd8 (ggml a40bdf15)", "MIT"));
    }

    /// <inheritdoc/>
    public MediaGeneratorDescription Description { get; }

    /// <inheritdoc/>
    public async Task<MediaResult> GenerateAsync(MediaInput input, IProgress<MediaProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input is not PictureFromTextInput picture)
        {
            throw new ArgumentException(
                $"{Description.Route} does not take {input.GetType().Name}; it takes {nameof(PictureFromTextInput)}.", nameof(input));
        }

        Check(model, picture, nameof(input));
        if (!isAppleSilicon())
        {
            throw new PlatformNotSupportedException($"The stable-diffusion.cpp picture engine is supported on {NativeRun.Platform} only.");
        }

        var directory = model.GetDirectory(options.ModelRoot);
        await downloader.DownloadAsync(model, directory, progress, cancellationToken).ConfigureAwait(false);
        var modelPath = Path.Combine(directory, model.Folders[0]);
        var output = NativeRun.PrepareOutput(picture.OutputPath);
        return await NativeRun.RunAsync(callback =>
        {
            var error = new byte[ErrorSize];
            var code = SdNative.TextToImage(modelPath, picture.Prompt, picture.Width, picture.Height, picture.Steps,
                picture.GuidanceScale, picture.Seed, output, callback, error, error.Length);
            return (code, H3Native.ReadError(error));
        }, output, "picture", progress, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Checks the model and the input before anything is downloaded.</summary>
    internal static void Check(MediaModel model, PictureFromTextInput input, string parameter)
    {
        if (model.Folders.Count == 0 || !ModelFileExtensions.Any(e => model.Folders[0].EndsWith(e, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException(
                $"The picture engine does not know the model {model.Name}: stable-diffusion.cpp reads one model file "
                + $"({string.Join(", ", ModelFileExtensions)}) named first in its folders; the built-in picture model is sd-turbo.", parameter);
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(input.Prompt, parameter);
        ArgumentException.ThrowIfNullOrWhiteSpace(input.OutputPath, parameter);
        if (input.Width <= 0 || input.Height <= 0 || input.Width % 64 != 0 || input.Height % 64 != 0)
        {
            throw new ArgumentException("Width and height must be positive multiples of 64.", parameter);
        }

        if (input.Steps < 1)
        {
            throw new ArgumentException("Steps must be at least 1.", parameter);
        }
    }
}
