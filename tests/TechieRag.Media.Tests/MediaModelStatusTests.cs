using Xunit;

namespace TechieRag.Media.Tests;

/// <summary>
/// REQ-RAG-201 / BRD-291: <c>MediaGenerator.GetModelStatusAsync</c>, the file query options A and B of Decision 9
/// share. Against a stand-in Hugging Face, with files written straight into the model folder (no media weights are
/// downloaded): each required file's size, state and missing bytes, the total still to fetch, presence by size kept
/// apart from verified integrity, and only the metadata listing requested.
/// </summary>
public sealed class MediaModelStatusTests : IDisposable
{
    private static readonly Uri Hub = new("https://huggingface.co/");
    private static readonly MediaModel Model = new("status-test", MediaModelKind.TalkingVideo, "org/repo", "abc123",
        ["Ref2VA/", "FL2VA/text_encoder/", "FL2VA/model_index.json"]);

    private readonly string root = Path.Combine(Path.GetTempPath(), "trmedia-status-" + Guid.NewGuid().ToString("N"));
    private readonly Dictionary<string, byte[]> files = new()
    {
        ["FL2VA/text_encoder/model-1.safetensors"] = Bytes(3000, 1),
        ["Ref2VA/text_encoder/model-1.safetensors"] = Bytes(3000, 1),
        ["Ref2VA/transformer/model-1.safetensors"] = Bytes(5000, 2),
        ["Ref2VA/vae/model.safetensors"] = Bytes(2000, 6),
        ["FL2VA/model_index.json"] = Bytes(20, 3),
        ["FL2VA/transformer/model-1.safetensors"] = Bytes(4000, 4),
        ["README.md"] = Bytes(10, 5),
    };

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// A complete file reads present with nothing needed, a partial download reads partial with the bytes after its
    /// length, a missing file reads missing with its whole size; a file whose identical content is already present
    /// under another path costs nothing to fetch; only the selected folders count; and only the hub's file list was
    /// asked for, so no model file was downloaded.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-201 CompletePartialAndMissingFilesReported")]
    public async Task CompletePartialAndMissingFilesReported()
    {
        var (generator, hub) = NewGenerator();
        var directory = generator.GetModelDirectory(Model);
        Write(directory, "FL2VA/model_index.json", files["FL2VA/model_index.json"]);
        Write(directory, "FL2VA/text_encoder/model-1.safetensors", files["FL2VA/text_encoder/model-1.safetensors"]);
        Write(directory, "Ref2VA/transformer/model-1.safetensors.part", files["Ref2VA/transformer/model-1.safetensors"][..1200]);

        var status = await generator.GetModelStatusAsync(Model);

        Assert.Equal(directory, status.Directory);
        Assert.Equal(
            [
                ("FL2VA/text_encoder/model-1.safetensors", 3000L, MediaModelFileState.PresentBySize, 3000L, 0L),
                ("Ref2VA/text_encoder/model-1.safetensors", 3000L, MediaModelFileState.Missing, 0L, 3000L),
                ("Ref2VA/transformer/model-1.safetensors", 5000L, MediaModelFileState.Partial, 1200L, 3800L),
                ("Ref2VA/vae/model.safetensors", 2000L, MediaModelFileState.Missing, 0L, 2000L),
                ("FL2VA/model_index.json", 20L, MediaModelFileState.PresentBySize, 20L, 0L),
            ],
            status.Files.Select(f => (f.Path, f.SizeBytes, f.State, f.BytesOnDisk, f.BytesNeeded)).ToList());
        Assert.Equal(3000 + 3000 + 5000 + 2000 + 20, status.TotalBytes);
        Assert.Equal(3800 + 2000, status.RemainingBytes);
        Assert.False(status.IsCompleteBySize);
        Assert.All(hub.Requests, r => Assert.StartsWith("/api/models/org/repo/tree/abc123", r.Uri.AbsolutePath, StringComparison.Ordinal));
        Assert.DoesNotContain(hub.Requests, r => r.Uri.AbsolutePath.Contains("/resolve/", StringComparison.Ordinal));
    }

    /// <summary>
    /// With nothing in the folder every file reads missing, and the remaining bytes count the shared content once,
    /// as a download fetches it.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-201 EmptyFolderNeedsEachContentOnce")]
    public async Task EmptyFolderNeedsEachContentOnce()
    {
        var (generator, _) = NewGenerator();

        var status = await generator.GetModelStatusAsync(Model);

        Assert.All(status.Files, f => Assert.Equal(MediaModelFileState.Missing, f.State));
        Assert.Equal(3000 + 3000 + 5000 + 2000 + 20, status.TotalBytes);
        Assert.Equal(3000 + 5000 + 2000 + 20, status.RemainingBytes);
    }

