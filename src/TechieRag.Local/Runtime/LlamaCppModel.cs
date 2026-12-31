using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace TechieRag.Local.Runtime;

/// <summary>
/// A GGUF model loaded by llama.cpp (<see cref="LlamaCppRuntime"/>): its own tokenizer, its own chat template, and one
/// generation context with any LoRA adapters applied (REQ-RAG-058, REQ-RAG-192, REQ-RAG-193).
/// </summary>
/// <remarks>
/// One context serves one generation at a time; a second call waits for the first. A cancellation reaches the engine
/// between tokens and inside a long prompt (llama.cpp's abort callback), so it never waits for the answer to end.
/// </remarks>
internal sealed class LlamaCppModel : ILocalLlmModel
{
    private const int ErrorLength = 1024;
    private const int PieceCapacity = 256;

    // Every model still loaded, freed when the process exits: llama.cpp's Metal back end stops the process at exit when a
    // model is still alive (GGML_ASSERT in ggml_metal_device_free), and an app that never disposed its provider must not crash
    // on the way out.
    private static readonly ConcurrentDictionary<LlamaCppModel, byte> Live = new();
    private static int exitHookInstalled;

    private readonly IntPtr model;
    private readonly IntPtr session;
    private readonly SemaphoreSlim generationGate = new(1, 1);
    private readonly string fileName;
    private readonly bool hasChatTemplate;
    private volatile bool disposed;

    private LlamaCppModel(IntPtr model, IntPtr session, string path)
    {
        this.model = model;
        this.session = session;
        fileName = Path.GetFileName(path);
        hasChatTemplate = TryHasChatTemplate(path);
        Live[this] = 0;
        if (Interlocked.Exchange(ref exitHookInstalled, 1) == 0)
        {
            AppDomain.CurrentDomain.ProcessExit += (_, _) => FreeAll();
        }
    }

    /// <summary>Frees every model still loaded; called when the process exits.</summary>
    internal static void FreeAll()
    {
        foreach (var loaded in Live.Keys)
        {
            loaded.Release(waitForGeneration: TimeSpan.FromSeconds(2));
        }
    }

    /// <summary>Gets the context size the engine created, in tokens; 0 for a tokenizer-only load.</summary>
    internal int ContextSize { get; private init; }

    /// <summary>Gets whether layers were offered to a graphics processor this build supports (Metal on Apple silicon).</summary>
    internal bool UsesGpu { get; private init; }

    /// <summary>Loads only a GGUF file's vocabulary, cheaply, for exact token counts before the weights load.</summary>
    /// <param name="path">The GGUF file.</param>
    /// <returns>The tokenizer.</returns>
    public static LlamaCppModel LoadVocabulary(string path)
    {
        var error = new byte[ErrorLength];
        var handle = LlamaNative.ModelLoad(path, 0, vocabOnly: 1, error, error.Length);
        if (handle == IntPtr.Zero)
        {
            throw new InvalidOperationException(LlamaNative.ReadText(error));
        }

        return new LlamaCppModel(handle, IntPtr.Zero, path);
    }

    /// <summary>Loads a GGUF file for generation and applies its adapters.</summary>
    /// <param name="path">The GGUF file.</param>
    /// <param name="contextSize">The context size in tokens.</param>
    /// <param name="threads">Processor threads, or null for llama.cpp's choice.</param>
    /// <param name="adapters">LoRA adapter files and their scales.</param>
    /// <returns>The loaded model.</returns>
    /// <exception cref="InvalidOperationException">llama.cpp refused the file, the context or an adapter.</exception>
    public static LlamaCppModel Load(string path, int contextSize, int? threads, IReadOnlyList<(string Path, float Scale)> adapters)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(contextSize);
        var error = new byte[ErrorLength];
        var usesGpu = LlamaNative.GpuOffloadSupported() == 1;
        var handle = LlamaNative.ModelLoad(path, usesGpu ? -1 : 0, vocabOnly: 0, error, error.Length);
        if (handle == IntPtr.Zero)
        {
            throw new InvalidOperationException(LlamaNative.ReadText(error));
        }

