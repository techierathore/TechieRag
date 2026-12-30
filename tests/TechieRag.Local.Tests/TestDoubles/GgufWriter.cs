using System.Text;

namespace TechieRag.Local.Tests.TestDoubles;

/// <summary>
/// REQ-RAG-192: writes a small GGUF v3 file with chosen header values and no tensors, so the header reader, the
/// download path and the adapter checks are tested without a real model.
/// </summary>
internal static class GgufWriter
{
    private const uint TypeUInt32 = 4;
    private const uint TypeString = 8;
    private const uint TypeArray = 9;

    /// <summary>Builds the bytes of a GGUF file.</summary>
    /// <param name="architecture">The value of <c>general.architecture</c>.</param>
    /// <param name="numbers">Architecture keys (without the architecture prefix) and their 32-bit values.</param>
    /// <param name="strings">Other string keys (full names) and their values.</param>
    /// <param name="tokenCount">The length of a <c>tokenizer.ggml.tokens</c> string array the reader must skip.</param>
    /// <param name="padding">Extra bytes after the header, standing in for tensor data.</param>
    /// <returns>The file's bytes.</returns>
    public static byte[] Build(
        string architecture,
        IReadOnlyDictionary<string, uint> numbers,
        IReadOnlyDictionary<string, string>? strings = null,
        int tokenCount = 3,
        int padding = 4096)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        var extra = strings ?? new Dictionary<string, string>();
        writer.Write("GGUF"u8.ToArray());
        writer.Write(3u);
        writer.Write(0UL);
        writer.Write((ulong)(1 + numbers.Count + extra.Count + 1));
        WriteString(writer, "general.architecture");
        writer.Write(TypeString);
        WriteString(writer, architecture);
        WriteString(writer, "tokenizer.ggml.tokens");
        writer.Write(TypeArray);
        writer.Write(TypeString);
        writer.Write((ulong)tokenCount);
        for (var i = 0; i < tokenCount; i++)
        {
            WriteString(writer, $"token-{i}");
        }

        foreach (var (key, value) in numbers)
        {
            WriteString(writer, $"{architecture}.{key}");
            writer.Write(TypeUInt32);
            writer.Write(value);
        }

        foreach (var (key, value) in extra)
        {
            WriteString(writer, key);
            writer.Write(TypeString);
            WriteString(writer, value);
        }

        writer.Write(new byte[padding]);
        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>A Qwen2-shaped model header: 32,768 tokens, 24 layers, 2 key/value heads of 64, a chat template.</summary>
    /// <returns>The file's bytes.</returns>
    public static byte[] Qwen2Like() => Build(
        "qwen2",
        new Dictionary<string, uint>
        {
            ["context_length"] = 32_768,
            ["block_count"] = 24,
            ["embedding_length"] = 896,
            ["attention.head_count"] = 14,
            ["attention.head_count_kv"] = 2,
        },
        new Dictionary<string, string> { ["tokenizer.chat_template"] = "{{ messages }}" });

    /// <summary>A LoRA adapter header (<c>general.type</c> = adapter).</summary>
    /// <returns>The file's bytes.</returns>
    public static byte[] Adapter() => Build(
        "llama",
        new Dictionary<string, uint>(),
        new Dictionary<string, string> { ["general.type"] = "adapter", ["adapter.type"] = "lora" });

    private static void WriteString(BinaryWriter writer, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        writer.Write((ulong)bytes.Length);
        writer.Write(bytes);
    }
}
