using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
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
/// <para><b>Guarded.</b> Requests go through the connect-time private-address guard every outbound call of the
/// library uses.</para>
/// </remarks>
internal sealed class HuggingFaceDownloader
{
    /// <summary>Hugging Face's address.</summary>
    internal static readonly Uri DefaultBaseAddress = new("https://huggingface.co/");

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

    private static bool IsComplete(string directory, HuggingFaceFile file)
    {
        var path = LocalPath(directory, file);
        return File.Exists(path) && new FileInfo(path).Length == file.Size;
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
