using TechieRag.Embedded;
using TechieRag.Local;
using TechieRag.Models;

namespace TechieRag.Probe;

/// <summary>
/// The probe's one screen: what will run, the button, the download line, the top result and the
/// timings (REQ-FN-056). Every control carries an <c>AutomationId</c> so native automation (Windows
/// UI Automation, Appium on Android, iOS and Mac Catalyst) drives it element by element.
/// </summary>
/// <remarks>
/// <para>A test launch (<see cref="ProbeLaunch.IsTestLaunch"/>) claims its own launch folder before
/// anything touches TechieRag and moves the model root, data root, database and result file into it; a
/// refused launch (bad launch settings, or a refused folder) shows <c>FAIL launch folder: …</c> and writes
/// no file anywhere (repair job 1, 26 Dec 2026).</para>
/// <para>The launch settings come from the probe's embedded <c>appsettings.json</c>
/// (<see cref="ProbeLaunch"/>), never from the process environment (repair 1226-b). When Android hands
/// the activity a new intent in the same process, <see cref="ProbeLaunch.Applied"/> makes this page work
/// the launch out again: a new folder, the new permissions, and the auto-run that intent asked for.</para>
/// </remarks>
public sealed class MainPage : ContentPage
{
    private readonly ProbeRunner runner;
    private readonly Button runButton;
    private readonly Label statusLabel;
    private readonly Label downloadLabel;
    private readonly Label topResultLabel;
    private readonly Label timingsLabel;
    private readonly Label resultLineLabel;
    private readonly LocalProbeRunner localRunner;
    private readonly Button generateButton;
    private readonly Label generateStatusLabel;
    private readonly Label generatedSentenceLabel;
    private readonly Label generationTimingsLabel;
    private readonly EventHandler launchApplied;
    private ProbeLaunchFolder? launchFolder;
    private string? launchRefusal;
    private string? localDeclineReason;
    private bool autoRunDone;

