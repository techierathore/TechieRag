using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TechieRag.Web;

namespace TechieRag.Media;

/// <summary>
/// Downloads a media model's files from Hugging Face into its folder: resumable, SHA-256 checked, several files
/// at once, signed in when a token is given, and each identical file fetched once.
/// </summary>
/// <remarks>
/// <para><b>The token.</b> It goes only in the <c>Authorization</c> header of requests to the hub's own address.
/// .NET drops that header when a download is redirected to the content store on another host.</para>
/// <para><b>Identical files.</b> Files with the same content id are downloaded once and hard-linked to their
/// other paths (MiniMax H3's FL2VA and Ref2VA folders share 78 GB of encoders and decoders).</para>
/// <para><b>Nothing sent when in place</b> (REQ-RAG-203, TrStudio TR-RAG-013). Before asking the hub, the folder is checked
/// against a kept file list: for a built-in model at its pinned revision the list this version carries
/// (<see cref="KnownModelFiles"/>) decides; for any other model, the one written beside the files after a complete
/// download (<see cref="KeptListFileName"/>), trusted only when its checksum shows it whole. When every file is there at
/// its size, nothing is requested. Otherwise the hub's own list is fetched, as before.</para>
/// <para><b>Guarded.</b> Requests go through the connect-time private-address guard every outbound call of the
/// library uses.</para>
/// </remarks>
internal sealed class HuggingFaceDownloader
{
    /// <summary>Hugging Face's address.</summary>
    internal static readonly Uri DefaultBaseAddress = new("https://huggingface.co/");

    /// <summary>The file a complete download leaves in the model folder: the model's file list, for the next run (REQ-RAG-203).</summary>
    internal const string KeptListFileName = ".techierag-files.json";

    private const int BufferSize = 1 << 20;

    private readonly HttpClient httpClient;
    private readonly Uri baseAddress;
    private readonly string? token;
    private readonly int parallelDownloads;

    /// <summary>Creates a downloader.</summary>
    /// <param name="handler">The HTTP handler; <see langword="null"/> uses the guarded handler.</param>
    /// <param name="baseAddress">The hub's address; <see langword="null"/> uses huggingface.co.</param>
    /// <param name="token">The access token, or <see langword="null"/>.</param>
    /// <param name="parallelDownloads">How many files download at once.</param>
    public HuggingFaceDownloader(HttpMessageHandler? handler, Uri? baseAddress, string? token, int parallelDownloads)
    {
        httpClient = new HttpClient(handler ?? HttpWebContentFetcher.CreateGuardedHandler(), disposeHandler: handler is null)
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
        httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("TechieRag/1.0 (+https://github.com/techierathore/TechieRag)");
        this.baseAddress = baseAddress ?? DefaultBaseAddress;
        this.token = string.IsNullOrWhiteSpace(token) ? null : token.Trim();
        this.parallelDownloads = Math.Max(1, parallelDownloads);
    }

    /// <summary>Lists the model's files that its <see cref="MediaModel.Folders"/> select.</summary>
    /// <param name="model">The model.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The selected files.</returns>
    /// <exception cref="HttpRequestException">The hub refused the listing (a gated model without a token).</exception>
    public async Task<IReadOnlyList<HuggingFaceFile>> ListAsync(MediaModel model, CancellationToken cancellationToken)
    {
        var files = new List<HuggingFaceFile>();
        Uri? next = new(baseAddress, $"api/models/{model.Repository}/tree/{Uri.EscapeDataString(model.Revision)}?recursive=1");
        while (next is not null)
        {
            using var request = CreateRequest(next);
            using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
            foreach (var entry in document.RootElement.EnumerateArray())
            {
                if (entry.GetProperty("type").GetString() != "file")
                {
                    continue;
                }

                var path = entry.GetProperty("path").GetString() ?? string.Empty;
                if (!IsSelected(model, path))
                {
                    continue;
                }

                string? sha256 = null;
                if (entry.TryGetProperty("lfs", out var lfs) && lfs.TryGetProperty("oid", out var lfsOid))
                {
                    sha256 = lfsOid.GetString();
                }

                files.Add(new HuggingFaceFile(path, entry.GetProperty("size").GetInt64(), sha256, sha256 ?? entry.GetProperty("oid").GetString() ?? path));
            }

            next = NextPage(response);
        }

        return files;
    }

