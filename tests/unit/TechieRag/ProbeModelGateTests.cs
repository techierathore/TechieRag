using TechieRag.Embedded;
using TechieRag.Models;
using TechieRag.Probe;
using TechieRag.Tests.Embedding;
using Xunit;

namespace TechieRag.Tests.Unit;

/// <summary>
/// REQ-FN-056, repair job 1 (owner fault 2 of 26 Dec 2026): an offline test launch names every missing
/// model file and refuses before any request. The model host is a stand-in on this machine
/// (<see cref="CountingStandInServer"/>, answering 404), reached through
/// <c>TECHIERAG_MODEL_BASE_URL</c>; the model root is an empty harness folder. No real host is called and
/// nothing is downloaded.
/// </summary>
/// <remarks>
/// The model root, the model mirror variable and the process's loaded-folder record are process-wide,
/// so these tests share the non-parallel <see cref="ModelRootCollection"/> and restore all three.
/// </remarks>
[Collection(ModelRootCollection.Name)]
public sealed class ProbeModelGateTests
{
    /// <summary>
    /// The gated path the probe now takes on an offline test launch: with the model root empty, the gate
    /// throws a message naming every file of the platform model and the folder, and the stand-in
    /// receives zero requests (no download size or progress event is raised either).
    /// </summary>
    [Fact(DisplayName = "REQ-FN-056 OfflineGateNamesFilesWithZeroRequests")]
    public async Task OfflineGateNamesFilesWithZeroRequests()
    {
        using var standIn = new CountingStandInServer();
        var model = EmbeddedModel.PlatformDefault;
        var events = 0;
        await WithEmptyModelRootAsync("gate", standIn, () =>
        {
            void OnSize(object? sender, ModelDownloadSizeEventArgs e) => Interlocked.Increment(ref events);
            ModelDownloadService.Instance.DownloadSizeKnown += OnSize;
            try
            {
                var error = Assert.Throws<ProbeModelMissingException>(() => ProbeModelGate.EnsureOnDisk(model));
                Assert.Equal(model.GetModelDirectory(), error.Directory);
                Assert.Contains(model.GetModelDirectory(), error.Message, StringComparison.Ordinal);
                foreach (var file in model.GetDownloadFiles())
                {
                    Assert.Contains(file.FileName + " (missing)", error.Message, StringComparison.Ordinal);
                }

                Assert.Equal(model.GetDownloadFiles().Count, error.MissingFiles.Count);
                Assert.Contains(ProbeLaunch.AllowModelDownloadSetting, error.Message, StringComparison.Ordinal);
            }
            finally
            {
                ModelDownloadService.Instance.DownloadSizeKnown -= OnSize;
            }

            return Task.CompletedTask;
        });

        await Task.Delay(200);
        Assert.Empty(standIn.Requests);
        Assert.Equal(0, events);
    }

    /// <summary>
    /// The control, the path the probe took before this repair (<c>InitializeAsync</c> straight away):
    /// against the same empty model root and the same stand-in it does send a request for a model file.
    /// This is the example that failed before; the stand-in answers 404, so nothing is downloaded.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-056 UngatedInitializeReachesTheStandIn")]
    public async Task UngatedInitializeReachesTheStandIn()
    {
        using var standIn = new CountingStandInServer();
        await WithEmptyModelRootAsync("control", standIn, async () =>
        {
            using var provider = EmbeddedEmbeddingProvider.CreateDefault();
            await Assert.ThrowsAnyAsync<HttpRequestException>(() => provider.InitializeAsync());
        });

        Assert.NotEmpty(standIn.Requests);
        var first = standIn.Requests.First();
        Assert.Contains(EmbeddedModel.PlatformDefault.GetDownloadFiles().Select(f => f.FileName), name => first.EndsWith("/" + name, StringComparison.Ordinal));
    }

    /// <summary>A file that is present at the wrong size is named with its size; a complete folder passes.</summary>
    [Fact(DisplayName = "REQ-FN-056 OfflineGateNamesShortFiles")]
    public void OfflineGateNamesShortFiles()
    {
        var folder = ScriptHarness.Create("gate-short").Root;
        var files = new List<ModelDownloadFile>
        {
            new("a.onnx", new Uri("http://127.0.0.1:9/a.onnx"), 4),
            new("b.json", new Uri("http://127.0.0.1:9/b.json"), 3)
        };
        File.WriteAllBytes(Path.Combine(folder, "a.onnx"), [1, 2]);

        Assert.Equal(["a.onnx (2 of 4 bytes)", "b.json (missing)"], ProbeModelGate.FindMissing(folder, files));

        File.WriteAllBytes(Path.Combine(folder, "a.onnx"), [1, 2, 3, 4]);
        File.WriteAllBytes(Path.Combine(folder, "b.json"), [1, 2, 3]);
        Assert.Empty(ProbeModelGate.FindMissing(folder, files));
    }

    private static async Task WithEmptyModelRootAsync(string name, CountingStandInServer standIn, Func<Task> body)
    {
        var harness = ScriptHarness.Create("gate-" + name).Root;
        var modelRoot = Path.Combine(harness, "models");
        var legacy = Path.Combine(harness, "legacy");
        Directory.CreateDirectory(modelRoot);
        Directory.CreateDirectory(legacy);
        var previousRoot = ModelRoot.IsOverridden ? ModelRoot.Current : null;
        using var isolated = EmbeddedModel.IsolateLoadedFolders();
        try
        {
            Environment.SetEnvironmentVariable(EmbeddedEmbeddingProvider.ModelBaseUrlEnvironmentVariable, standIn.Address.ToString().TrimEnd('/'));
            ModelRoot.Set(modelRoot);
            EmbeddedModel.LegacyDirectoryOverride = legacy;
            await body();
        }
        finally
        {
            EmbeddedModel.LegacyDirectoryOverride = null;
            ModelRoot.Set(previousRoot);
            // The stand-in's address is the only value this test sets; it is cleared, never read back (test settings rule).
            Environment.SetEnvironmentVariable(EmbeddedEmbeddingProvider.ModelBaseUrlEnvironmentVariable, null);
        }
    }
}
