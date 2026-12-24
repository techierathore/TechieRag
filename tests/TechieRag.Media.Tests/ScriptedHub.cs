using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TechieRag.Media.Tests;

/// <summary>A stand-in for huggingface.co: a tree listing and file downloads, with Range, and a record of each request.</summary>
internal sealed class ScriptedHub : HttpMessageHandler
{
    private readonly Dictionary<string, byte[]> files;

    /// <summary>Creates the hub with the given repository files.</summary>
    /// <param name="files">Repository path to content.</param>
    public ScriptedHub(Dictionary<string, byte[]> files)
    {
        this.files = files;
    }

    /// <summary>Gets every request made, in order.</summary>
    public List<(Uri Uri, string? Authorization, RangeHeaderValue? Range)> Requests { get; } = [];

    /// <summary>Gets or sets a path whose content is served corrupted.</summary>
    public string? CorruptPath { get; set; }

    /// <summary>Gets the SHA-256 of a byte array in lower-case hex.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The hash.</returns>
    public static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <inheritdoc/>
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var uri = request.RequestUri!;
        Requests.Add((uri, request.Headers.Authorization?.ToString(), request.Headers.Range));
        var path = Uri.UnescapeDataString(uri.AbsolutePath);
        if (path.Contains("/tree/", StringComparison.Ordinal))
        {
            var list = files.Select(f => new Dictionary<string, object>
            {
                ["type"] = "file",
                ["path"] = f.Key,
                ["size"] = f.Value.Length,
                ["oid"] = "blob-" + Sha(f.Value)[..12],
                ["lfs"] = new Dictionary<string, object> { ["oid"] = Sha(f.Value), ["size"] = f.Value.Length },
            }).Cast<object>().Append(new Dictionary<string, object> { ["type"] = "directory", ["path"] = "dir", ["size"] = 0, ["oid"] = "x" });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(list), Encoding.UTF8, "application/json"),
            });
        }

        var marker = "/resolve/";
        var index = path.IndexOf(marker, StringComparison.Ordinal);
        var rest = path[(index + marker.Length)..];
        var filePath = rest[(rest.IndexOf('/') + 1)..];
        if (!files.TryGetValue(filePath, out var content))
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        if (filePath == CorruptPath)
        {
            content = content.Select(b => (byte)(b ^ 0xFF)).ToArray();
        }

        var from = (int)(request.Headers.Range?.Ranges.First().From ?? 0);
        var response = new HttpResponseMessage(from > 0 ? HttpStatusCode.PartialContent : HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(content[from..]),
        };
        return Task.FromResult(response);
    }
}