    /// <summary>Builds the page.</summary>
    /// <param name="runner">The action the button runs.</param>
    public MainPage(ProbeRunner runner)
    {
        this.runner = runner;
        Title = "TechieRag Probe";

        // Repair job 1 (26 Dec 2026): first, before any TechieRag call reads the model or data root.
        (launchFolder, launchRefusal) = OpenLaunchFolder();

        var model = EmbeddedModel.PlatformDefault;
        runButton = new Button { Text = "Embed, store, search", AutomationId = "RunEmbedButton" };
        runButton.Clicked += async (_, _) => await RunAsync();

        statusLabel = new Label { Text = "Ready", AutomationId = "StatusLabel", FontAttributes = FontAttributes.Bold };
        downloadLabel = new Label { Text = model.IsDownloaded() ? "Model on disk" : $"First run downloads {model.DownloadSize}", AutomationId = "DownloadLabel" };
        topResultLabel = new Label { Text = "Top result: —", AutomationId = "TopResultLabel" };
        timingsLabel = new Label { Text = "Timings: —", AutomationId = "TimingsLabel" };
        resultLineLabel = new Label { Text = string.Empty, AutomationId = "ResultLineLabel", FontSize = 11 };

        // REQ-FN-059 / BRD-106: the second button, local-model generation, with its own result labels.
        localRunner = new LocalProbeRunner(ConfirmTermsAsync);
        generateButton = new Button { Text = "Generate one sentence", AutomationId = "RunGenerateButton" };
        generateButton.Clicked += async (_, _) => await GenerateAsync();
        generateStatusLabel = new Label { Text = $"Local model: {LocalProbeRunner.Model}", AutomationId = "GenerateStatusLabel" };
        generatedSentenceLabel = new Label { Text = "Sentence: —", AutomationId = "GeneratedSentenceLabel" };
        generationTimingsLabel = new Label { Text = "Generation: —", AutomationId = "GenerationTimingsLabel" };

        var actions = new VerticalStackLayout { Spacing = 8, AutomationId = "ActionsPanel", Children = { runButton, generateButton } };

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(20),
                Spacing = 12,
                Children =
                {
                    new Label { Text = "TechieRag Probe", FontSize = 24, FontAttributes = FontAttributes.Bold, AutomationId = "TitleLabel" },
                    new Label { Text = $"Platform: {DeviceInfo.Current.Platform} {DeviceInfo.Current.VersionString}", AutomationId = "PlatformLabel" },
                    new Label { Text = $"Model: {model}", AutomationId = "ModelLabel" },
                    actions,
                    statusLabel,
                    topResultLabel,
                    timingsLabel,
                    downloadLabel,
                    generateStatusLabel,
                    generatedSentenceLabel,
                    generationTimingsLabel,

                    // The long paths last, so the result and timings stay on a phone's first screen.
                    new Label { Text = $"Model root: {ModelRoot.Current}", AutomationId = "ModelRootLabel", FontSize = 11 },
                    resultLineLabel
                }
            }
        };

        var downloads = ModelDownloadService.Instance;
        downloads.DownloadSizeKnown += (_, e) =>
            MainThread.BeginInvokeOnMainThread(() => downloadLabel.Text = $"Downloading {e.ModelName}: {e.DisplaySize}");
        downloads.ProgressChanged += (_, p) =>
        {
            if (p.Status == ModelDownloadStatus.Downloading)
            {
                var percent = p.OverallBytesProgressPercent;
                MainThread.BeginInvokeOnMainThread(() => downloadLabel.Text = $"Downloading {p.ModelName}: {percent}% of {ModelDownloadService.FormatBytes(p.TotalBytes)}");
            }
        };

        ShowRefusal();

        // Android: a new intent in the same process replaces the launch decision; the page on screen
        // works it out again (subscribed only while it appears, so a replaced page never runs).
        launchApplied = (_, _) => MainThread.BeginInvokeOnMainThread(async () => await RelaunchAsync());
    }

    /// <inheritdoc/>
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        ProbeLaunch.Applied -= launchApplied;
        ProbeLaunch.Applied += launchApplied;
        if (autoRunDone || launchRefusal is not null)
        {
            return;
        }

        autoRunDone = true;
        await AutoRunAsync();
    }

    /// <inheritdoc/>
    protected override void OnDisappearing()
    {
        ProbeLaunch.Applied -= launchApplied;
        base.OnDisappearing();
    }

    /// <summary>Presses the buttons the current launch asked for.</summary>
    private async Task AutoRunAsync()
    {
        if (ProbeLaunch.AutoRun)
        {
            await RunAsync();
        }

        if (ProbeLaunch.AutoRunLocal)
        {
            await GenerateAsync();
        }
    }

    /// <summary>
    /// Works the launch out again after <see cref="ProbeLaunch.Apply"/> replaced it (an Android intent
    /// in the same process): nothing the previous launch was allowed is kept.
    /// </summary>
    private async Task RelaunchAsync()
    {
        (launchFolder, launchRefusal) = OpenLaunchFolder();
        runButton.IsEnabled = launchRefusal is null;
        generateButton.IsEnabled = launchRefusal is null;
        if (launchRefusal is not null)
        {
            ShowRefusal();
            return;
        }

        statusLabel.Text = "Ready";
        autoRunDone = true;
        await AutoRunAsync();
    }

    /// <summary>A refused launch runs nothing and writes nothing: the screen and the console say why.</summary>
    private void ShowRefusal()
    {
        if (launchRefusal is null)
        {
            return;
        }

        runButton.IsEnabled = false;
        generateButton.IsEnabled = false;
        statusLabel.Text = "FAIL launch folder: " + launchRefusal;
        resultLineLabel.Text = statusLabel.Text;
        Console.WriteLine(ProbeLaunch.ResultPrefix + " " + statusLabel.Text);
    }

    /// <summary>
    /// Claims a test launch's own folder and points the model root and data root into it; a manual
    /// launch returns neither a folder nor a refusal. Refused launch settings return their reason before
    /// anything is written.
    /// </summary>
    /// <returns>The claimed folder, or the refusal's reason.</returns>
    private static (ProbeLaunchFolder? Folder, string? Refusal) OpenLaunchFolder()
    {
        // Android: the emulator's app sandbox is device storage, not the host's tests/.artifacts, so each
        // launch gets a fresh uniquely named folder of its own under the app's data folder. The other
        // heads bind the settings' LaunchFolder to this project's own tests/.artifacts.
        var start = ProbeLaunch.OpenStorage(
            ProbeLaunch.Current,
            FileSystem.AppDataDirectory,
            [FileSystem.AppDataDirectory, ModelRoot.DefaultPath, DataRoot.DefaultPath]);
        if (start.Folder is not null)
        {
            ModelRoot.Set(start.Folder.ModelFolder);
            DataRoot.Set(start.Folder.DataFolder);
        }
        else if (start.UsesAppStorage)
        {
            // A manual launch after an earlier test launch in the same process: back to the app's own roots.
            ModelRoot.Set(null);
            DataRoot.Set(null);
        }

        return (start.Folder, start.Refusal);
    }

    private async Task RunAsync()
    {
        if (launchRefusal is not null || (ProbeLaunch.IsTestLaunch && launchFolder is null))
        {
            return;
        }

        runButton.IsEnabled = false;
        statusLabel.Text = "Running";
        try
        {
            var databaseFolder = launchFolder?.DatabaseFolder ?? FileSystem.AppDataDirectory;
            var result = await Task.Run(() => runner.RunAsync(databaseFolder, ProbeLaunch.IsOfflineTestLaunch));
            downloadLabel.Text = "Model on disk: " + result.ModelDirectory;
            topResultLabel.Text = $"Top result: {result.TopResult} (score {result.TopScore:F3})";
            timingsLabel.Text = "Timings: " + result.Timings;
            resultLineLabel.Text = result.ToLine();
            statusLabel.Text = "Done";
            Report(result.ToLine());
        }
        catch (Exception exception)
        {
            statusLabel.Text = "Error: " + exception.Message;
            resultLineLabel.Text = "FAIL " + exception.GetType().Name + ": " + exception.Message;
            Report(resultLineLabel.Text);

            // The full stack goes to the console (logcat, the simulator log) for whoever reads the run.
            Console.WriteLine(exception.ToString());
        }
        finally
        {
            runButton.IsEnabled = true;
        }
    }

    private async Task GenerateAsync()
    {
        if (launchRefusal is not null || (ProbeLaunch.IsTestLaunch && launchFolder is null))
        {
            return;
        }

        generateButton.IsEnabled = false;
        generateStatusLabel.Text = "Generating";
        try
        {
            var result = await Task.Run(() => localRunner.RunAsync());
            generatedSentenceLabel.Text = "Sentence: " + result.Sentence;
            generationTimingsLabel.Text = "Generation: " + result.Timings;
            generateStatusLabel.Text = "Done: " + result.ModelName;
            resultLineLabel.Text = result.ToLine();
            Report(result.ToLine());
        }
        catch (Exception exception)
        {
            var message = localDeclineReason ?? exception.Message;
            generateStatusLabel.Text = "Error: " + message;
            resultLineLabel.Text = "FAIL generate " + exception.GetType().Name + ": " + message;
            Report(resultLineLabel.Text);
            Console.WriteLine(exception.ToString());
        }
        finally
        {
            generateButton.IsEnabled = true;
        }
    }

    /// <summary>
    /// Shows the local model's licence before its one-time download (REQ-RAG-062). An offline test
    /// launch declines without asking, so no request is made: the library asks for the terms before its
    /// first request. The public API gives the missing byte count, not the file names.
    /// </summary>
    private Task<bool> ConfirmTermsAsync(LocalModelTerms terms, CancellationToken cancellationToken)
    {
        if (ProbeLaunch.IsOfflineTestLaunch)
        {
            localDeclineReason = $"offline test launch: {terms.DisplayName} is missing {ModelDownloadService.FormatBytes(terms.DownloadBytes)} ({terms.DownloadBytes} bytes) under {ModelRoot.Current}. "
                + $"Nothing was requested. Set {ProbeLaunch.AllowModelDownloadSetting} to true in appsettings.json (Android: and start with --ez allowdownload true) to allow the download.";
            return Task.FromResult(false);
        }

        return MainThread.InvokeOnMainThreadAsync(() => DisplayAlertAsync(
            "Download " + terms.DisplayName,
            $"This downloads {ModelDownloadService.FormatBytes(terms.DownloadBytes)} once and is licensed {terms.LicenceName}: {terms.TermsUrl}. Accept the terms?",
            "Accept",
            "Decline"));
    }

    private void Report(string line)
    {
        Console.WriteLine(ProbeLaunch.ResultPrefix + " " + line);
        if (launchFolder is null && !ProbeLaunch.Current.IsManualLaunch)
        {
            // A test launch without its own folder writes nowhere.
            return;
        }

        try
        {
            // A test launch writes into its own launch folder; only a manual launch keeps the app data folder.
            File.WriteAllText(launchFolder?.ResultFile ?? Path.Combine(FileSystem.AppDataDirectory, "probe-result.txt"), line + Environment.NewLine);
        }
        catch (IOException)
        {
            // The on-screen line is the result; the file is a convenience for unattended runs.
        }
    }
}
