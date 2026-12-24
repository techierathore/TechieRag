using Xunit;
namespace TechieRag.Media.Tests;

/// <summary>REQ-RAG-181: downloads from Hugging Face into the model folder, signed in, checked, resumable, shared files once.</summary>
public sealed class HuggingFaceDownloaderTests : IDisposable
{
    private static readonly Uri Hub = new("https://huggingface.co/");
    private static readonly MediaModel Model = new("m", MediaModelKind.TalkingVideo, "org/repo", "abc123",
        ["Ref2VA/", "FL2VA/text_encoder/", "FL2VA/model_index.json"]);

    private readonly string folder = Path.Combine(Path.GetTempPath(), "trmedia-" + Guid.NewGuid().ToString("N"));
    private readonly Dictionary<string, byte[]> files = new()
    {
        ["FL2VA/text_encoder/model-1.safetensors"] = Bytes(3000, 1),
        ["Ref2VA/text_encoder/model-1.safetensors"] = Bytes(3000, 1),
        ["Ref2VA/transformer/model-1.safetensors"] = Bytes(5000, 2),
        ["FL2VA/model_index.json"] = Bytes(20, 3),
        ["FL2VA/transformer/model-1.safetensors"] = Bytes(4000, 4),
        ["README.md"] = Bytes(10, 5),
    };

    /// <summary>Creates the scratch folder.</summary>
    public HuggingFaceDownloaderTests()
    {
        Directory.CreateDirectory(folder);
    }

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(folder, recursive: true);

    /// <summary>Only the selected folders download; a file shared by two folders is fetched once and linked to the other path.</summary>
    [Fact(DisplayName = "REQ-RAG-181 SelectedFilesLandAndSharedFileIsFetchedOnce")]
    public async Task SelectedFilesLandAndSharedFileIsFetchedOnce()
    {
        var hub = new ScriptedHub(files);
        var downloader = new HuggingFaceDownloader(hub, Hub, null, 2);
        await downloader.DownloadAsync(Model, folder, null, CancellationToken.None);

        Assert.Equal(files["Ref2VA/transformer/model-1.safetensors"], File.ReadAllBytes(Path.Combine(folder, "Ref2VA", "transformer", "model-1.safetensors")));
        Assert.Equal(files["FL2VA/text_encoder/model-1.safetensors"], File.ReadAllBytes(Path.Combine(folder, "Ref2VA", "text_encoder", "model-1.safetensors")));
        Assert.True(File.Exists(Path.Combine(folder, "FL2VA", "model_index.json")));
        Assert.False(File.Exists(Path.Combine(folder, "FL2VA", "transformer", "model-1.safetensors")));
        Assert.False(File.Exists(Path.Combine(folder, "README.md")));
        Assert.Single(hub.Requests, r => r.Uri.AbsolutePath.EndsWith("text_encoder/model-1.safetensors", StringComparison.Ordinal));
        Assert.Contains(hub.Requests, r => r.Uri.AbsolutePath == "/org/repo/resolve/abc123/Ref2VA/transformer/model-1.safetensors");
    }

    /// <summary>A second call downloads nothing: only the listing is asked for.</summary>
    [Fact(DisplayName = "REQ-RAG-181 SecondCallDownloadsNothing")]
    public async Task SecondCallDownloadsNothing()
    {
        var hub = new ScriptedHub(files);
        var downloader = new HuggingFaceDownloader(hub, Hub, null, 2);
        await downloader.DownloadAsync(Model, folder, null, CancellationToken.None);
        hub.Requests.Clear();
        await downloader.DownloadAsync(Model, folder, null, CancellationToken.None);
        Assert.All(hub.Requests, r => Assert.Contains("/api/models/", r.Uri.AbsolutePath, StringComparison.Ordinal));
    }

