using System.Text;

namespace TechieRag.Local.Runtime;

/// <summary>
/// The figures TechieRag reads from a GGUF file's header before the engine loads it: the context length and the
/// size of the context cache per token, for the memory check (REQ-RAG-058 / BRD-97, BRD-99).
/// </summary>
/// <param name="Architecture">The model's architecture, for example <c>qwen2</c>.</param>
/// <param name="ContextLength">The longest context the model was trained on, in tokens; 0 when the header does not say.</param>
/// <param name="KvBytesPerToken">The context cache per token in bytes (keys and values in 16-bit floats); 0 when not known.</param>
/// <param name="HasChatTemplate">Whether the file carries a chat template.</param>
/// <param name="IsAdapter">Whether the file is a LoRA adapter rather than a model.</param>
internal sealed record GgufHeader(string Architecture, int ContextLength, long KvBytesPerToken, bool HasChatTemplate, bool IsAdapter)
{
    private const uint Magic = 0x46554747; // "GGUF", little-endian
    private const int MaxKeyValues = 1_000_000;
    private const long MaxStringBytes = 64L * 1024 * 1024;

    /// <summary>Reads a GGUF file's header; tensor data is never read.</summary>
    /// <param name="path">The GGUF file.</param>
    /// <returns>The figures read.</returns>
    /// <exception cref="InvalidDataException">The file is not GGUF version 2 or 3, or its header is damaged.</exception>
    public static GgufHeader Read(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
        using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: false);
        if (stream.Length < 24 || reader.ReadUInt32() != Magic)
        {
            throw new InvalidDataException($"'{Path.GetFileName(path)}' is not a GGUF file.");
        }

        var version = reader.ReadUInt32();
        if (version is not (2 or 3))
        {
            throw new InvalidDataException($"'{Path.GetFileName(path)}' is GGUF version {version}; versions 2 and 3 are read.");
        }

        reader.ReadUInt64(); // tensor count
        var count = reader.ReadUInt64();
        if (count > MaxKeyValues)
        {
            throw new InvalidDataException($"'{Path.GetFileName(path)}' claims {count} header values.");
        }

        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        for (ulong i = 0; i < count; i++)
        {
            var key = ReadString(reader);
            var type = reader.ReadUInt32();
            values[key] = ReadValue(reader, type, keep: true);
        }

        var architecture = values.TryGetValue("general.architecture", out var arch) && arch is string a ? a : string.Empty;
        long Number(string name) =>
            values.TryGetValue($"{architecture}.{name}", out var value) && value is long n ? n : 0;

        var contextLength = (int)Math.Clamp(Number("context_length"), 0, int.MaxValue);
        var layers = Number("block_count");
        var embedding = Number("embedding_length");
        var heads = Number("attention.head_count");
        var kvHeads = Number("attention.head_count_kv");
        if (kvHeads == 0)
        {
            kvHeads = heads;
        }

        var keyLength = Number("attention.key_length");
        var valueLength = Number("attention.value_length");
        var headSize = heads > 0 ? embedding / heads : 0;
        keyLength = keyLength > 0 ? keyLength : headSize;
        valueLength = valueLength > 0 ? valueLength : headSize;
        var kvBytesPerToken = layers * kvHeads * (keyLength + valueLength) * sizeof(ushort);
        var isAdapter = values.TryGetValue("general.type", out var kind) && kind is string k
            && string.Equals(k, "adapter", StringComparison.OrdinalIgnoreCase);
        return new GgufHeader(architecture, contextLength, Math.Max(0, kvBytesPerToken), values.ContainsKey("tokenizer.chat_template"), isAdapter);
    }

    private static string ReadString(BinaryReader reader)
    {
        var length = reader.ReadUInt64();
        if (length > MaxStringBytes)
        {
            throw new InvalidDataException($"A GGUF header string claims {length} bytes.");
        }

        return Encoding.UTF8.GetString(reader.ReadBytes((int)length));
    }

    private static object? ReadValue(BinaryReader reader, uint type, bool keep)
    {
        switch (type)
        {
            case 0: return (long)reader.ReadByte();
            case 1: return (long)reader.ReadSByte();
            case 2: return (long)reader.ReadUInt16();
            case 3: return (long)reader.ReadInt16();
            case 4: return (long)reader.ReadUInt32();
            case 5: return (long)reader.ReadInt32();
            case 6: return (double)reader.ReadSingle();
            case 7: return reader.ReadByte() != 0;
            case 8:
                if (keep)
                {
                    return ReadString(reader);
                }

                // An array of strings (a vocabulary of 150,000 tokens) is skipped, not read.
                var skip = reader.ReadUInt64();
                if (skip > MaxStringBytes)
                {
                    throw new InvalidDataException($"A GGUF header string claims {skip} bytes.");
                }

                reader.BaseStream.Seek((long)skip, SeekOrigin.Current);
                return null;
            case 9:
                var itemType = reader.ReadUInt32();
                var items = reader.ReadUInt64();
                for (ulong i = 0; i < items; i++)
                {
                    ReadValue(reader, itemType, keep: false);
                }

                return null;
            case 10: return (long)reader.ReadUInt64();
            case 11: return reader.ReadInt64();
            case 12: return reader.ReadDouble();
            default: throw new InvalidDataException($"Unknown GGUF value type {type}.");
        }
    }
}