    /// <summary>
    /// Presence is not integrity: a file of the listed size with different bytes still reads present, the model reads
    /// complete by size, and the published SHA-256 is reported for the caller rather than checked. The hub's file is
    /// never requested.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-201 PresenceIsNotVerifiedIntegrity")]
    public async Task PresenceIsNotVerifiedIntegrity()
    {
        var (generator, hub) = NewGenerator();
        var directory = generator.GetModelDirectory(Model);
        foreach (var (path, content) in files.Where(f => HuggingFaceDownloader.IsSelected(Model, f.Key)))
        {
            Write(directory, path, path == "Ref2VA/vae/model.safetensors" ? Bytes(content.Length, 99) : content);
        }

        var status = await generator.GetModelStatusAsync(Model);

        var tampered = Assert.Single(status.Files, f => f.Path == "Ref2VA/vae/model.safetensors");
        Assert.Equal((MediaModelFileState.PresentBySize, 0L), (tampered.State, tampered.BytesNeeded));
        Assert.Equal(ScriptedHub.Sha(files["Ref2VA/vae/model.safetensors"]), tampered.Sha256);
        Assert.True(status.IsCompleteBySize);
        Assert.Equal(0, status.RemainingBytes);
        Assert.DoesNotContain(hub.Requests, r => r.Uri.AbsolutePath.Contains("/resolve/", StringComparison.Ordinal));
    }

    /// <summary>
    /// Two paths share one content and only the second is present. A download fetches the group's first path, so the
    /// status names that path's whole size as still needed, and the remaining total equals the bytes the download that
    /// follows really fetches from the stand-in hub.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-201 SharedContentCountedAsDownloadFetches")]
    public async Task SharedContentCountedAsDownloadFetches()
    {
        var (generator, hub) = NewGenerator();
        var directory = generator.GetModelDirectory(Model);
        foreach (var (path, content) in files.Where(f => HuggingFaceDownloader.IsSelected(Model, f.Key) && f.Key != "FL2VA/text_encoder/model-1.safetensors"))
        {
            Write(directory, path, content);
        }

        var status = await generator.GetModelStatusAsync(Model);
        await generator.EnsureModelAsync(Model);

        Assert.Equal(3000, status.RemainingBytes);
        Assert.Equal(FetchedBytes(hub), status.RemainingBytes);
    }

    /// <summary>
    /// A partial file longer than the listed size is thrown away by a download, which starts that file again, so the
    /// status reads it partial with its whole size still needed, and the remaining total equals the bytes the download
    /// that follows really fetches.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-201 OverlongPartCountsWholeFile")]
    public async Task OverlongPartCountsWholeFile()
    {
        var (generator, hub) = NewGenerator();
        var directory = generator.GetModelDirectory(Model);
        foreach (var (path, content) in files.Where(f => HuggingFaceDownloader.IsSelected(Model, f.Key) && f.Key != "Ref2VA/vae/model.safetensors"))
        {
            Write(directory, path, content);
        }

        Write(directory, "Ref2VA/vae/model.safetensors.part", Bytes(2500, 6));

        var status = await generator.GetModelStatusAsync(Model);
        await generator.EnsureModelAsync(Model);

        var vae = Assert.Single(status.Files, f => f.Path == "Ref2VA/vae/model.safetensors");
        Assert.Equal((MediaModelFileState.Partial, 2000L), (vae.State, vae.BytesNeeded));
        Assert.Equal(2000, status.RemainingBytes);
        Assert.Equal(FetchedBytes(hub), status.RemainingBytes);
    }

    /// <summary>
    /// When the hub lists no file under the model's folders, the status has no files and never reads complete, as a
    /// download refuses such a model.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-201 EmptyListingNeverComplete")]
    public async Task EmptyListingNeverComplete()
    {
        var (generator, _) = NewGenerator();
        var nothing = new MediaModel("status-empty", MediaModelKind.TalkingVideo, "org/repo", "abc123", ["Missing/"]);

        var status = await generator.GetModelStatusAsync(nothing);

        Assert.Empty(status.Files);
        Assert.False(status.IsCompleteBySize);
        await Assert.ThrowsAsync<InvalidDataException>(() => generator.EnsureModelAsync(nothing));
    }

    private long FetchedBytes(ScriptedHub hub) => hub.Requests
        .Where(r => r.Uri.AbsolutePath.Contains("/resolve/", StringComparison.Ordinal))
        .Sum(r =>
        {
            var path = Uri.UnescapeDataString(r.Uri.AbsolutePath);
            var rest = path[(path.IndexOf("/resolve/", StringComparison.Ordinal) + "/resolve/".Length)..];
            return files[rest[(rest.IndexOf('/') + 1)..]].Length - (r.Range?.Ranges.First().From ?? 0);
        });

    private (MediaGenerator Generator, ScriptedHub Hub) NewGenerator()
    {
        var hub = new ScriptedHub(files);
        return (new MediaGenerator(new MediaGeneratorOptions { ModelRoot = root }, hub, Hub), hub);
    }

    private static void Write(string directory, string path, byte[] content)
    {
        var target = Path.Combine(directory, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllBytes(target, content);
    }

    private static byte[] Bytes(int length, byte seed) => Enumerable.Range(0, length).Select(i => (byte)((i * 31) + seed)).ToArray();
}
