using System.Text.Json.Nodes;
using Xunit;

namespace TechieRag.Media.Tests;

/// <summary>
/// REQ-RAG-203 (TrStudio TR-RAG-013): a model whose files are all in place is used as it is, with nothing sent out; the hub
/// is asked only when a file is missing.
/// </summary>
public sealed class ModelInPlaceTests : IDisposable
{
    private static readonly Uri Hub = new("https://huggingface.co/");
    private static readonly MediaModel Model = new("m", MediaModelKind.TalkingVideo, "org/repo", "abc123",
        ["Ref2VA/", "FL2VA/model_index.json"]);

    private readonly string folder = TestFolder.New("media-in-place");
    private readonly Dictionary<string, byte[]> files = new()
    {
        ["Ref2VA/transformer/model-1.safetensors"] = Bytes(5000, 2),
        ["Ref2VA/text_encoder/model-1.safetensors"] = Bytes(3000, 1),
        ["FL2VA/model_index.json"] = Bytes(20, 3),
    };

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(folder, recursive: true);

    /// <summary>
    /// After one download, the next run with no network at all finds every file in place and sends nothing; before the
    /// repair it asked huggingface.co for the file list first and failed when the network was off.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-203 FilesInPlaceSendNothing")]
    public async Task FilesInPlaceSendNothing()
    {
        await new HuggingFaceDownloader(new ScriptedHub(files), Hub, null, 2).DownloadAsync(Model, folder, null, CancellationToken.None);

        var offline = new OfflineHub();
        var reports = new List<MediaProgress>();
        await new HuggingFaceDownloader(offline, Hub, "hf_secret", 2).DownloadAsync(Model, folder, new ListProgress(reports), CancellationToken.None);

        Assert.Empty(offline.Requests);
        Assert.Equal(0, reports[^1].Total);
    }

    /// <summary>
    /// SD-Turbo placed in its folder by any earlier version (no file list of TechieRag's own beside it) is used with nothing
    /// sent: the file is checked against the list this version carries for the pinned revision. The file is sparse, so it
    /// takes no disk space.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-203 EarlierDownloadSendsNothing")]
    public async Task EarlierDownloadSendsNothing()
    {
        var directory = Path.Combine(folder, "sd-turbo");
        Directory.CreateDirectory(directory);
        await using (var stream = File.Create(Path.Combine(directory, "sd_turbo.safetensors")))
        {
            stream.SetLength(5_214_561_328);
        }

        var offline = new OfflineHub();
        await new HuggingFaceDownloader(offline, Hub, null, 1).DownloadAsync(MediaModel.SdTurbo, directory, null, CancellationToken.None);

        Assert.Empty(offline.Requests);
    }

    /// <summary>A missing file still asks the hub, and is fetched again; with no network that is an error, as before.</summary>
    [Fact(DisplayName = "REQ-RAG-203 MissingFileAsksTheHub")]
    public async Task MissingFileAsksTheHub()
    {
        await new HuggingFaceDownloader(new ScriptedHub(files), Hub, null, 2).DownloadAsync(Model, folder, null, CancellationToken.None);
        var lost = Path.Combine(folder, "Ref2VA", "transformer", "model-1.safetensors");
        File.Delete(lost);

        var offline = new OfflineHub();
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            new HuggingFaceDownloader(offline, Hub, null, 1).DownloadAsync(Model, folder, null, CancellationToken.None));
        Assert.Contains(offline.Requests, r => r.AbsolutePath.Contains("/tree/", StringComparison.Ordinal));

