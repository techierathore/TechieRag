using System.Collections.Concurrent;
using TechieRag.Media.Engines;

namespace TechieRag.Media;

/// <summary>
/// Creates the media generator a route names, in the style of
/// <see cref="TechieRag.ImageGeneration.ImageGenerationProviderFactory"/> (REQ-RAG-187).
/// </summary>
/// <remarks>
/// Built-in routes: <c>sd-turbo</c> (pictures, stable-diffusion.cpp) and <c>MiniMax-H3</c> (talking clips, H3).
/// Routes are matched without regard to letter case.
/// </remarks>
/// <example>
/// <code>
/// var pictures = MediaGeneratorFactory.CreateForModel("sd-turbo");
/// var result = await pictures.GenerateAsync(new PictureFromTextInput { Prompt = "a lighthouse", OutputPath = "a.png" });
/// </code>
/// </example>
public static class MediaGeneratorFactory
{
    /// <summary>The route of SD-Turbo.</summary>
    public const string SdTurboRoute = "sd-turbo";

    /// <summary>The route of MiniMax H3.</summary>
    public const string MiniMaxH3Route = "MiniMax-H3";

    private static readonly ConcurrentDictionary<string, Func<MediaGeneratorOptions, IMediaGenerator>> Registered =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the known routes: the built-in ones, then the ones the app registered.</summary>
    public static IReadOnlyList<string> Routes => [SdTurboRoute, MiniMaxH3Route, .. Registered.Keys.Order(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Creates the generator a route names.</summary>
    /// <param name="route">A known route, see <see cref="Routes"/>.</param>
    /// <param name="options">The settings; <see langword="null"/> uses the defaults.</param>
    /// <returns>The generator.</returns>
    /// <exception cref="ArgumentException">The route is empty.</exception>
    /// <exception cref="InvalidOperationException">The route is not known; the message lists the known ones.</exception>
    public static IMediaGenerator CreateForModel(string route, MediaGeneratorOptions? options = null) =>
        CreateForModel(route, options, null, null, null);

    /// <summary>Adds an app's own generator under a route; registering the same route again replaces it.</summary>
    /// <param name="route">The route.</param>
    /// <param name="create">Makes the generator from the settings.</param>
    /// <exception cref="ArgumentException">The route is empty.</exception>
    /// <exception cref="InvalidOperationException">The route is a built-in one.</exception>
    public static void Register(string route, Func<MediaGeneratorOptions, IMediaGenerator> create)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(route);
        ArgumentNullException.ThrowIfNull(create);
        var name = route.Trim();
        if (IsBuiltIn(name))
        {
            throw new InvalidOperationException($"'{name}' is a built-in route; register your generator under another name.");
        }

        Registered[name] = create;
    }

    /// <summary>Creates a generator that downloads through a given handler, hub address and platform answer (tests).</summary>
    internal static IMediaGenerator CreateForModel(
        string route, MediaGeneratorOptions? options, HttpMessageHandler? handler, Uri? hubAddress, Func<bool>? isAppleSilicon)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(route);
        var name = route.Trim();
        var settings = options ?? new MediaGeneratorOptions();
        if (IsBuiltIn(name))
        {
            var model = name.Equals(SdTurboRoute, StringComparison.OrdinalIgnoreCase) ? MediaModel.SdTurbo : MediaModel.MiniMaxH3Talking;
            var downloader = new HuggingFaceDownloader(handler, hubAddress, settings.HuggingFaceToken, settings.ParallelDownloads);
            return CreateForEngine(model, settings, downloader, isAppleSilicon);
        }

        return Registered.TryGetValue(name, out var create)
            ? create(settings)
            : throw new InvalidOperationException($"'{name}' names no media generator; the known routes are {string.Join(", ", Routes)}.");
    }

    /// <summary>Creates the built-in implementation that runs a model: the engine is chosen by what the model makes.</summary>
    internal static IMediaGenerator CreateForEngine(
        MediaModel model, MediaGeneratorOptions options, HuggingFaceDownloader downloader, Func<bool>? isAppleSilicon) =>
        model.Kind == MediaModelKind.Picture
            ? new StableDiffusionPictureGenerator(model, options, downloader, isAppleSilicon)
            : new H3VideoGenerator(model, options, downloader, isAppleSilicon);

    private static bool IsBuiltIn(string route) =>
        route.Equals(SdTurboRoute, StringComparison.OrdinalIgnoreCase) || route.Equals(MiniMaxH3Route, StringComparison.OrdinalIgnoreCase);
}
