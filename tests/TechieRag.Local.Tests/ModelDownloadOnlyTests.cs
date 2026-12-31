using TechieRag.Embedded;
using System.Security.Cryptography;
using TechieRag.Local.HuggingFace;
using TechieRag.Local.Runtime;
using TechieRag.Local.Tests.TestDoubles;
using TechieRag.Models;
using Xunit;

namespace TechieRag.Local.Tests;

/// <summary>
/// REQ-RAG-204 (Kal TR-RAG-003): an app asks a <see cref="LocalModel"/> whether it is downloaded and how many bytes are still
/// to fetch, and fetches and verifies it without loading it into memory, through public calls.
/// </summary>
[Collection(ModelDownloadCollection.Name)]
public sealed class ModelDownloadOnlyTests : IDisposable
{
    private readonly LocalFileServer server = new();
    private readonly string root = Path.Combine(Path.GetTempPath(), "techierag-local-tests", Guid.NewGuid().ToString("N"));
    private readonly byte[] first = RandomNumberGenerator.GetBytes(120_000);
    private readonly byte[] second = RandomNumberGenerator.GetBytes(40_000);

    /// <inheritdoc/>
    public void Dispose()
    {
        ModelRoot.Set(null);
        server.Dispose();
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// Nothing on disk reads as not downloaded with every byte pending; a partial download counts only its remainder; all
    /// files in place read as downloaded with nothing pending. No request is made by either call.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-204 DownloadedAndPendingBytesAreReadFromDisk")]
    public async Task DownloadedAndPendingBytesAreReadFromDisk()
    {
        var model = TestModel();
        ModelRoot.Set(root);
        var folder = Path.Combine(root, "download-only-model");

        Assert.False(model.IsDownloaded());
        Assert.Equal(first.Length + second.Length, model.GetPendingBytes());

        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Path.Combine(folder, "first.bin"), first);
        await File.WriteAllBytesAsync(Path.Combine(folder, "second.bin.part"), second[..10_000]);
        Assert.False(model.IsDownloaded());
        Assert.Equal(second.Length - 10_000, model.GetPendingBytes());

        File.Delete(Path.Combine(folder, "second.bin.part"));
        await File.WriteAllBytesAsync(Path.Combine(folder, "second.bin"), second);
        Assert.True(model.IsDownloaded());
        Assert.Equal(0, model.GetPendingBytes());
        Assert.Empty(server.Requests);
    }

    /// <summary>
    /// <c>DownloadAsync</c> asks for the terms, fetches the files, checks each SHA-256 and returns without loading the
    /// model: no engine is involved. A second call fetches nothing. Without accepted terms nothing is requested.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-204 DownloadFetchesAndVerifiesWithoutLoading")]
    public async Task DownloadFetchesAndVerifiesWithoutLoading()
    {
        var model = TestModel();
        ModelRoot.Set(root);

        await Assert.ThrowsAsync<LocalModelTermsNotAcceptedException>(() => model.DownloadAsync(new LocalLlmOptions()));
        Assert.Empty(server.Requests);

        await model.DownloadAsync(new LocalLlmOptions { TermsAccepted = true });

        var folder = Path.Combine(root, "download-only-model");
        Assert.Equal(first, await File.ReadAllBytesAsync(Path.Combine(folder, "first.bin")));
        Assert.Equal(second, await File.ReadAllBytesAsync(Path.Combine(folder, "second.bin")));
        Assert.True(File.Exists(Path.Combine(folder, LocalModelStore.VerifiedMarkerFileName)));
        Assert.True(model.IsDownloaded());

        var requests = server.Requests.Count;
        await model.DownloadAsync(new LocalLlmOptions());
        Assert.Equal(requests, server.Requests.Count);
    }

