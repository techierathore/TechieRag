namespace TechieRag.Media;

/// <summary>One entry of a model's file list: where it comes from and at which revision.</summary>
/// <param name="Repository">The Hugging Face repository.</param>
/// <param name="Revision">The commit the files are pinned to.</param>
/// <param name="Path">A file path in the repository, or a folder path ending in a slash for every file under it.</param>
public sealed record MediaModelFile(string Repository, string Revision, string Path);