    /// <summary>The token signs every request to the hub, and progress ends at the full byte count.</summary>
    [Fact(DisplayName = "REQ-RAG-181 TokenSignsHubRequestsAndProgressCompletes")]
    public async Task TokenSignsHubRequestsAndProgressCompletes()
    {
        var hub = new ScriptedHub(files);
        var reports = new List<MediaProgress>();
        var downloader = new HuggingFaceDownloader(hub, Hub, " hf_secret ", 1);
        await downloader.DownloadAsync(Model, folder, new SyncProgress(reports), CancellationToken.None);
        Assert.All(hub.Requests, r => Assert.Equal("Bearer hf_secret", r.Authorization));
        Assert.Equal(3000 + 5000 + 20, reports[^1].Total);
        Assert.Equal(reports[^1].Total, reports[^1].Completed);
        Assert.All(reports, r => Assert.Equal("download", r.Stage));
    }

    /// <summary>Without a token, no request carries an Authorization header.</summary>
    [Fact(DisplayName = "REQ-RAG-181 NoTokenSendsNoAuthorization")]
    public async Task NoTokenSendsNoAuthorization()
    {
        var hub = new ScriptedHub(files);
        await new HuggingFaceDownloader(hub, Hub, null, 1).DownloadAsync(Model, folder, null, CancellationToken.None);
        Assert.All(hub.Requests, r => Assert.Null(r.Authorization));
    }

    /// <summary>A partial file resumes with a Range request from its length, and the result is whole.</summary>
    [Fact(DisplayName = "REQ-RAG-181 PartialFileResumes")]
    public async Task PartialFileResumes()
    {
        var target = Path.Combine(folder, "Ref2VA", "transformer", "model-1.safetensors");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllBytes(target + ".part", files["Ref2VA/transformer/model-1.safetensors"][..1234]);
        var hub = new ScriptedHub(files);
        await new HuggingFaceDownloader(hub, Hub, null, 1).DownloadAsync(Model, folder, null, CancellationToken.None);
        Assert.Contains(hub.Requests, r => r.Range?.Ranges.First().From == 1234);
        Assert.Equal(files["Ref2VA/transformer/model-1.safetensors"], File.ReadAllBytes(target));
        Assert.False(File.Exists(target + ".part"));
    }

    /// <summary>A file whose SHA-256 does not match is removed and the download fails, naming the file.</summary>
    [Fact(DisplayName = "REQ-RAG-181 WrongHashIsRefused")]
    public async Task WrongHashIsRefused()
    {
        var hub = new ScriptedHub(files) { CorruptPath = "Ref2VA/transformer/model-1.safetensors" };
        var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
            new HuggingFaceDownloader(hub, Hub, null, 1).DownloadAsync(Model, folder, null, CancellationToken.None));
        Assert.Contains("Ref2VA/transformer/model-1.safetensors", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(folder, "Ref2VA", "transformer", "model-1.safetensors")));
    }

    /// <summary>A folder entry selects everything under it; a file entry selects only that file.</summary>
    [Fact(DisplayName = "REQ-RAG-181 SelectionFollowsFolderList")]
    public void SelectionFollowsFolderList()
    {
        Assert.True(HuggingFaceDownloader.IsSelected(Model, "Ref2VA/transformer/x.safetensors"));
        Assert.True(HuggingFaceDownloader.IsSelected(Model, "FL2VA/model_index.json"));
        Assert.False(HuggingFaceDownloader.IsSelected(Model, "FL2VA/transformer/x.safetensors"));
        Assert.False(HuggingFaceDownloader.IsSelected(Model, "Ref2VAX/y"));
        Assert.True(HuggingFaceDownloader.IsSelected(MediaModel.MiniMaxH3Talking, "FL2VA/video_vae/source/model.safetensors"));
        Assert.False(HuggingFaceDownloader.IsSelected(MediaModel.MiniMaxH3Talking, "FL2VA/transformer/model-00001-of-00014.safetensors"));
    }

    private static byte[] Bytes(int length, byte seed) => Enumerable.Range(0, length).Select(i => (byte)((i * 31) + seed)).ToArray();

    private sealed class SyncProgress(List<MediaProgress> reports) : IProgress<MediaProgress>
    {
        public void Report(MediaProgress value)
        {
            lock (reports)
            {
                reports.Add(value);
            }
        }
    }
}
