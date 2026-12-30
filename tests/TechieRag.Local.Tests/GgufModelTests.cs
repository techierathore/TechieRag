using TechieRag.Embedded;
using TechieRag.Local.HuggingFace;
using TechieRag.Local.Runtime;
using TechieRag.Local.Tests.TestDoubles;
using Xunit;

namespace TechieRag.Local.Tests;

/// <summary>
/// REQ-RAG-058 / REQ-RAG-192 / REQ-RAG-193 (BRD-97 amended, BRD-282, BRD-283): GGUF text models inside TechieRag.Local
/// without the native engine: the GGUF header reader, the engine chosen from the requested model, the naming rules
/// (repository, pinned revision, one .gguf file; an adapter on a GGUF base), and the download through a stand-in
/// Hugging Face on a loopback server (terms first, size, resume, SHA-256, the existing model folder).
/// </summary>
[Collection(ModelDownloadCollection.Name)]
public sealed class GgufModelTests : IDisposable
{
    private const string Repository = "Qwen/Test-GGUF";
    private const string File = "model-q4_k_m.gguf";

    private readonly LocalFileServer server = new();
    private readonly FakeHuggingFaceRepository repository;
    private readonly string root = Path.Combine(Path.GetTempPath(), "techierag-local-tests", "gguf-" + Guid.NewGuid().ToString("N"));
    private readonly byte[] modelBytes = GgufWriter.Qwen2Like();