    /// <summary>Downloads whatever files of the model are missing into its folder.</summary>
    /// <param name="model">The model.</param>
    /// <param name="directory">The model's folder.</param>
    /// <param name="progress">Receives <c>download</c> reports in bytes; may be <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels; a partial file is kept for resuming.</param>
    /// <returns>A task that completes when every file is in place.</returns>
    /// <exception cref="HttpRequestException">The hub refused a file.</exception>
    /// <exception cref="InvalidDataException">A downloaded file's size or SHA-256 does not match.</exception>
    public async Task DownloadAsync(MediaModel model, string directory, IProgress<MediaProgress>? progress, CancellationToken cancellationToken)
    {
        if (IsInPlace(model, directory))
        {
            // The same two reports a complete folder gave when the hub was asked first: nothing to fetch.
            progress?.Report(new MediaProgress("download", 0, 0));
            progress?.Report(new MediaProgress("download", 0, 0));
            return;
        }

        var files = await ListAsync(model, cancellationToken).ConfigureAwait(false);
        if (files.Count == 0)
        {
            throw new InvalidDataException($"Hugging Face lists no files for {model.Repository} under the selected folders.");
        }

        var groups = files.GroupBy(f => f.Oid).Select(g => g.ToList()).ToList();
        var pending = groups.Select(g => g[0]).Where(f => !IsComplete(directory, f)).ToList();
        var total = pending.Sum(f => f.Size);
        long done = pending.Sum(f => PartialLength(directory, f));
        progress?.Report(new MediaProgress("download", done, total));

        using var gate = new SemaphoreSlim(parallelDownloads);
        var tasks = pending.Select(async file =>
        {
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await DownloadFileAsync(model, directory, file, bytes =>
                {
                    var now = Interlocked.Add(ref done, bytes);
                    progress?.Report(new MediaProgress("download", now, total, file.Path));
                }, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                gate.Release();
            }
        });
        await Task.WhenAll(tasks).ConfigureAwait(false);

        foreach (var group in groups.Where(g => g.Count > 1))
        {
            var source = LocalPath(directory, group[0]);
            foreach (var copy in group.Skip(1))
            {
                var target = LocalPath(directory, copy);
                if (File.Exists(target) && new FileInfo(target).Length == copy.Size)
                {
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Delete(target);
                LinkOrCopy(source, target);
            }
        }

        Keep(model, directory, files);
        progress?.Report(new MediaProgress("download", total, total));
    }

    /// <summary>
    /// REQ-RAG-201 / BRD-291: reports each selected file's size, state and missing bytes, and what a download would
    /// still fetch, from the hub's file list (metadata only) and the folder's file lengths. No file content is
    /// requested, read or hashed, so a file present at its size is not thereby verified.
    /// </summary>
    /// <param name="model">The model.</param>
    /// <param name="directory">The model's folder.</param>
    /// <param name="cancellationToken">Cancels the listing.</param>
    /// <returns>The status.</returns>
    /// <exception cref="HttpRequestException">The hub refused the listing (a gated model without a token).</exception>
    public async Task<MediaModelStatus> GetStatusAsync(MediaModel model, string directory, CancellationToken cancellationToken)
    {
        var files = await ListAsync(model, cancellationToken).ConfigureAwait(false);
        var statuses = files.Select(file =>
        {
            if (IsComplete(directory, file))
            {
                return new MediaModelFileStatus(file.Path, file.Size, MediaModelFileState.PresentBySize, file.Size, 0, file.Sha256);
            }

            // A part longer than the listed size is deleted by DownloadFileAsync, which starts again: none of it counts.
            var part = new FileInfo(LocalPath(directory, file) + ".part");
            var state = part.Exists ? MediaModelFileState.Partial : MediaModelFileState.Missing;
            var kept = part.Exists && part.Length <= file.Size ? part.Length : 0;
            return new MediaModelFileStatus(file.Path, file.Size, state, kept, file.Size - kept, file.Sha256);
        }).ToList();

        // Exactly as DownloadAsync fetches: each distinct content once, through the group's first path (resumed from
        // its part) unless that path is present; the group's other paths are then linked from it, never fetched.
        var remaining = files.Select((file, index) => (File: file, Status: statuses[index]))
            .GroupBy(item => item.File.Oid)
            .Sum(group => group.First().Status.BytesNeeded);
        return new MediaModelStatus(model, directory, statuses, remaining);
    }

    /// <summary>Gets whether every selected file is already in place, without downloading.</summary>
    /// <param name="directory">The model's folder.</param>
    /// <param name="files">The model's files.</param>
    /// <returns><see langword="true"/> when each file is present at its full size.</returns>
    internal static bool IsComplete(string directory, IReadOnlyList<HuggingFaceFile> files) =>
        files.All(f => IsComplete(directory, f));

    /// <summary>Gets whether a repository path is selected by the model's folder list.</summary>
    /// <param name="model">The model.</param>
    /// <param name="path">The repository path.</param>
    /// <returns><see langword="true"/> when a folder entry selects it.</returns>
    internal static bool IsSelected(MediaModel model, string path) =>
        model.Folders.Any(f => f.EndsWith('/') ? path.StartsWith(f, StringComparison.Ordinal) : path == f);

    /// <summary>
    /// REQ-RAG-203: gets whether every file of the model is in its folder at its size by the kept file list, so the hub
    /// need not be asked. For a built-in model at its pinned revision the list inside the library decides; for any other
    /// model the folder's saved list counts only when it is whole (its checksum matches). Reads file sizes only.
    /// </summary>
    /// <param name="model">The model.</param>
    /// <param name="directory">The model's folder.</param>
    /// <returns><see langword="true"/> when a kept list exists and every file on it is present at its size.</returns>
    internal static bool IsInPlace(MediaModel model, string directory)
    {
        var kept = KnownModelFiles.For(model) ?? ReadKept(model, directory);
        return kept is { Count: > 0 } && kept.All(f => IsComplete(directory, f.Path, f.Size));
    }

    /// <summary>
    /// Reads the folder's kept list when it is for this model, revision and folder selection, and whole: its paths are
    /// distinct and its stored checksum is that of the complete sorted list, so a shortened or edited list is not trusted.
    /// </summary>
    private static IReadOnlyList<KeptModelFile>? ReadKept(MediaModel model, string directory)
    {
        var path = Path.Combine(directory, KeptListFileName);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var root = JsonNode.Parse(File.ReadAllText(path));
            if (root is null
                || !string.Equals((string?)root["repository"], model.Repository, StringComparison.OrdinalIgnoreCase)
                || (string?)root["revision"] != model.Revision
                || root["folders"] is not JsonArray folders
                || !folders.Select(f => (string?)f).SequenceEqual(model.Folders)
                || root["files"] is not JsonArray files
                || root["checksum"] is not JsonValue checksum)
            {
                return null;
            }

            var kept = new List<KeptModelFile>(files.Count);
            foreach (var file in files)
            {
                if (file?["path"] is not JsonValue filePath || file["size"] is not JsonValue size)
                {
                    return null;
                }

                kept.Add(new KeptModelFile(filePath.GetValue<string>(), size.GetValue<long>()));
            }

            var paths = kept.Select(f => f.Path).ToList();
            return paths.Distinct(StringComparer.Ordinal).Count() == paths.Count
                && checksum.GetValue<string>() == ListChecksum(kept)
                ? kept
                : null;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException
            or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    /// <summary>Writes the kept list after a complete download, only when it is missing or differs; a folder that cannot be written is left as it is.</summary>
    private static void Keep(MediaModel model, string directory, IReadOnlyList<HuggingFaceFile> files)
    {
        var path = Path.Combine(directory, KeptListFileName);
        var sorted = files.OrderBy(f => f.Path, StringComparer.Ordinal).ToList();
        var text = new JsonObject
        {
            ["repository"] = model.Repository,
            ["revision"] = model.Revision,
            ["folders"] = new JsonArray(model.Folders.Select(f => (JsonNode?)JsonValue.Create(f)).ToArray()),
            ["files"] = new JsonArray(sorted
                .Select(f => (JsonNode?)new JsonObject { ["path"] = f.Path, ["size"] = f.Size }).ToArray()),
            ["checksum"] = ListChecksum(sorted.Select(f => new KeptModelFile(f.Path, f.Size)).ToList()),
        }.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        try
        {
            if (File.Exists(path) && File.ReadAllText(path) == text)
            {
                return;
            }

            File.WriteAllText(path + ".tmp", text);
            File.Move(path + ".tmp", path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The download is complete; the next run asks the hub for the list again, as before.
        }
    }

    /// <summary>The SHA-256 (lower-case hex) of the complete list sorted by path, one "path, tab, size" line per file.</summary>
    private static string ListChecksum(IReadOnlyList<KeptModelFile> files)
    {
        var lines = string.Concat(files.OrderBy(f => f.Path, StringComparer.Ordinal).Select(f => $"{f.Path}\t{f.Size}\n"));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(lines)));
    }

    private static bool IsComplete(string directory, HuggingFaceFile file) => IsComplete(directory, file.Path, file.Size);

    private static bool IsComplete(string directory, string repositoryPath, long size)
    {
        var path = Path.Combine(directory, repositoryPath.Replace('/', Path.DirectorySeparatorChar));
        return File.Exists(path) && new FileInfo(path).Length == size;
    }

    private static long PartialLength(string directory, HuggingFaceFile file)
    {
        var part = LocalPath(directory, file) + ".part";
        return File.Exists(part) ? Math.Min(new FileInfo(part).Length, file.Size) : 0;
    }

    private static string LocalPath(string directory, HuggingFaceFile file) =>
        Path.Combine(directory, file.Path.Replace('/', Path.DirectorySeparatorChar));

    private async Task DownloadFileAsync(MediaModel model, string directory, HuggingFaceFile file, Action<long> onBytes, CancellationToken cancellationToken)
    {
        var target = LocalPath(directory, file);
        var part = target + ".part";
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var existing = File.Exists(part) ? new FileInfo(part).Length : 0;
        if (existing > file.Size)
        {
            File.Delete(part);
            onBytes(-existing);
            existing = 0;
        }

        if (existing < file.Size)
        {
            var escapedPath = string.Join('/', file.Path.Split('/').Select(Uri.EscapeDataString));
            var uri = new Uri(baseAddress, $"{model.Repository}/resolve/{Uri.EscapeDataString(model.Revision)}/{escapedPath}");
            using var request = CreateRequest(uri);
            if (existing > 0)
            {
                request.Headers.Range = new RangeHeaderValue(existing, null);
            }

            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            if (existing > 0 && response.StatusCode != System.Net.HttpStatusCode.PartialContent)
            {
                onBytes(-existing);
                existing = 0;
            }

            await using var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using (var output = new FileStream(part, existing > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, useAsync: true))
            {
                var buffer = new byte[BufferSize];
                int read;
                while ((read = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    onBytes(read);
                }
            }
        }

        var length = new FileInfo(part).Length;
        if (length != file.Size)
        {
            throw new InvalidDataException($"{file.Path}: {length} bytes downloaded, {file.Size} expected.");
        }

        if (file.Sha256 is not null)
        {
            string actual;
            await using (var check = new FileStream(part, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true))
            {
                actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(check, cancellationToken).ConfigureAwait(false));
            }

            if (!string.Equals(actual, file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(part);
                throw new InvalidDataException($"{file.Path}: SHA-256 {actual} does not match {file.Sha256}; the file was removed.");
            }
        }

        File.Move(part, target, overwrite: true);
    }

    private HttpRequestMessage CreateRequest(Uri uri)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        if (token is not null && uri.Host == baseAddress.Host)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return request;
    }

    private static Uri? NextPage(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Link", out var links))
        {
            return null;
        }

        foreach (var part in links.SelectMany(l => l.Split(',')))
        {
            if (part.Contains("rel=\"next\"", StringComparison.Ordinal))
            {
                var start = part.IndexOf('<');
                var end = part.IndexOf('>');
                if (start >= 0 && end > start)
                {
                    return new Uri(part[(start + 1)..end]);
                }
            }
        }

        return null;
    }

    private static void LinkOrCopy(string source, string target)
    {
        if (!OperatingSystem.IsWindows() && Link(source, target) == 0)
        {
            return;
        }

        File.Copy(source, target);
    }

    [DllImport("libc", EntryPoint = "link", SetLastError = true)]
    private static extern int Link([MarshalAs(UnmanagedType.LPUTF8Str)] string existing, [MarshalAs(UnmanagedType.LPUTF8Str)] string created);
}
