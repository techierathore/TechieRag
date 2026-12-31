// REQ-RAG-192…195 / BRD-282…285: proves TechieRag.Local's GGUF engine through its public calls only.
//
//   dotnet TechieRag.GgufProof.dll <mode> <output folder>
//
// Modes:
//   terms     reads the chat model's licence and size; then shows that nothing downloads without acceptance
//   download  downloads the LoRA base model and its adapter through the library (size first, progress, a cancel part
//             way through, then a resume and the SHA-256 check)
//   bench     loads the chat model and records load time, time to first token, tokens per second, peak memory, one chat
//             answer and one retrieval answer (bge-m3-int8 embeddings from the model folder)
//   lora      the same prompt and settings on the base model and on the base model with its LoRA adapter
//   cancel    a streamed answer that a cancellation stops after a few pieces
//
// The model folder is TechieRag's model root: TECHIERAG_MODEL_ROOT names it for a test run. Terms are accepted only
// for an open licence (Apache-2.0 or MIT) shown on the model card; anything else is refused, so the program never
// accepts restrictive terms on anyone's behalf.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using TechieRag;
using TechieRag.Embedded;
using TechieRag.Llm;
using TechieRag.Local;
using TechieRag.Models;

const string ChatRepository = "Qwen/Qwen2.5-0.5B-Instruct-GGUF";
const string ChatFile = "qwen2.5-0.5b-instruct-q4_k_m.gguf";
const string ChatRevision = "9217f5db79a29953eb74d5343926648285ec7e67";
const string LoraRepository = "ggml-org/stories15M_MOE";
const string LoraBaseFile = "stories15M_MOE-F16.gguf";
const string LoraAdapterFile = "moe_shakespeare15M.gguf";
const string LoraRevision = "b6dd737497465570b5f5e962dbc9d9454ed1e0eb";
string[] openLicences = ["apache-2.0", "mit"];

if (args.Length < 2)
{
    Console.Error.WriteLine("usage: TechieRag.GgufProof <terms|download|bench|lora|cancel> <output folder>");
    return 2;
}

var mode = args[0];
var output = Directory.CreateDirectory(args[1]).FullName;
var proof = new Dictionary<string, object?>
{
    ["mode"] = mode,
    ["date"] = DateTime.UtcNow.ToString("u"),
    ["machine"] = $"{Environment.MachineName} {RuntimeInformation.OSDescription} {RuntimeInformation.ProcessArchitecture}",
    ["modelRoot"] = ModelRoot.Current,
};

Task<bool> AcceptOpenLicence(LocalModelTerms terms, CancellationToken cancellationToken)
{
    var open = openLicences.Contains(terms.LicenceName, StringComparer.OrdinalIgnoreCase);
    Console.WriteLine($"terms: {terms.ModelId} licence {terms.LicenceName} ({terms.TermsUrl}), {terms.DownloadBytes:N0} bytes to download; accepted: {open}");
    return Task.FromResult(open);
}

LocalLlmOptions Options(LocalModel model, IProgress<ModelDownloadProgress>? progress = null) => new()
{
    Model = model,
    ConfirmTermsAsync = AcceptOpenLicence,
    DownloadProgress = progress,
    Temperature = 0f,
    MaxTokens = 128,
};

