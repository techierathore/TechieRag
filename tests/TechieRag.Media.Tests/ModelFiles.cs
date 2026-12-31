using System.Text.Json;

namespace TechieRag.Media.Tests;

/// <summary>
/// A proof run downloads nothing (owner, 25 Dec 2026): the model files must be on the disk, and a missing one ends
/// the run with its name.
/// </summary>
internal static class ModelFiles
{
    /// <summary>Gets the required files of a built-in model that are not on the disk.</summary>
    public static List<string> Missing(MediaModel model, string? modelRoot = null)
    {
        var folder = model.GetDirectory(modelRoot);
        var required = new List<string>();
        if (model.Kind == MediaModelKind.Picture)
        {
            required.Add(model.Folders[0]);
        }
        else
        {
            required.AddRange(["FL2VA/tokenizer/tokenizer.json", "Ref2VA/tokenizer/tokenizer.json"]);
            foreach (var part in new[] { "FL2VA", "Ref2VA" })
            {
                required.AddRange([$"{part}/video_vae/source/model.safetensors", $"{part}/audio_vae/model.safetensors"]);
            }

            foreach (var sharded in new[] { "FL2VA/text_encoder", "Ref2VA/text_encoder", "Ref2VA/transformer" })
            {
                var index = $"{sharded}/model.safetensors.index.json";
                required.Add(index);
                var path = Path.Combine(folder, index);
                if (File.Exists(path))
                {
                    using var document = JsonDocument.Parse(File.ReadAllText(path));
                    required.AddRange(document.RootElement.GetProperty("weight_map").EnumerateObject()
                        .Select(t => $"{sharded}/{t.Value.GetString()}").Distinct());
                }
            }
        }

        return required.Where(f => !File.Exists(Path.Combine(folder, f))).ToList();
    }
}

/// <summary>Lets the hub be asked what a model holds, and refuses any file download, naming the file.</summary>
internal sealed class NoDownloadHandler() : DelegatingHandler(new SocketsHttpHandler())
{
    /// <inheritdoc/>
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        request.RequestUri!.AbsolutePath.Contains("/resolve/", StringComparison.Ordinal)
            ? throw new InvalidOperationException($"A required model file is missing and nothing may be downloaded: {request.RequestUri.AbsolutePath}")
            : base.SendAsync(request, cancellationToken);
}
