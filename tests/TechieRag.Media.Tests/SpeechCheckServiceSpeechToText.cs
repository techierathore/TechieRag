using System.Text.Json;
using TechieRag.Abstractions;
using TechieRag.Models;

namespace TechieRag.Media.Tests;

/// <summary>
/// TechieRag's <see cref="ISpeechToText"/> over the speech check service on this machine (REQ-RAG-191). The line
/// asked for is never sent, so the service cannot be steered towards it.
/// </summary>
internal sealed class SpeechCheckServiceSpeechToText(Uri address) : ISpeechToText, IDisposable
{
    private readonly HttpClient client = new() { BaseAddress = address, Timeout = TimeSpan.FromMinutes(10) };

    /// <inheritdoc/>
    public string Name => "speech check service";

    /// <inheritdoc/>
    public string ModelName { get; private set; } = "unknown";

    /// <inheritdoc/>
    public IReadOnlyList<string> SupportedExtensions { get; } = [".wav"];

    /// <inheritdoc/>
    public bool SupportsSegments => true;

    /// <summary>Gets whether the service says it is ready, and takes its model's name.</summary>
    public async Task<bool> IsReadyAsync(CancellationToken cancellationToken = default)
    {
        using var health = JsonDocument.Parse(await client.GetStringAsync("health", cancellationToken).ConfigureAwait(false));
        ModelName = health.RootElement.GetProperty("model").GetString() ?? "unknown";
        return health.RootElement.GetProperty("ready").GetBoolean();
    }

    /// <inheritdoc/>
    public async Task<SpeechTranscript> TranscribeAsync(
        Stream audio, string fileName, SpeechRecognitionOptions? options = null, CancellationToken cancellationToken = default)
    {
        using var buffer = new MemoryStream();
        await audio.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        var language = options?.Language ?? "hi";
        // The service reads a body of a stated length, so the JSON is written whole, not streamed in chunks.
        var body = JsonSerializer.Serialize(new { audioBase64 = Convert.ToBase64String(buffer.ToArray()), text = string.Empty, language, pieces = true });
        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        using var response = await client.PostAsync("check", content, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        return Read(document.RootElement, language);
    }

    /// <summary>Reads the service's answer: the whole reading, and the reading in pieces.</summary>
    internal static SpeechCheckTranscript Read(JsonElement answer, string language)
    {
        var whole = Words(answer, "times");
        var pieces = Words(answer, "timesPieces");
        var heardPieces = answer.TryGetProperty("heardPieces", out var p) ? p.GetString() : null;
        // The piece by piece times are the tighter ones; they are used when both readings hold the same words.
        var same = whole.Select(s => ClipChecker.Normalize(s.Text)).SequenceEqual(pieces.Select(s => ClipChecker.Normalize(s.Text)));
        return new SpeechCheckTranscript
        {
            Text = answer.GetProperty("heard").GetString() ?? string.Empty,
            HeardPieces = heardPieces,
            Language = language,
            Segments = same && pieces.Count > 0 ? pieces : whole,
        };
    }

    /// <inheritdoc/>
    public void Dispose() => client.Dispose();

    private static List<TranscriptSegment> Words(JsonElement answer, string property) =>
        answer.TryGetProperty(property, out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Select((word, index) => new TranscriptSegment
            {
                Index = index,
                Text = word[0].GetString() ?? string.Empty,
                Start = TimeSpan.FromSeconds(word[1].GetDouble()),
                End = TimeSpan.FromSeconds(word[2].GetDouble()),
            }).ToList()
            : [];
}

/// <summary>A transcript with the service's second reading of the same sound, taken in pieces.</summary>
internal sealed class SpeechCheckTranscript : SpeechTranscript
{
    /// <summary>Gets the words of the second reading; <see langword="null"/> when the service gave none.</summary>
    public string? HeardPieces { get; init; }
}
