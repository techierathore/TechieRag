using System.Text.Json;

namespace TechieRag.Llm;

/// <summary>
/// Recognises a call the service stopped at its output limit, and a tool call whose arguments were cut off
/// there (REQ-RAG-176, Chatur TR-RAG-010).
/// </summary>
internal static class OutputLimit
{
    /// <summary>Gets whether a finish reason says the output limit was hit.</summary>
    /// <param name="finishReason">The finish reason as the provider reported it.</param>
    /// <returns>True for <c>length</c> (OpenAI-style services, the Responses API, Ollama) and
    /// <c>max_tokens</c> (Anthropic, Gemini), in any case.</returns>
    public static bool IsReached(string? finishReason) =>
        string.Equals(finishReason, "length", StringComparison.OrdinalIgnoreCase)
        || string.Equals(finishReason, "max_tokens", StringComparison.OrdinalIgnoreCase);

    /// <summary>Gets whether a tool call's argument text is one whole JSON value.</summary>
    /// <param name="argumentsJson">The assembled argument text.</param>
    /// <returns>False when the text stops part-way through.</returns>
    public static bool IsWholeJson(string argumentsJson)
    {
        try
        {
            using var document = JsonDocument.Parse(argumentsJson);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
