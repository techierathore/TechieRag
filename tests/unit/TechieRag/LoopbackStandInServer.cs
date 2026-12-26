using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace TechieRag.Tests.Unit;

/// <summary>
/// A stand-in for OpenAI's sign-in service and backend that listens on this machine, as a host's test
/// would write it: real HTTP, no library internals (Chatur TR-RAG-012). Every token is fabricated.
/// </summary>
internal sealed class LoopbackStandInServer : IDisposable
{
    private readonly HttpListener listener = new();

    public LoopbackStandInServer(string host = "127.0.0.1")
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        Address = new Uri($"http://{host}:{port}/");
        listener.Prefixes.Add(Address.ToString());
        listener.Start();
        _ = ServeAsync();
    }

    public Uri Address { get; }

    /// <summary>Gets the Authorization header and body of every request received.</summary>
    public ConcurrentQueue<string> Received { get; } = new();

    public void Dispose() => listener.Close();

    private async Task ServeAsync()
    {
        try
        {
            while (listener.IsListening)
            {
                var context = await listener.GetContextAsync();
                using var reader = new StreamReader(context.Request.InputStream);
                Received.Enqueue($"{context.Request.Headers["Authorization"]} {await reader.ReadToEndAsync()}");
                var (contentType, body) = Answer(context.Request.Url!.AbsolutePath);
                var bytes = Encoding.UTF8.GetBytes(body);
                context.Response.ContentType = contentType;
                await context.Response.OutputStream.WriteAsync(bytes);
                context.Response.Close();
            }
        }
        catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException)
        {
            // The test disposed the server.
        }
    }

    private static (string ContentType, string Body) Answer(string path) => path switch
    {
        "/api/accounts/deviceauth/usercode" => ("application/json", """{"device_auth_id":"dev-1","user_code":"HOST-1234","interval":"1"}"""),
        "/api/accounts/deviceauth/token" => ("application/json", """{"authorization_code":"code-1","code_verifier":"verifier-1"}"""),
        "/oauth/token" => ("application/json", """{"access_token":"fake-access","refresh_token":"fake-refresh","expires_in":3600}"""),
        _ => ("text/event-stream",
            "data: {\"type\":\"response.output_text.delta\",\"delta\":\"Hello from the stand-in.\"}\n\n"
            + "data: {\"type\":\"response.completed\",\"response\":{\"usage\":{\"input_tokens\":3,\"output_tokens\":4}}}\n\n")
    };
}