    /// <summary>Publishes a stand-in repository holding one GGUF model and one GGUF adapter.</summary>
    public GgufModelTests()
    {
        repository = new FakeHuggingFaceRepository(server, Repository) { Licence = "apache-2.0" };
        repository.AddFile(File, modelBytes, lfs: true);
        repository.AddFile("adapter.gguf", GgufWriter.Adapter(), lfs: true);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        server.Dispose();
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// The reader takes the context length and the cache size per token from a GGUF header: 24 layers × 2 key/value
    /// heads × (64 + 64) values × 2 bytes = 12,288 bytes, the head size coming from 896 / 14 when the file names none.
    /// It skips the tokenizer's string array and notices the chat template.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-192 HeaderGivesContextAndCacheSize")]
    public void HeaderGivesContextAndCacheSize()
    {
        var path = WriteTemp(GgufWriter.Build(
            "qwen2",
            new Dictionary<string, uint>
            {
                ["context_length"] = 32_768,
                ["block_count"] = 24,
                ["embedding_length"] = 896,
                ["attention.head_count"] = 14,
                ["attention.head_count_kv"] = 2,
            },
            new Dictionary<string, string> { ["tokenizer.chat_template"] = "{{ messages }}" },
            tokenCount: 50));

        var header = GgufHeader.Read(path);

        Assert.Equal(("qwen2", 32_768, 12_288L, true, false), (header.Architecture, header.ContextLength, header.KvBytesPerToken, header.HasChatTemplate, header.IsAdapter));
    }

    /// <summary>An adapter file reads as an adapter, and a file that is not GGUF is refused as invalid data.</summary>
    [Fact(DisplayName = "REQ-RAG-193 HeaderTellsAdapterAndRefusesOtherFiles")]
    public void HeaderTellsAdapterAndRefusesOtherFiles()
    {
        Assert.True(GgufHeader.Read(WriteTemp(GgufWriter.Adapter())).IsAdapter);
        Assert.Throws<InvalidDataException>(() => GgufHeader.Read(WriteTemp("not a gguf file at all, just text"u8.ToArray())));
    }

    /// <summary>
    /// The engine is chosen inside the library from the requested model: a .gguf file goes to llama.cpp; the four
    /// catalogue models and no model at all keep the platform's ONNX Runtime GenAI engine. Nothing public changes.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-058 EngineChosenFromRequestedModel")]
    public void EngineChosenFromRequestedModel()
    {
        var gguf = LocalModel.FromHuggingFace(Repository, File, repository.Commit);

        Assert.IsType<LlamaCppRuntime>(LocalRuntimeSelector.For(gguf));
        Assert.Equal(LocalModelFormat.Gguf, gguf.Format);
        foreach (var model in new LocalModel?[] { null, LocalModel.Phi3Mini4kInstruct, LocalModel.Qwen25Instruct05B, LocalModel.FromHuggingFace("Arm/gemma-test-onnx") })
        {
            Assert.Equal(LocalRuntimeSelector.ForCurrentPlatform()?.GetType(), LocalRuntimeSelector.For(model)?.GetType());
        }
    }

    /// <summary>
    /// A GGUF model is named by repository, a pinned revision and one file: without a revision it is refused before
    /// any request, and it never claims to read pictures.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-192 GgufNeedsPinnedRevision")]
    public void GgufNeedsPinnedRevision()
    {
        var error = Assert.Throws<ArgumentException>(() => LocalModel.FromHuggingFace(Repository, File));

        Assert.Contains("revision", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(LocalModel.FromHuggingFace(Repository, File, repository.Commit).ReadsImages);
        Assert.Empty(server.Requests);
    }

    /// <summary>
    /// WithAdapter adds a LoRA adapter to a GGUF base and returns a new model that names both; it refuses an ONNX base,
    /// a file that is not .gguf, and a scale that is not a positive number; the base itself is unchanged.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-193 AdapterRules")]
    public void AdapterRules()
    {
        var baseModel = LocalModel.FromHuggingFace(Repository, File, repository.Commit);

        var combined = baseModel.WithAdapter(Repository, "adapter.gguf", repository.Commit, 0.5f);

        Assert.Equal($"{baseModel.Id}+{Repository}/adapter.gguf", combined.Id);
        Assert.Equal(0.5f, Assert.Single(combined.Adapters).Scale);
        Assert.Empty(baseModel.Adapters);
        Assert.Throws<InvalidOperationException>(() => LocalModel.Phi3Mini4kInstruct.WithAdapter(Repository, "adapter.gguf", repository.Commit));
        Assert.Throws<ArgumentException>(() => baseModel.WithAdapter(Repository, "adapter.bin", repository.Commit));
        Assert.Throws<ArgumentException>(() => baseModel.WithAdapter(Repository, "adapter.gguf", repository.Commit, 0f));
    }

    /// <summary>
    /// The host's terms dialog gets the licence and the file's size while only Hugging Face's API has been asked; the
    /// one file then downloads into the existing model folder under the model root, is checked by SHA-256, and its
    /// header sets the model's context length.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-192 DownloadsAfterTermsAndChecksSha256")]
    public async Task DownloadsAfterTermsAndChecksSha256()
    {
        repository.Publish();
        var model = NewModel(File);
        LocalModelTerms? shown = null;
        List<string>? requestedWhenShown = null;
        var options = new LocalLlmOptions
        {
            ConfirmTermsAsync = (terms, _) =>
            {
                shown = terms;
                requestedWhenShown = server.Requests.Select(r => r.Path).ToList();
                return Task.FromResult(true);
            },
        };

        await EnsureAsync(model, options);

        Assert.Equal(("apache-2.0", (long)modelBytes.Length), (shown!.LicenceName, shown.DownloadBytes));
        Assert.All(requestedWhenShown!, path => Assert.StartsWith("api/models/", path, StringComparison.Ordinal));
        var directory = model.Resolution!.Directory;
        Assert.StartsWith(root, directory, StringComparison.Ordinal);
        Assert.Equal(modelBytes, await System.IO.File.ReadAllBytesAsync(Path.Combine(directory, File)));
        Assert.Equal(32_768, model.ContextLength);
        Assert.DoesNotContain(server.Requests, r => r.Path.EndsWith("README.md", StringComparison.Ordinal) || r.Path.EndsWith("model.onnx", StringComparison.Ordinal));
    }

    /// <summary>Without accepted terms nothing but the API is asked and the refusal names the licence.</summary>
    [Fact(DisplayName = "REQ-RAG-192 NoDownloadWithoutTerms")]
    public async Task NoDownloadWithoutTerms()
    {
        repository.Publish();
        var model = NewModel(File);

        var error = await Assert.ThrowsAsync<LocalModelTermsNotAcceptedException>(() => EnsureAsync(model, new LocalLlmOptions()));

        Assert.Equal("apache-2.0", error.Terms.LicenceName);
        Assert.DoesNotContain(server.Requests, r => r.Path.Contains("/resolve/", StringComparison.Ordinal));
    }

    /// <summary>A part file left by an interrupted download is resumed with a range request, not fetched again.</summary>
    [Fact(DisplayName = "REQ-RAG-192 InterruptedDownloadResumes")]
    public async Task InterruptedDownloadResumes()
    {
        repository.Publish();
        var model = NewModel(File);
        var store = Store();
        await store.PrepareAsync(model, CancellationToken.None);
        var directory = model.Resolution!.Directory;
        Directory.CreateDirectory(directory);
        await System.IO.File.WriteAllBytesAsync(Path.Combine(directory, File + ".part"), modelBytes[..1000]);

        await store.EnsureAsync(model, model.Resolution.Variant, directory, Accepted(), null, CancellationToken.None);

        Assert.Contains(server.Requests, r => r.Path.EndsWith(File, StringComparison.Ordinal) && r.Range == "bytes=1000-");
        Assert.Equal(modelBytes, await System.IO.File.ReadAllBytesAsync(Path.Combine(directory, File)));
    }

    /// <summary>Bytes that do not match the published SHA-256 are refused and deleted.</summary>
    [Fact(DisplayName = "REQ-RAG-192 TamperedFileRefused")]
    public async Task TamperedFileRefused()
    {
        repository.Publish(tamperedPath: File);
        var model = NewModel(File);

        await Assert.ThrowsAsync<LocalModelIntegrityException>(() => EnsureAsync(model, Accepted()));

        Assert.False(System.IO.File.Exists(Path.Combine(model.Resolution!.Directory, File)));
    }

    /// <summary>
    /// An adapter named as a model is refused once its header is read; a model named as an adapter is refused too.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-193 AdapterAndModelNotConfused")]
    public async Task AdapterAndModelNotConfused()
    {
        repository.Publish();
        var adapterAsModel = NewModel("adapter.gguf");

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => EnsureAsync(adapterAsModel, Accepted()));
        Assert.Contains("is a LoRA adapter, not a model", refused.Message, StringComparison.Ordinal);

        var modelAsAdapter = NewModel(File);
        var store = Store();
        await store.PrepareAsync(modelAsAdapter, CancellationToken.None);
        var resolution = modelAsAdapter.Resolution!;
        var wrong = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.EnsureAsync(modelAsAdapter, resolution.Variant, resolution.Directory, Accepted(), null, CancellationToken.None, isAdapter: true));
        Assert.Contains("is a model, not a LoRA adapter", wrong.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The memory a model needs before it loads counts an adapter's file too: the combined model's estimate is the
    /// base's plus the adapter's bytes.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-193 MemoryEstimateCountsAdapter")]
    public async Task MemoryEstimateCountsAdapter()
    {
        repository.Publish();
        var baseModel = NewModel(File);
        var store = Store();
        await store.PrepareAsync(baseModel, CancellationToken.None);
        var combined = baseModel.WithAdapter(Repository, "adapter.gguf", repository.Commit);
        await store.PrepareAsync(combined.Adapters[0].Model, CancellationToken.None);

        var difference = combined.EstimateRequiredMemoryBytes(2048) - baseModel.EstimateRequiredMemoryBytes(2048);

        Assert.Equal(GgufWriter.Adapter().Length, difference);
    }

    /// <summary>
    /// A typed answer's schema becomes a llama.cpp grammar of that shape: the properties in order with their nested
    /// object and list rules; JSON mode allows any JSON object; free text has no grammar; a schema that does not parse
    /// falls back to any JSON object rather than failing the call.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-058 SchemaBecomesGrammar")]
    public void SchemaBecomesGrammar()
    {
        const string schema = """
            {"type":"object","properties":{"City":{"type":"string"},"Location":{"type":"object","properties":{"Country":{"type":"string"}}},
             "Tags":{"type":"array","items":{"type":"integer"}},"Kind":{"enum":["a","b"]},"Note":{"type":["string","null"]}},"required":["City"]}
            """;

        var grammar = LlamaGrammar.FromSchema(schema);

        Assert.StartsWith("root ::= r", grammar, StringComparison.Ordinal);
        Assert.Contains("\"\\\"City\\\"\" ws \":\" ws string", grammar, StringComparison.Ordinal);
        Assert.Contains("\"\\\"Country\\\"\" ws \":\" ws string", grammar, StringComparison.Ordinal);
        Assert.Contains("\"[\" ws ( integer (\",\" ws integer)* )? \"]\" ws", grammar, StringComparison.Ordinal);
        Assert.Contains("(\"\\\"a\\\"\" ws | \"\\\"b\\\"\" ws)", grammar, StringComparison.Ordinal);
        Assert.Contains("(string | null)", grammar, StringComparison.Ordinal);
        Assert.True(grammar.IndexOf("City", StringComparison.Ordinal) < grammar.IndexOf("\"\\\"Location", StringComparison.Ordinal));
        var free = new LocalGenerationSettings { MaxTokens = 1, Temperature = 0f, TopP = 1f };
        Assert.Null(LlamaGrammar.For(free));
        Assert.Equal(LlamaGrammar.AnyJsonObject, LlamaGrammar.For(free with { JsonMode = true }));
        Assert.Equal(LlamaGrammar.AnyJsonObject, LlamaGrammar.FromSchema("{not json"));
    }

    private LocalModel NewModel(string file) => LocalModel.FromHuggingFace(Repository, file, repository.Commit, root);

    private LocalModelStore Store() =>
        new(ModelDownloadService.Instance, new HuggingFaceHub(new Uri(server.BaseUrl), new HttpClientHandler()));

    private async Task EnsureAsync(LocalModel model, LocalLlmOptions options)
    {
        var store = Store();
        await store.PrepareAsync(model, CancellationToken.None);
        var resolution = model.Resolution!;
        await store.EnsureAsync(model, resolution.Variant, resolution.Directory, options, null, CancellationToken.None);
    }

    private string WriteTemp(byte[] content)
    {
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, Guid.NewGuid().ToString("N") + ".gguf");
        System.IO.File.WriteAllBytes(path, content);
        return path;
    }

    private static LocalLlmOptions Accepted() => new() { TermsAccepted = true };
}
