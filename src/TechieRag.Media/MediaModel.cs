namespace TechieRag.Media;

/// <summary>
/// A media model: where its files live on Hugging Face, which of them are needed, and the folder they land in.
/// </summary>
/// <param name="Name">The folder name under the model root, e.g. <c>sd-turbo</c>.</param>
/// <param name="Kind">What the model makes.</param>
/// <param name="Repository">The Hugging Face repository, e.g. <c>stabilityai/sd-turbo</c>.</param>
/// <param name="Revision">The commit the files are pinned to.</param>
/// <param name="Folders">
/// The repository paths to fetch: a file path, or a folder path ending in a slash for every file under it.
/// </param>
public sealed record MediaModel(string Name, MediaModelKind Kind, string Repository, string Revision, IReadOnlyList<string> Folders)
{
    /// <summary>
    /// SD-Turbo by Stability AI: one 5.2 GB file, a 512 x 512 picture in one to four steps, under 8 GB of memory.
    /// </summary>
    public static MediaModel SdTurbo { get; } = new(
        "sd-turbo",
        MediaModelKind.Picture,
        "stabilityai/sd-turbo",
        "b261bac6fd2cf515557d5d0707481eafa0485ec2",
        ["sd_turbo.safetensors"]);

    /// <summary>
    /// MiniMax H3, the talking-video form: the Ref2VA checkpoint (pictures and voice samples as references)
    /// plus the encoders and decoders it shares with FL2VA. About 144 GB; the FL2VA transformer is not fetched.
    /// </summary>
    /// <remarks>
    /// Files that are byte-identical between the FL2VA and Ref2VA folders are downloaded once and hard-linked,
    /// because the H3 engine reads the shared encoders from the FL2VA folder.
    /// </remarks>
    public static MediaModel MiniMaxH3Talking { get; } = new(
        "MiniMax-H3",
        MediaModelKind.TalkingVideo,
        "MiniMaxAI/MiniMax-H3",
        "12253298adb81e36757eabebb81d2ba1c0cc70cc",
        [
            "Ref2VA/",
            "FL2VA/tokenizer/",
            "FL2VA/text_encoder/",
            "FL2VA/video_vae/",
            "FL2VA/audio_vae/",
            "FL2VA/processor/",
            "FL2VA/model_index.json",
        ]);

    /// <summary>Gets the folder the model's files land in, under the TechieRag model root.</summary>
    /// <param name="modelRoot">The model root; <see langword="null"/> uses <see cref="TechieRag.Models.ModelRoot.Current"/>.</param>
    /// <returns>The absolute folder.</returns>
    public string GetDirectory(string? modelRoot = null) =>
        Path.Combine(modelRoot ?? TechieRag.Models.ModelRoot.Current, "media", Name);
}