        var hub = new ScriptedHub(files);
        await new HuggingFaceDownloader(hub, Hub, null, 1).DownloadAsync(Model, folder, null, CancellationToken.None);
        Assert.Equal(files["Ref2VA/transformer/model-1.safetensors"], File.ReadAllBytes(lost));
    }

    /// <summary>A file of the wrong size, or a model asked at another revision, is not taken as in place: the hub is asked.</summary>
    [Fact(DisplayName = "REQ-RAG-203 ChangedFileOrRevisionAsksTheHub")]
    public async Task ChangedFileOrRevisionAsksTheHub()
    {
        await new HuggingFaceDownloader(new ScriptedHub(files), Hub, null, 2).DownloadAsync(Model, folder, null, CancellationToken.None);

        var otherRevision = new OfflineHub();
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            new HuggingFaceDownloader(otherRevision, Hub, null, 1).DownloadAsync(Model with { Revision = "def456" }, folder, null, CancellationToken.None));
        Assert.NotEmpty(otherRevision.Requests);

        File.WriteAllBytes(Path.Combine(folder, "FL2VA", "model_index.json"), Bytes(19, 3));
        var resized = new OfflineHub();
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            new HuggingFaceDownloader(resized, Hub, null, 1).DownloadAsync(Model, folder, null, CancellationToken.None));
        Assert.NotEmpty(resized.Requests);
    }

    /// <summary>
    /// A saved list that was cut short, or had one entry replaced by another or doubled, hides a missing file: it is not
    /// trusted, so the hub is asked. Before the repair the shortened list made the model look complete and nothing was sent.
    /// </summary>
    /// <param name="change">How the saved list is changed: removed, replaced or doubled.</param>
    [Theory(DisplayName = "REQ-RAG-203 IncompleteListAsksTheHub")]
    [InlineData("removed")]
    [InlineData("replaced")]
    [InlineData("doubled")]
    public async Task IncompleteListAsksTheHub(string change)
    {
        await new HuggingFaceDownloader(new ScriptedHub(files), Hub, null, 2).DownloadAsync(Model, folder, null, CancellationToken.None);
        const string lost = "Ref2VA/transformer/model-1.safetensors";
        File.Delete(Path.Combine(folder, lost.Replace('/', Path.DirectorySeparatorChar)));
        var listPath = Path.Combine(folder, HuggingFaceDownloader.KeptListFileName);
        var list = JsonNode.Parse(File.ReadAllText(listPath))!.AsObject();
        var entries = list["files"]!.AsArray();
        var index = entries.Select(e => (string?)e!["path"]).ToList().IndexOf(lost);
        var other = entries.First(e => (string?)e!["path"] != lost)!;
        switch (change)
        {
            case "removed":
                entries.RemoveAt(index);
                break;
            case "replaced":
                entries[index] = new JsonObject { ["path"] = "Ref2VA/extra.bin", ["size"] = 20 };
                File.WriteAllBytes(Path.Combine(folder, "Ref2VA", "extra.bin"), Bytes(20, 4));
                break;
            default:
                entries[index] = other.DeepClone();
                break;
        }

        File.WriteAllText(listPath, list.ToJsonString());

        var offline = new OfflineHub();
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            new HuggingFaceDownloader(offline, Hub, null, 1).DownloadAsync(Model, folder, null, CancellationToken.None));
        Assert.NotEmpty(offline.Requests);
    }

    /// <summary>
    /// For a built-in model at its pinned revision the list inside the library decides: a saved list in the folder that
    /// names another file does not make SD-Turbo look complete while its one file is missing.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-203 BuiltInListDecides")]
    public async Task BuiltInListDecides()
    {
        var directory = Path.Combine(folder, "sd-turbo");
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(Path.Combine(directory, "notes.txt"), Bytes(10, 5));
        var model = MediaModel.SdTurbo;
        File.WriteAllText(Path.Combine(directory, HuggingFaceDownloader.KeptListFileName), new JsonObject
        {
            ["repository"] = model.Repository,
            ["revision"] = model.Revision,
            ["folders"] = new JsonArray(model.Folders.Select(f => (JsonNode?)JsonValue.Create(f)).ToArray()),
            ["files"] = new JsonArray(new JsonObject { ["path"] = "notes.txt", ["size"] = 10 }),
        }.ToJsonString());

        var offline = new OfflineHub();
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            new HuggingFaceDownloader(offline, Hub, null, 1).DownloadAsync(model, directory, null, CancellationToken.None));
        Assert.NotEmpty(offline.Requests);
    }

    /// <summary>
    /// TrStudio's case on this Mac: SD-Turbo and MiniMax H3 as they stand in TechieRag's model folder, downloaded before this
    /// version, are found complete with nothing sent and nothing written. Skips a model that is not on this computer.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-203 ModelsOnThisMacSendNothing")]
    public async Task ModelsOnThisMacSendNothing()
    {
        foreach (var model in new[] { MediaModel.SdTurbo, MediaModel.MiniMaxH3Talking })
        {
            var directory = model.GetDirectory();
            if (!Directory.Exists(directory))
            {
                continue;
            }

            var before = Snapshot(directory);
            var offline = new OfflineHub();
            await new HuggingFaceDownloader(offline, Hub, null, 1).DownloadAsync(model, directory, null, CancellationToken.None);
            Assert.Empty(offline.Requests);
            Assert.Equal(before, Snapshot(directory));
        }
    }

    private static string Snapshot(string directory) => string.Join('\n', new DirectoryInfo(directory)
        .EnumerateFiles("*", SearchOption.AllDirectories)
        .OrderBy(f => f.FullName, StringComparer.Ordinal)
        .Select(f => $"{f.FullName} {f.Length} {f.LastWriteTimeUtc.Ticks}"));

    private static byte[] Bytes(int length, byte seed) => Enumerable.Range(0, length).Select(i => (byte)((i * 31) + seed)).ToArray();

    /// <summary>No network: every request is recorded and fails as an unreachable host does.</summary>
    private sealed class OfflineHub : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            throw new HttpRequestException("No network (test).");
        }
    }

    private sealed class ListProgress(List<MediaProgress> reports) : IProgress<MediaProgress>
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
