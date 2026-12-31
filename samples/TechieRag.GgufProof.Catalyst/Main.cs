// REQ-RAG-195 / BRD-285: Mac Catalyst proof of the GGUF engine through TechieRag's public calls only.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Foundation;
using TechieRag;
using TechieRag.Embedded;
using TechieRag.Local;
using TechieRag.Models;
using UIKit;

namespace TechieRag.GgufProof.Catalyst;

/// <summary>The app's entry point.</summary>
public static class Application
{
    /// <summary>Starts UIKit with <see cref="AppDelegate"/>.</summary>
    /// <param name="args">Unused.</param>
    public static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));
}

/// <summary>Shows one label in the app's one scene (the UIKit scene lifecycle the 27 SDKs require).</summary>
[Register("SceneDelegate")]
public sealed class SceneDelegate : UIWindowSceneDelegate
{
    /// <inheritdoc />
    public override UIWindow? Window { get; set; }

    /// <inheritdoc />
    public override void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions connectionOptions)
    {
        if (scene is not UIWindowScene windowScene)
        {
            return;
        }

        var controller = new UIViewController();
        controller.View!.BackgroundColor = UIColor.SystemBackground;
        controller.View.AddSubview(new UILabel(new CoreGraphics.CGRect(20, 40, 600, 40)) { Text = "TechieRag GGUF proof running…" });
        Window = new UIWindow(windowScene) { RootViewController = controller };
        Window.MakeKeyAndVisible();
    }
}

/// <summary>Runs the proof in the background, writes the figures and quits.</summary>
[Register("AppDelegate")]
public sealed class AppDelegate : UIApplicationDelegate
{
    /// <inheritdoc />
    public override bool FinishedLaunching(UIApplication application, NSDictionary? launchOptions)
    {
        _ = Task.Run(RunAndQuitAsync);
        return true;
    }

    private static async Task RunAndQuitAsync()
    {
        var output = Environment.GetEnvironmentVariable("TECHIERAG_PROOF_OUT") ?? Path.Combine(Path.GetTempPath(), "gguf-catalyst.json");
        var proof = new Dictionary<string, object?>
        {
            ["date"] = DateTime.UtcNow.ToString("u"),
            ["platform"] = $"Mac Catalyst {RuntimeInformation.OSDescription} {RuntimeInformation.RuntimeIdentifier}",
            ["modelRoot"] = ModelRoot.Current,
        };
        var code = 0;
        try
        {
            await ProveAsync(proof).ConfigureAwait(false);
        }
        catch (Exception failure)
        {
            proof["failure"] = failure.ToString();
            code = 1;
        }

        proof["nativeLibraries"] = Directory.GetFiles(Path.GetDirectoryName(AppContext.BaseDirectory.TrimEnd('/'))!, "libtechierag_llama*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(AppContext.BaseDirectory, f)).ToList();
        proof["peakResidentBytes"] = PeakResidentBytes();
        await File.WriteAllTextAsync(output, JsonSerializer.Serialize(proof, new JsonSerializerOptions { WriteIndented = true })).ConfigureAwait(false);
        Exit(code);
    }

    private static async Task ProveAsync(Dictionary<string, object?> proof)
    {
        var model = LocalModel.FromHuggingFace("Qwen/Qwen2.5-0.5B-Instruct-GGUF", "qwen2.5-0.5b-instruct-q4_k_m.gguf", "9217f5db79a29953eb74d5343926648285ec7e67");
        Task<bool> AcceptOpenLicence(LocalModelTerms terms, CancellationToken cancellationToken) =>
            Task.FromResult(terms.LicenceName is "apache-2.0" or "mit");

        using (var provider = new LocalLlmProvider(new LocalLlmOptions { Model = model, ConfirmTermsAsync = AcceptOpenLicence, Temperature = 0f, MaxTokens = 128 }))
        {
            var load = Stopwatch.StartNew();
            await provider.LoadAsync().ConfigureAwait(false);
            proof["loadSeconds"] = load.Elapsed.TotalSeconds;
            var messages = new List<ChatMessage> { ChatMessage.User("Explain in three sentences why the sky looks blue.") };
            var runs = new List<object>();
            var answer = string.Empty;
            for (var run = 0; run < 3; run++)
            {
                var watch = Stopwatch.StartNew();
                double? first = null;
                var text = new StringBuilder();
                TokenUsage? usage = null;
                await foreach (var item in provider.ChatStreamEventsAsync(messages, new LlmCompletionOptions { Temperature = 0f, MaxTokens = 128 }).ConfigureAwait(false))
                {
                    if (item.Kind == LlmStreamEventKind.TextDelta)
                    {
                        first ??= watch.Elapsed.TotalSeconds;
                        text.Append(item.Text);
                    }
                    else if (item.Kind == LlmStreamEventKind.Completed)
                    {
                        usage = item.Usage;
                    }
                }

                var total = watch.Elapsed.TotalSeconds;
                var tokens = usage?.OutputTokens ?? 0;
                runs.Add(new { FirstTokenSeconds = first, TotalSeconds = total, OutputTokens = tokens, TokensPerSecond = first is { } f && total > f && tokens > 1 ? (tokens - 1) / (total - f) : 0 });
                answer = text.ToString();
            }

            proof["chatRuns"] = runs;
            proof["chatAnswer"] = answer;
        }

        var database = Path.Combine(Path.GetTempPath(), $"gguf-catalyst-{Environment.ProcessId}.db");
        var rag = new TechieRagBuilder()
            .UseEmbedded(EmbeddedModel.BgeM3Int8)
            .UseSqliteVec(database)
            .UseLocalLlm(model, o =>
            {
                o.ConfirmTermsAsync = AcceptOpenLicence;
                o.Temperature = 0f;
                o.MaxTokens = 96;
            })
            .Build();
        await rag.InitializeAsync().ConfigureAwait(false);
        await rag.IngestTextAsync("The Lakeside branch library opens at 9 in the morning and closes at 6 in the evening, Monday to Saturday. It is closed on Sundays.", "library-hours.txt").ConfigureAwait(false);
        await rag.IngestTextAsync("The city swimming pool was repainted blue in March and its water is heated to 28 degrees.", "pool.txt").ConfigureAwait(false);
        await rag.IngestTextAsync("Bus route 14 runs every twenty minutes between the station and the university.", "bus.txt").ConfigureAwait(false);
        var retrieval = Stopwatch.StartNew();
        var response = await rag.AskAsync("When does the Lakeside branch library close on weekdays?", topK: 2).ConfigureAwait(false);
        proof["retrieval"] = new { response.Query, response.Answer, Seconds = retrieval.Elapsed.TotalSeconds };
        (rag as IDisposable)?.Dispose();
        File.Delete(database);
    }

    private static long PeakResidentBytes()
    {
        var usage = new long[18];
        return GetResourceUsage(0, usage) == 0 ? usage[4] : -1;
    }

    [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "getrusage")]
    private static extern int GetResourceUsage(int who, long[] usage);

    [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "exit")]
    private static extern void Exit(int code);
}