        var context = LlamaNative.SessionNew(handle, contextSize, threads ?? 0, error, error.Length);
        if (context == IntPtr.Zero)
        {
            LlamaNative.ModelFree(handle);
            throw new InvalidOperationException(LlamaNative.ReadText(error));
        }

        var loaded = new LlamaCppModel(handle, context, path) { ContextSize = contextSize, UsesGpu = usesGpu };
        try
        {
            foreach (var (adapterPath, scale) in adapters)
            {
                var adapter = LlamaNative.LoraLoad(handle, adapterPath, error, error.Length);
                if (adapter == IntPtr.Zero)
                {
                    throw new InvalidOperationException(LlamaNative.ReadText(error));
                }

                if (LlamaNative.LoraApply(context, adapter, scale) != 0)
                {
                    throw new InvalidOperationException($"llama.cpp could not apply the LoRA adapter {Path.GetFileName(adapterPath)}.");
                }
            }
        }
        catch
        {
            loaded.Dispose();
            throw;
        }

        return loaded;
    }

    /// <inheritdoc/>
    public int CountTokens(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        ObjectDisposedException.ThrowIf(disposed, this);
        return Tokenize(text, addSpecial: false).Length;
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<string> GenerateAsync(
        string prompt,
        LocalGenerationSettings settings,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        ArgumentNullException.ThrowIfNull(settings);
        cancellationToken.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(disposed, this);
        if (session == IntPtr.Zero)
        {
            throw new InvalidOperationException("This GGUF model was loaded for its tokenizer only.");
        }

        await generationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var registration = cancellationToken.Register(() =>
            {
                if (!disposed)
                {
                    LlamaNative.Cancel(session);
                }
            });
            var tokens = PromptTokens(prompt);
            var error = new byte[ErrorLength];
            var grammar = LlamaGrammar.For(settings);
            var begin = await Task.Run(
                () => LlamaNative.GenerateBegin(session, tokens, tokens.Length, settings.Temperature, settings.TopP, 0,
                    settings.Seed ?? -1, settings.FrequencyPenalty ?? 0f, settings.PresencePenalty ?? 0f, grammar, error, error.Length),
                CancellationToken.None).ConfigureAwait(false);
            if (begin == LlamaNative.ContextFull)
            {
                throw new LocalPromptTooLongException(fileName, tokens.Length, ContextSize);
            }

            ThrowIfFailed(begin, error, cancellationToken);

            var decoder = Encoding.UTF8.GetDecoder();
            var piece = new byte[PieceCapacity];
            var characters = new char[PieceCapacity * 2];
            for (var produced = 0; produced < settings.MaxTokens; produced++)
            {
                var (result, length) = await Task.Run(
                    () => (LlamaNative.GenerateNext(session, piece, piece.Length, out var written), written),
                    CancellationToken.None).ConfigureAwait(false);
                ObjectDisposedException.ThrowIf(disposed, this);
                if (result == LlamaNative.Cancelled)
                {
                    throw new OperationCanceledException(cancellationToken);
                }

                if (result < 0)
                {
                    throw new InvalidOperationException($"llama.cpp failed while generating (code {result}).");
                }

                if (length > 0)
                {
                    var count = decoder.GetChars(piece, 0, length, characters, 0, flush: false);
                    yield return DecodedText.Clean(new string(characters, 0, count));
                }
                else if (result == LlamaNative.Token)
                {
                    yield return string.Empty;
                }

                if (result is LlamaNative.EndOfText or LlamaNative.ContextFull)
                {
                    yield break;
                }
            }
        }
        finally
        {
            generationGate.Release();
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The template is the one the GGUF file carries, applied by llama.cpp (which recognises the common families:
    /// ChatML, Llama 2 and 3, Phi, Gemma, Mistral and more). A file with no chat template is a plain completion model:
    /// the messages' text is joined, one per line, as llama.cpp's own tools treat such a model.
    /// </remarks>
    /// <exception cref="NotSupportedException">The file carries a chat template llama.cpp does not recognise.</exception>
    public string ApplyChatTemplate(string messagesJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(messagesJson);
        ObjectDisposedException.ThrowIf(disposed, this);
        using var document = JsonDocument.Parse(messagesJson);
        var messages = document.RootElement.EnumerateArray()
            .Select(m => (Role: m.GetProperty("role").GetString() ?? "user", Content: m.GetProperty("content").GetString() ?? string.Empty))
            .ToList();
        if (!hasChatTemplate)
        {
            return string.Join('\n', messages.Select(m => m.Content));
        }

        var handles = new List<IntPtr>();
        try
        {
            var roles = messages.Select(m => Track(Marshal.StringToCoTaskMemUTF8(m.Role))).ToArray();
            var contents = messages.Select(m => Track(Marshal.StringToCoTaskMemUTF8(m.Content))).ToArray();
            var needed = LlamaNative.ChatTemplate(model, roles, contents, messages.Count, null, 0);
            if (needed < 0)
            {
                throw new NotSupportedException(
                    $"The GGUF model '{fileName}' carries a chat template that llama.cpp does not recognise, so TechieRag cannot format a "
                    + "conversation for it. Choose a GGUF file of a common family (ChatML, Llama, Phi, Gemma, Mistral).");
            }

            var buffer = new byte[needed + 1];
            var written = LlamaNative.ChatTemplate(model, roles, contents, messages.Count, buffer, buffer.Length);
            return Encoding.UTF8.GetString(buffer, 0, Math.Min(written, needed));
        }
        finally
        {
            foreach (var handle in handles)
            {
                Marshal.FreeCoTaskMem(handle);
            }
        }

        IntPtr Track(IntPtr handle)
        {
            handles.Add(handle);
            return handle;
        }
    }

    /// <inheritdoc/>
    public void Dispose() => Release(Timeout.InfiniteTimeSpan);

    private void Release(TimeSpan waitForGeneration)
    {
        lock (Live)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
        }

        Live.TryRemove(this, out _);
        if (session != IntPtr.Zero)
        {
            LlamaNative.Cancel(session);
            if (!generationGate.Wait(waitForGeneration))
            {
                // A generation still runs at process exit; its memory goes with the process.
                return;
            }

            LlamaNative.SessionFree(session);
        }

        LlamaNative.ModelFree(model);
        generationGate.Dispose();
    }

    private static bool TryHasChatTemplate(string path)
    {
        try
        {
            return GgufHeader.Read(path).HasChatTemplate;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static void ThrowIfFailed(int result, byte[] error, CancellationToken cancellationToken)
    {
        if (result == LlamaNative.Cancelled)
        {
            throw new OperationCanceledException(cancellationToken);
        }

        if (result < 0)
        {
            throw new InvalidOperationException(LlamaNative.ReadText(error));
        }
    }

    /// <summary>The prompt's tokens, with the model's start token added unless the template already wrote it.</summary>
    private int[] PromptTokens(string prompt)
    {
        var withSpecial = Tokenize(prompt, addSpecial: true);
        var withoutSpecial = Tokenize(prompt, addSpecial: false);
        var doubled = withSpecial.Length == withoutSpecial.Length + 1 && withoutSpecial.Length > 0 && withSpecial[0] == withoutSpecial[0];
        return doubled ? withoutSpecial : withSpecial;
    }

    private int[] Tokenize(string text, bool addSpecial)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var capacity = bytes.Length + 8;
        var tokens = new int[capacity];
        var count = LlamaNative.Tokenize(model, bytes, bytes.Length, tokens, capacity, addSpecial ? 1 : 0, 1);
        if (count < 0)
        {
            tokens = new int[-count];
            count = LlamaNative.Tokenize(model, bytes, bytes.Length, tokens, tokens.Length, addSpecial ? 1 : 0, 1);
        }

        if (count < 0)
        {
            throw new InvalidOperationException("llama.cpp could not tokenize the text.");
        }

        return tokens.AsSpan(0, count).ToArray();
    }
}
