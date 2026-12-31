namespace TechieRag.Media;

/// <summary>
/// REQ-RAG-201 / BRD-291: what a media model still needs on this machine, from Hugging Face's file list and the model
/// folder alone, before anything downloads (Decision 9: options A and B share this query).
/// </summary>
/// <remarks>
/// <para><b>Presence is not integrity.</b> A file counts as <see cref="MediaModelFileState.PresentBySize"/> when it is
/// in the model folder at the size Hugging Face lists. Its content is not read or hashed by this query, so a file of the
/// right size with other bytes still reads as present. The SHA-256 check happens where it always has: in
/// <see cref="MediaGenerator.EnsureModelAsync"/>, as each file downloads (BRD-237, unchanged).</para>
/// <para><b>Remaining bytes.</b> <see cref="RemainingBytes"/> is what a download would still fetch: files with the
/// same content are fetched once, through the first of their paths, and linked to the others; that content costs
/// nothing only when its first path is present. A partial file resumes from its length, and one longer than the listed
/// size counts in full, because a download discards it and starts again.</para>
/// </remarks>
public sealed class MediaModelStatus
{
    /// <summary>Creates a status.</summary>
    /// <param name="model">The model asked about.</param>
    /// <param name="directory">The model's folder under the model root.</param>
    /// <param name="files">Each file the model needs, in Hugging Face's order.</param>
    /// <param name="remainingBytes">What a download would still fetch.</param>
    public MediaModelStatus(MediaModel model, string directory, IReadOnlyList<MediaModelFileStatus> files, long remainingBytes)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(files);
        Model = model;
        Directory = directory;
        Files = files;
        RemainingBytes = remainingBytes;
    }

    /// <summary>Gets the model asked about.</summary>
    public MediaModel Model { get; }

    /// <summary>Gets the model's folder under the model root.</summary>
    public string Directory { get; }

    /// <summary>Gets each file the model needs: its path, size, state and the bytes it still needs.</summary>
    public IReadOnlyList<MediaModelFileStatus> Files { get; }

    /// <summary>Gets the size of every file the model needs, added up.</summary>
    public long TotalBytes => Files.Sum(f => f.SizeBytes);

    /// <summary>Gets what a download would still fetch, in bytes (each distinct content once; partial files resume).</summary>
    public long RemainingBytes { get; }

    /// <summary>Gets whether every file is present at its listed size; never when the file list is empty, which a
    /// download refuses. Not a verified integrity check.</summary>
    public bool IsCompleteBySize => Files.Count > 0 && Files.All(f => f.State == MediaModelFileState.PresentBySize);
}

/// <summary>REQ-RAG-201 / BRD-291: one file a media model needs, as the model folder holds it now.</summary>
/// <param name="Path">The file's path in the repository (and under the model folder), with forward slashes.</param>
/// <param name="SizeBytes">Its size as Hugging Face lists it.</param>
/// <param name="State">Whether it is missing, partly downloaded or present at that size.</param>
/// <param name="BytesOnDisk">The bytes a download would keep: the file's length, or the partial download's; 0 for a partial download longer than <paramref name="SizeBytes"/>, which a download discards.</param>
/// <param name="BytesNeeded">The bytes this file still lacks: <paramref name="SizeBytes"/> minus <paramref name="BytesOnDisk"/>.</param>
/// <param name="Sha256">The SHA-256 Hugging Face publishes for it (large files), or <see langword="null"/> for a small file it lists only by git id; not checked by this query.</param>
public sealed record MediaModelFileStatus(string Path, long SizeBytes, MediaModelFileState State, long BytesOnDisk, long BytesNeeded, string? Sha256);

/// <summary>REQ-RAG-201 / BRD-291: a media model file's state in the model folder. None of them means verified.</summary>
public enum MediaModelFileState
{
    /// <summary>Not in the folder, and no partial download.</summary>
    Missing,

    /// <summary>A partial download (<c>.part</c>) is in the folder; a download resumes from its length, or starts
    /// again when it is longer than the listed size.</summary>
    Partial,

    /// <summary>In the folder at the size Hugging Face lists; its content has not been hashed by this query.</summary>
    PresentBySize,
}
