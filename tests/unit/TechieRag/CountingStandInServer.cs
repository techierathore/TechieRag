using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace TechieRag.Tests.Unit;

/// <summary>
/// A model-host stand-in on this machine that records every request and answers 404, so nothing is
/// ever downloaded (repair job 1, 26 Dec 2026). No real host is contacted.
/// </summary>
internal sealed class CountingStandInServer : IDisposable
{
    private readonly HttpListener listener = new();

    public CountingStandInServer()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        Address = new Uri($"http://127.0.0.1:{port}/");
        listener.Prefixes.Add(Address.ToString());
        listener.Start();
        _ = ServeAsync();
    }

    /// <summary>Gets the stand-in's base address.</summary>
    public Uri Address { get; }

    /// <summary>Gets the path of every request received.</summary>
    public ConcurrentQueue<string> Requests { get; } = new();

    public void Dispose() => listener.Close();

    private async Task ServeAsync()
    {
        try
        {
            while (listener.IsListening)
            {
                var context = await listener.GetContextAsync();
                Requests.Enqueue(context.Request.Url!.AbsolutePath);
                context.Response.StatusCode = 404;
                context.Response.Close();
            }
        }
        catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException)
        {
            // The test disposed the server.
        }
    }
}
