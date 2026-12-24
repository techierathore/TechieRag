using System.Diagnostics;
using System.Text.Json;
using TechieRag.Media;

// The proof program for TechieRag.Media. It calls only the package's public API.
//   picture <out.png> "<prompt>"
//   video <out.mp4> <seconds> <prompt-file> <picture> [<picture>...] -- <voice> [<voice>...]
//   download <picture|video>
// The Hugging Face token is read from HF_TOKEN or ~/.cache/huggingface/token and handed to the
// generator; it is never printed. Each run ends with one JSON line: file and minutes. Peak memory comes
// from the caller (/usr/bin/time -l): .NET reports no peak working set on macOS.
var tokenFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "huggingface", "token");
var token = Environment.GetEnvironmentVariable("HF_TOKEN") ?? (File.Exists(tokenFile) ? File.ReadAllText(tokenFile).Trim() : null);
var generator = new MediaGenerator(new MediaGeneratorOptions { HuggingFaceToken = token });
var lastLine = string.Empty;
var progress = new Progress<MediaProgress>(p =>
{
    var line = p.Stage == "download"
        ? $"download {p.Completed / 1_000_000_000.0:F1} of {p.Total / 1_000_000_000.0:F1} GB"
        : $"{p.Stage} {p.Completed}/{p.Total}";
    if (line != lastLine)
    {
        lastLine = line;
        Console.WriteLine($"{DateTime.Now:HH:mm:ss} {line}");
    }
});

if (args.Length == 0)
{
    Console.WriteLine("use: picture <out.png> \"<prompt>\" | video <out.mp4> <seconds> <prompt-file> <pictures...> -- <voices...> | download <picture|video>");
    return 2;
}

var watch = Stopwatch.StartNew();
MediaResult? result = null;
switch (args[0])
{
    case "download":
        await generator.EnsureModelAsync(args[1] == "video" ? MediaModel.MiniMaxH3Talking : MediaModel.SdTurbo, progress);
        Console.WriteLine($"ready in {generator.GetModelDirectory(args[1] == "video" ? MediaModel.MiniMaxH3Talking : MediaModel.SdTurbo)}");
        break;
    case "picture":
        result = await generator.GeneratePictureAsync(new PictureRequest { OutputPath = args[1], Prompt = args[2] }, progress);
        break;
    case "video":
        var split = Array.IndexOf(args, "--");
        var pictures = args[4..(split < 0 ? args.Length : split)];
        var voices = split < 0 ? [] : args[(split + 1)..];
        result = await generator.GenerateVideoAsync(new VideoRequest
        {
            OutputPath = args[1],
            Seconds = double.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture),
            Prompt = File.ReadAllText(args[3]),
            Pictures = pictures,
            Voices = voices,
        }, progress);
        break;
    default:
        Console.WriteLine($"unknown command {args[0]}");
        return 2;
}

watch.Stop();
Console.WriteLine(JsonSerializer.Serialize(new
{
    command = args[0],
    file = result?.FilePath,
    generationMinutes = result is null ? (double?)null : Math.Round(result.Elapsed.TotalMinutes, 2),
    totalMinutes = Math.Round(watch.Elapsed.TotalMinutes, 2),
}));
return 0;