    /// <summary>
    /// A <c>.part</c> file of full length, or longer, without its final file is not a download: <c>IsDownloaded</c> looks at
    /// the final files. Before the repair it read "nothing left to fetch" as downloaded.
    /// </summary>
    /// <param name="extra">Bytes beyond the file's pinned length in the <c>.part</c> file.</param>
    [Theory(DisplayName = "REQ-RAG-204 FullPartFileIsNotDownloaded")]
    [InlineData(0)]
    [InlineData(500)]
    public async Task FullPartFileIsNotDownloaded(int extra)
    {
        var model = TestModel();
        ModelRoot.Set(root);
        var folder = Path.Combine(root, "download-only-model");
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Path.Combine(folder, "first.bin"), first);
        await File.WriteAllBytesAsync(Path.Combine(folder, "second.bin.part"), [.. second, .. new byte[extra]]);

        Assert.False(model.IsDownloaded());
        Assert.Empty(server.Requests);
    }

    /// <summary>
    /// A GGUF model with a LoRA adapter: with the base model downloaded and the adapter missing, the model is not
    /// downloaded and the adapter's bytes are pending; <c>DownloadAsync</c> then fetches the adapter with its own SHA-256
    /// check, as loading does, and the model reads as downloaded. Before the repair the adapter was left out of all three.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-204 MissingAdapterIsCounted")]
    public async Task MissingAdapterIsCounted()
    {
        const string repositoryName = "Qwen/Test-GGUF";
        var repository = new FakeHuggingFaceRepository(server, repositoryName) { Licence = "apache-2.0" };
        var adapterBytes = GgufWriter.Adapter();
        repository.AddFile("model-q4_k_m.gguf", GgufWriter.Qwen2Like(), lfs: true);
        repository.AddFile("adapter.gguf", adapterBytes, lfs: true);
        repository.Publish();
        var store = new LocalModelStore(ModelDownloadService.Instance, new HuggingFaceHub(new Uri(server.BaseUrl), new HttpClientHandler()));
        var accepted = new LocalLlmOptions { TermsAccepted = true };

        var baseModel = LocalModel.FromHuggingFace(repositoryName, "model-q4_k_m.gguf", repository.Commit, root);
        await baseModel.DownloadAsync(store, accepted, CancellationToken.None);
        var combined = baseModel.WithAdapter(repositoryName, "adapter.gguf", repository.Commit);
        await store.PrepareAsync(combined.Adapters[0].Model, CancellationToken.None);

        Assert.True(baseModel.IsDownloaded());
        Assert.False(combined.IsDownloaded());
        Assert.Equal(adapterBytes.Length, combined.GetPendingBytes());

        await combined.DownloadAsync(store, accepted, CancellationToken.None);

        var adapter = combined.Adapters[0].Model;
        var adapterVariant = adapter.FindVariant(LocalModelFormat.Gguf)!;
        Assert.Equal(adapterBytes, await File.ReadAllBytesAsync(Path.Combine(adapter.GetDirectory(adapterVariant), adapterVariant.Files[0].FileName)));
        Assert.True(combined.IsDownloaded());
        Assert.Equal(0, combined.GetPendingBytes());
    }

    /// <summary>
    /// A folder model (<c>FromFolder</c>) is downloaded only when the files loading needs are there as final files:
    /// <c>genai_config.json</c> and every file it names. A folder holding only a <c>.part</c> file is not downloaded and
    /// has nothing to fetch (-1). Before the repair any bytes in the folder counted.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-204 FolderModelCountsFinalFilesOnly")]
    public async Task FolderModelCountsFinalFilesOnly()
    {
        var folder = Path.Combine(root, "placed-model");
        Directory.CreateDirectory(folder);
        var model = LocalModel.FromFolder(folder, LocalChatTemplate.ChatMl);
        await File.WriteAllBytesAsync(Path.Combine(folder, "model.onnx.part"), first);

        Assert.False(model.IsDownloaded());
        Assert.Equal(-1, model.GetPendingBytes());

        await File.WriteAllTextAsync(Path.Combine(folder, "genai_config.json"), FolderConfig.Replace("\"filename\": \"model.onnx\", ", string.Empty, StringComparison.Ordinal));
        Assert.False(model.IsDownloaded());
        Assert.Equal(-1, model.GetPendingBytes());

        await File.WriteAllTextAsync(Path.Combine(folder, "genai_config.json"), FolderConfig);
        Assert.False(model.IsDownloaded());

        File.Move(Path.Combine(folder, "model.onnx.part"), Path.Combine(folder, "model.onnx"));
        Assert.True(model.IsDownloaded());
        Assert.Equal(0, model.GetPendingBytes());
    }

    /// <summary>
    /// An adapter that was never resolved leaves <c>GetPendingBytes</c> at -1; <c>GetTermsAsync</c>, which the
    /// documentation names for that case, now resolves the adapters too and counts their bytes, without downloading.
    /// Before the repair it resolved the base model only, so the adapter stayed at -1. Public calls only; the store is the
    /// stand-in hub the public <c>GetTermsAsync</c> forwards to, so nothing goes to huggingface.co.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-204 TermsResolveTheAdapters")]
    public async Task TermsResolveTheAdapters()
    {
        const string repositoryName = "Qwen/Test-GGUF";
        var repository = new FakeHuggingFaceRepository(server, repositoryName) { Licence = "apache-2.0" };
        var modelBytes = GgufWriter.Qwen2Like();
        var adapterBytes = GgufWriter.Adapter();
        repository.AddFile("model-q4_k_m.gguf", modelBytes, lfs: true);
        repository.AddFile("adapter.gguf", adapterBytes, lfs: true);
        repository.Publish();
        var store = new LocalModelStore(ModelDownloadService.Instance, new HuggingFaceHub(new Uri(server.BaseUrl), new HttpClientHandler()));

        var baseModel = LocalModel.FromHuggingFace(repositoryName, "model-q4_k_m.gguf", repository.Commit, root);
        var plain = await baseModel.GetTermsAsync(store, CancellationToken.None);
        await baseModel.DownloadAsync(store, new LocalLlmOptions { TermsAccepted = true }, CancellationToken.None);
        var combined = baseModel.WithAdapter(repositoryName, "adapter.gguf", repository.Commit);
        Assert.Equal(-1, combined.GetPendingBytes());

        var terms = await combined.GetTermsAsync(store, CancellationToken.None);

        Assert.Equal(modelBytes.Length, plain.DownloadBytes);
        Assert.Equal(adapterBytes.Length, terms.DownloadBytes);
        Assert.Equal(adapterBytes.Length, combined.GetPendingBytes());
        Assert.False(combined.IsDownloaded());
    }

    /// <summary>
    /// Kal's case: the calls compile from an app for the shipped vision model, and on this Mac, where Phi-3.5 vision is
    /// already in TechieRag's model folder, it reads as downloaded with nothing pending. Only file sizes are read.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-204 VisionModelOnThisMacReadsAsDownloaded")]
    public void VisionModelOnThisMacReadsAsDownloaded()
    {
        var model = LocalModel.Phi35VisionInstruct;
        var pending = model.GetPendingBytes();
        Assert.Equal(pending == 0, model.IsDownloaded());
        if (Directory.Exists(Path.Combine(ModelRoot.Current, "phi-3.5-vision-instruct-onnx")))
        {
            Assert.True(model.IsDownloaded());
            Assert.Equal(0, pending);
        }
    }

    private const string FolderConfig = """
        { "model": { "context_length": 4096, "decoder": { "filename": "model.onnx", "num_hidden_layers": 2,
          "num_key_value_heads": 2, "head_size": 64 } } }
        """;

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private LocalModel TestModel()
    {
        server.Add("m/first.bin", first);
        server.Add("m/second.bin", second);
        var variant = new LocalModelVariant(
            LocalModelFormat.OnnxGenAi,
            "download-only-model",
            server.BaseUrl + "m",
            [
                new LocalModelFileSpec("first.bin", "first.bin", first.Length, Sha(first)),
                new LocalModelFileSpec("second.bin", "second.bin", second.Length, Sha(second)),
            ]);
        return new LocalModel(
            "download-only-" + Guid.NewGuid().ToString("N")[..8], "Download-only test model", "MIT", null, LocalChatTemplate.ChatMl,
            contextLength: 4_096, kvBytesPerToken: 1_024, runsOnPhones: true, variants: [variant]);
    }
}
