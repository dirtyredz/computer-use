using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace DeskControl.Http;

/// <summary>
/// Loopback-only MCP over HTTP for build-host: POST /mcp carries one JSON-RPC message (JSON reply, 202 for a notification),
/// POST /stop asks the host to exit. Every request needs the bearer token. No SSE, no session ids.
/// </summary>
internal sealed class HttpHost : IDisposable
{
    readonly McpServer server;
    readonly byte[] token;
    readonly Action stop;
    readonly HttpListener listener = new();

    public HttpHost(McpServer server, string token, int port, Action stop)
    {
        this.server = server;
        this.token = Encoding.UTF8.GetBytes(token);
        this.stop = stop;
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
    }

    public static string ReadToken(string path) => File.ReadAllText(path).Trim();

    /// <summary>Accepts requests until the listener is stopped; each is served on the pool so cancels and /stop can overtake a running call.</summary>
    public void Start() => listener.Start();

    public async Task Run()
    {
        while (true)
        {
            HttpListenerContext context;
            try { context = await listener.GetContextAsync(); }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException) { return; }
            _ = Task.Run(() => Serve(context));
        }
    }

    public void Close() { try { listener.Stop(); } catch (ObjectDisposedException) { } }

    public void Dispose() => listener.Close();

    bool Authorized(HttpListenerRequest request)
    {
        var header = request.Headers["Authorization"] ?? "";
        const string scheme = "Bearer ";
        var given = header.StartsWith(scheme, StringComparison.OrdinalIgnoreCase) ? Encoding.UTF8.GetBytes(header[scheme.Length..].Trim()) : [];
        return CryptographicOperations.FixedTimeEquals(SHA256.HashData(given), SHA256.HashData(token));
    }

    async Task Serve(HttpListenerContext context)
    {
        var response = context.Response;
        try
        {
            var request = context.Request;
            var path = request.Url?.AbsolutePath ?? "";
            if (!Authorized(request)) response.StatusCode = 401;
            else if (path is not ("/mcp" or "/stop")) response.StatusCode = 404;
            else if (request.HttpMethod != "POST") { response.StatusCode = 405; response.AddHeader("Allow", "POST"); }
            else if (path == "/stop") { response.StatusCode = 200; stop(); }
            else
            {
                using var reader = new StreamReader(request.InputStream, Encoding.UTF8);
                var reply = await server.Handle(await reader.ReadToEndAsync());
                if (reply == null) response.StatusCode = 202;
                else
                {
                    var bytes = Encoding.UTF8.GetBytes(reply);
                    response.ContentType = "application/json";
                    response.ContentLength64 = bytes.Length;
                    await response.OutputStream.WriteAsync(bytes);
                }
            }
        }
        catch { try { response.StatusCode = 500; } catch { } }
        finally { try { response.Close(); } catch { } }
    }
}
