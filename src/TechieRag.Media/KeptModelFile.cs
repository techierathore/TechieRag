namespace TechieRag.Media;

/// <summary>One file of a model's kept file list (REQ-RAG-203): its repository path and size.</summary>
/// <param name="Path">The repository path.</param>
/// <param name="Size">The size in bytes.</param>
internal sealed record KeptModelFile(string Path, long Size);