var chatModel = LocalModel.FromHuggingFace(ChatRepository, ChatFile, ChatRevision);
var exitCode = 0;
switch (mode)
{
    case "terms":
    {
        using var provider = new LocalLlmProvider(new LocalLlmOptions { Model = chatModel });
        var terms = await provider.GetTermsAsync();
        proof["terms"] = new { terms.ModelId, terms.LicenceName, TermsUrl = terms.TermsUrl?.ToString(), terms.DownloadBytes };
        proof["estimatedMemoryBytes"] = chatModel.EstimateRequiredMemoryBytes();
        try
        {
            await provider.LoadAsync();
            proof["refusedWithoutAcceptance"] = false;
            exitCode = 1;
        }
        catch (LocalModelTermsNotAcceptedException refused)
        {
            proof["refusedWithoutAcceptance"] = true;
            proof["refusal"] = refused.Message;
            proof["termsUrlExposed"] = refused.Terms.TermsUrl?.ToString();
        }

        proof["modelFolder"] = Directory.GetDirectories(ModelRoot.Current, "hf--qwen--qwen2.5-0.5b-instruct-gguf*").FirstOrDefault();
        break;
    }

    case "download":
    {
        var events = new List<string>();
        long? sizeFirst = null;
        var progress = new Progress<ModelDownloadProgress>(p =>
        {
            sizeFirst ??= p.TotalBytes;
            if (events.Count < 400)
            {
                events.Add($"{p.Status} {p.CurrentFile} {p.BytesDownloaded}/{p.TotalBytes}");
            }
        });
        var baseModel = LocalModel.FromHuggingFace(LoraRepository, LoraBaseFile, LoraRevision);

        // An interruption part way through: cancel once 20 MB of the 73 MB base model have arrived.
        using (var first = new LocalLlmProvider(Options(baseModel, progress)))
        using (var cut = new CancellationTokenSource())
        {
            void CutAt(object? sender, ModelDownloadProgress p)
            {
                if (p.BytesDownloaded > 20_000_000)
                {
                    cut.Cancel();
                }
            }

            ModelDownloadService.Instance.ProgressChanged += CutAt;
            try
            {
                await first.LoadAsync(cut.Token);
                proof["interrupted"] = false;
            }
            catch (OperationCanceledException)
            {
                proof["interrupted"] = true;
            }
            finally
            {
                ModelDownloadService.Instance.ProgressChanged -= CutAt;
            }
        }

        var partFiles = Directory.GetFiles(ModelRoot.Current, "*.part", SearchOption.AllDirectories);
        proof["partAfterInterruption"] = partFiles.Select(f => new { File = Path.GetFileName(f), Bytes = new FileInfo(f).Length }).ToList();

        // The resume: the same model again, then the adapter; each checked by SHA-256 by the library before it loads.
        var withAdapter = baseModel.WithAdapter(LoraRepository, LoraAdapterFile, LoraRevision);
        using (var second = new LocalLlmProvider(Options(withAdapter, progress)))
        {
            var watch = Stopwatch.StartNew();
            await second.LoadAsync();
            proof["resumedAndLoadedSeconds"] = watch.Elapsed.TotalSeconds;
        }

        proof["sizeKnownFirstBytes"] = sizeFirst;
        proof["progressEvents"] = events.Count;
        proof["progressSample"] = events.Take(3).Concat(events.TakeLast(3)).ToList();
        proof["files"] = Directory.GetFiles(ModelRoot.Current, "*.gguf", SearchOption.AllDirectories)
            .Select(f => new { File = Path.GetFileName(f), Bytes = new FileInfo(f).Length, Folder = Path.GetFileName(Path.GetDirectoryName(f)) })
            .ToList();
        proof["verifiedMarkers"] = Directory.GetFiles(ModelRoot.Current, ".techierag-verified", SearchOption.AllDirectories)
            .Select(f => File.ReadAllText(f).Trim()).ToList();
        break;
    }

    case "bench":
    {
        using var provider = new LocalLlmProvider(Options(chatModel));
        var load = Stopwatch.StartNew();
        await provider.LoadAsync();
        proof["loadSeconds"] = load.Elapsed.TotalSeconds;
        proof["contextSize"] = provider.ContextSize;

        var messages = new List<ChatMessage> { ChatMessage.User("Explain in three sentences why the sky looks blue.") };
        var runs = new List<object>();
        string chatAnswer = string.Empty;
        for (var run = 0; run < 3; run++)
        {
            var watch = Stopwatch.StartNew();
            double? firstToken = null;
            var text = new System.Text.StringBuilder();
            TokenUsage? usage = null;
            await foreach (var streamEvent in provider.ChatStreamEventsAsync(messages, new LlmCompletionOptions { Temperature = 0f, MaxTokens = 128 }))
            {
                if (streamEvent.Kind == LlmStreamEventKind.TextDelta)
                {
                    firstToken ??= watch.Elapsed.TotalSeconds;
                    text.Append(streamEvent.Text);
                }
                else if (streamEvent.Kind == LlmStreamEventKind.Completed)
                {
                    usage = streamEvent.Usage;
                }
            }

            var total = watch.Elapsed.TotalSeconds;
            var outTokens = usage?.OutputTokens ?? 0;
            runs.Add(new
            {
                FirstTokenSeconds = firstToken,
                TotalSeconds = total,
                OutputTokens = outTokens,
                InputTokens = usage?.InputTokens,
                TokensPerSecond = firstToken is { } f && total > f && outTokens > 1 ? (outTokens - 1) / (total - f) : 0,
            });
            chatAnswer = text.ToString();
        }

        proof["chatRuns"] = runs;
        proof["chatAnswer"] = chatAnswer;

        // One retrieval answer: three short texts embedded with bge-m3-int8 (already in the model folder), a question
        // only one of them answers, the GGUF model writing the answer from the retrieved text.
        var database = Path.Combine(output, "retrieval.db");
        File.Delete(database);
        var rag = new TechieRagBuilder()
            .UseEmbedded(EmbeddedModel.BgeM3Int8)
            .UseSqliteVec(database)
            .UseLocalLlm(chatModel, o =>
            {
                o.ConfirmTermsAsync = AcceptOpenLicence;
                o.Temperature = 0f;
                o.MaxTokens = 96;
            })
            .Build();
        await rag.InitializeAsync();
        await rag.IngestTextAsync("The Lakeside branch library opens at 9 in the morning and closes at 6 in the evening, Monday to Saturday. It is closed on Sundays.", "library-hours.txt");
        await rag.IngestTextAsync("The city swimming pool was repainted blue in March and its water is heated to 28 degrees.", "pool.txt");
        await rag.IngestTextAsync("Bus route 14 runs every twenty minutes between the station and the university.", "bus.txt");
        var retrievalWatch = Stopwatch.StartNew();
        var answer = await rag.AskAsync("When does the Lakeside branch library close on weekdays?", topK: 2);
        proof["retrieval"] = new
        {
            answer.Query,
            answer.Answer,
            Seconds = retrievalWatch.Elapsed.TotalSeconds,
            Sources = answer.Sources.Select(source => source.Chunk.DocumentId).ToList(),
        };
        break;
    }

    case "lora":
    {
        var baseModel = LocalModel.FromHuggingFace(LoraRepository, LoraBaseFile, LoraRevision);
        var withAdapter = baseModel.WithAdapter(LoraRepository, LoraAdapterFile, LoraRevision);
        const string prompt = "Once upon a time";
        async Task<string> AnswerAsync(LocalModel model)
        {
            using var provider = new LocalLlmProvider(Options(model));
            var response = await provider.CompleteAsync(prompt, new LlmCompletionOptions { Temperature = 0f, MaxTokens = 48 });
            return response.Content ?? string.Empty;
        }

        var plain = await AnswerAsync(baseModel);
        var adapted = await AnswerAsync(withAdapter);
        proof["prompt"] = prompt;
        proof["baseAnswer"] = plain;
        proof["adapterAnswer"] = adapted;
        proof["adapterChangedAnswer"] = !string.Equals(plain, adapted, StringComparison.Ordinal);
        exitCode = plain != adapted ? 0 : 1;
        break;
    }

    case "cancel":
    {
        using var provider = new LocalLlmProvider(Options(chatModel));
        await provider.LoadAsync();
        using var stop = new CancellationTokenSource();
        var pieces = 0;
        var watch = Stopwatch.StartNew();
        try
        {
            await foreach (var piece in provider.ChatStreamAsync([ChatMessage.User("Count from one to two hundred in words.")],
                               new LlmCompletionOptions { Temperature = 0f, MaxTokens = 400 }, stop.Token))
            {
                if (++pieces == 5)
                {
                    stop.Cancel();
                }
            }

            proof["cancelled"] = false;
            exitCode = 1;
        }
        catch (OperationCanceledException)
        {
            proof["cancelled"] = true;
        }

        proof["piecesBeforeStop"] = pieces;
        proof["secondsToStop"] = watch.Elapsed.TotalSeconds;
        break;
    }

    default:
        Console.Error.WriteLine($"unknown mode '{mode}'");
        return 2;
}

proof["peakResidentBytes"] = Memory.PeakResidentBytes();
var path = Path.Combine(output, $"gguf-{mode}.json");
await File.WriteAllTextAsync(path, JsonSerializer.Serialize(proof, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine(await File.ReadAllTextAsync(path));
return exitCode;

/// <summary>The process's peak resident memory, read from the operating system.</summary>
internal static class Memory
{
    /// <summary>Gets the peak resident bytes (getrusage: bytes on macOS, kilobytes on Linux; the peak working set on Windows).</summary>
    /// <returns>Bytes, or -1 when the call failed.</returns>
    public static long PeakResidentBytes()
    {
        if (OperatingSystem.IsWindows())
        {
            return Process.GetCurrentProcess().PeakWorkingSet64;
        }

        var usage = new long[18];
        return GetResourceUsage(0, usage) == 0 ? usage[4] * (OperatingSystem.IsMacOS() ? 1 : 1024) : -1;
    }

    [DllImport("libc", EntryPoint = "getrusage")]
    private static extern int GetResourceUsage(int who, long[] usage);
}
