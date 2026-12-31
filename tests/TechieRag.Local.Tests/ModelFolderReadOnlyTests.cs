using System.Security.Cryptography;
using TechieRag.Local.Runtime;
using Xunit;

namespace TechieRag.Local.Tests;

/// <summary>
/// REQ-RAG-205 (Kal TR-RAG-005): loading a model whose files are already verified leaves its folder unchanged; the mark
/// <c>.techierag-verified</c> is written only when a file had to be checked.
/// </summary>
public sealed class ModelFolderReadOnlyTests : IDisposable
{
    private static readonly DateTime LongAgo = new(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly string directory = Path.Combine(Path.GetTempPath(), "techierag-local-tests", Guid.NewGuid().ToString("N"));
    private readonly byte[] first = RandomNumberGenerator.GetBytes(100_000);
    private readonly byte[] second = RandomNumberGenerator.GetBytes(30_000);

    /// <summary>Creates the folder with both files.</summary>
    public ModelFolderReadOnlyTests()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(Path.Combine(directory, "first.bin"), first);
        File.WriteAllBytes(Path.Combine(directory, "second.bin"), second);
    }

    /// <inheritdoc/>
    public void Dispose() => Directory.Delete(directory, recursive: true);

    /// <summary>
    /// The second load of a verified folder (the check every load makes) writes nothing: the mark keeps its time and its
    /// text, and no file in the folder changes. Before the repair the mark was written again on every load.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-205 VerifiedFolderIsNotWritten")]
    public async Task VerifiedFolderIsNotWritten()
    {
        var variant = Variant();
        await LocalModelStore.VerifyAsync(directory, variant, CancellationToken.None);
        var mark = Path.Combine(directory, LocalModelStore.VerifiedMarkerFileName);
        File.SetLastWriteTimeUtc(mark, LongAgo);
        var text = File.ReadAllText(mark);
        var before = Snapshot();

        await LocalModelStore.VerifyAsync(directory, variant, CancellationToken.None);
        await LocalModelStore.Shared.EnsureAsync(Model(variant), variant, directory, new LocalLlmOptions(), null, CancellationToken.None);

        Assert.Equal(LongAgo, File.GetLastWriteTimeUtc(mark));
        Assert.Equal(text, File.ReadAllText(mark));
        Assert.Equal(before, Snapshot());
    }

    /// <summary>A folder with no mark, or a file the mark does not vouch for, is checked and the mark is written, as before.</summary>
    [Fact(DisplayName = "REQ-RAG-205 UncheckedFileIsStillMarked")]
    public async Task UncheckedFileIsStillMarked()
    {
        var mark = Path.Combine(directory, LocalModelStore.VerifiedMarkerFileName);
        await LocalModelStore.VerifyAsync(directory, Variant(firstOnly: true), CancellationToken.None);
        Assert.DoesNotContain("second.bin", File.ReadAllText(mark), StringComparison.Ordinal);
        File.SetLastWriteTimeUtc(mark, LongAgo);

        await LocalModelStore.VerifyAsync(directory, Variant(), CancellationToken.None);

        Assert.NotEqual(LongAgo, File.GetLastWriteTimeUtc(mark));
        Assert.Contains("second.bin", File.ReadAllText(mark), StringComparison.Ordinal);
    }

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static LocalModel Model(LocalModelVariant variant) => new(
        "read-only-" + Guid.NewGuid().ToString("N")[..8], "Read-only test model", "MIT", null, LocalChatTemplate.ChatMl,
        contextLength: 4_096, kvBytesPerToken: 1_024, runsOnPhones: true, variants: [variant]);

    private LocalModelVariant Variant(bool firstOnly = false) => new(
        LocalModelFormat.Test,
        "read-only-model",
        null,
        firstOnly
            ? [new LocalModelFileSpec("first.bin", "first.bin", first.Length, Sha(first))]
            : [
                new LocalModelFileSpec("first.bin", "first.bin", first.Length, Sha(first)),
                new LocalModelFileSpec("second.bin", "second.bin", second.Length, Sha(second)),
            ]);

    private string Snapshot() => string.Join('\n', new DirectoryInfo(directory)
        .EnumerateFiles("*", SearchOption.AllDirectories)
        .OrderBy(f => f.Name, StringComparer.Ordinal)
        .Select(f => $"{f.Name} {f.Length} {f.LastWriteTimeUtc.Ticks}"));
}
