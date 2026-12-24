namespace TechieRag.Media;

/// <summary>One file of a Hugging Face repository, as the tree listing gives it.</summary>
/// <param name="Path">The repository path.</param>
/// <param name="Size">The size in bytes.</param>
/// <param name="Sha256">The SHA-256 of a large (LFS) file, else <see langword="null"/>.</param>
/// <param name="Oid">The content id: the SHA-256 for a large file, else the git blob id.</param>
internal sealed record HuggingFaceFile(string Path, long Size, string? Sha256, string Oid);
