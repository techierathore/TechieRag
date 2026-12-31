using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace TechieRag.Llm;

/// <summary>
/// The rules for a host's stand-in sign-in service on this machine (REQ-RAG-069, Chatur TR-RAG-012): which
/// addresses count, how they are reached, and where their session is kept.
/// </summary>
internal static class LoopbackStandIn
{
    private const string LocalhostName = "localhost";

    /// <summary>
    /// Whether an address is this machine: an IP literal in 127.0.0.0/8 or ::1, IPv4-mapped forms included,
    /// or <c>localhost</c>. No other name counts, <c>loopback</c> included: a name is resolved by DNS.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns>True when requests to it cannot leave the machine.</returns>
    public static bool IsThisMachine(Uri address) =>
        IPAddress.TryParse(address.DnsSafeHost, out var literal)
            ? IsLoopbackAddress(literal)
            : IsWrittenAsLocalhost(address);

    /// <summary>
    /// Creates a handler that follows no redirect, uses no proxy and opens sockets to loopback addresses
    /// only; <c>localhost</c> is never looked up.
    /// </summary>
    /// <returns>The handler.</returns>
    public static SocketsHttpHandler CreateHandler() =>
        new() { AllowAutoRedirect = false, UseProxy = false, ConnectCallback = ConnectAsync };

    /// <summary>
    /// The name a stand-in's session is stored under, one per pair of addresses, so it is never the real
    /// session's.
    /// </summary>
    /// <param name="issuer">The stand-in authorisation server.</param>
    /// <param name="backend">The stand-in backend.</param>
    /// <returns>A name safe to use as a key or a file name.</returns>
    public static string SessionName(Uri issuer, Uri backend)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{issuer.AbsoluteUri}|{backend.AbsoluteUri}"));
        return $"{SubscriptionConnectorRows.ChatGptName}-standin-{Convert.ToHexString(hash, 0, 8)}";
    }

    // Uri rewrites the name "loopback" to "localhost" while parsing, so the text the host wrote is read.
    private static bool IsWrittenAsLocalhost(Uri address)
    {
        var prefix = $"{address.Scheme}://{LocalhostName}";
        var written = address.OriginalString;
        return written.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && (written.Length == prefix.Length || written[prefix.Length] is ':' or '/');
    }

    private static bool IsLoopbackAddress(IPAddress address) =>
        IPAddress.IsLoopback(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address);

    private static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        var host = context.DnsEndPoint.Host.Trim('[', ']');
        IPAddress[] addresses = IPAddress.TryParse(host, out var literal) ? [literal] : [IPAddress.Loopback, IPAddress.IPv6Loopback];
        if (literal is not null && !IsLoopbackAddress(literal))
        {
            throw new HttpRequestException($"The stand-in handler reaches this machine only; {host} was refused.");
        }

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, cancellationToken).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
