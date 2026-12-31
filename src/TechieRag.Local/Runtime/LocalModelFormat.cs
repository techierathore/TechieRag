namespace TechieRag.Local.Runtime;

/// <summary>
/// The on-disk format a local runtime loads. Internal on purpose: the app picks a model, never a
/// runtime or a format (REQ-RAG-058 / BRD-97).
/// </summary>
/// <remarks>
/// One format per model. ONNX models run on ONNX Runtime GenAI (DECISIONS.md 2026-09-25); a GGUF file runs on
/// llama.cpp, carried in the package (DECISIONS.md 2026-12-29). The format follows from the model the app names.
/// </remarks>
internal enum LocalModelFormat
{
    /// <summary>A folder with <c>genai_config.json</c>, as ONNX Runtime GenAI loads it.</summary>
    OnnxGenAi,

    /// <summary>One GGUF file, as llama.cpp loads it (REQ-RAG-192 / BRD-282).</summary>
    Gguf,

    /// <summary>A scripted format used only by the conformance suite's test runtime.</summary>
    Test
}
