using System.Text.Json;

namespace DeskControl;

/// <summary>
/// The JSON-RPC loop body shared by stdio and HTTP. Handle takes one message and returns its reply JSON, or null
/// for a notification. A tools/call runs on the pool: with <c>writeLate</c> (stdio) its reply is written there and
/// Handle returns null; without it (HTTP) the returned task completes with the reply.
/// </summary>
internal sealed class McpServer(Tools tools, Action<string>? writeLate = null)
{
    readonly object gate = new();
    CancellationTokenSource? inFlight;
    string inFlightId = "";
    Task pending = Task.CompletedTask;
    bool initialized;

    void CancelInFlight() { try { inFlight?.Cancel(); } catch (ObjectDisposedException) { } }

    static string Reply(JsonElement id, object result) => JsonSerializer.Serialize(new { jsonrpc = "2.0", id, result });
    static string Error(object? id, int code, string message) =>
        JsonSerializer.Serialize(new { jsonrpc = "2.0", id, error = new { code, message } });

    public Task<string?> Handle(string line)
    {
        lock (gate) return Dispatch(line);
    }

    Task<string?> Dispatch(string line)
    {
        JsonElement id = default;
        try
        {
            var rpc = JsonSerializer.Deserialize<JsonElement>(line);
            var method = rpc.GetProperty("method").GetString();
            if (method == "notifications/cancelled" && !pending.IsCompleted && rpc.TryGetProperty("params", out var cancelled) &&
                cancelled.TryGetProperty("requestId", out var target) && target.GetRawText() == inFlightId) CancelInFlight();
            if (!rpc.TryGetProperty("id", out id)) return Task.FromResult<string?>(null);
            if (method == "initialize")
            {
                string? v = rpc.GetProperty("params").GetProperty("protocolVersion").GetString();
                initialized = true;
                return Done(Reply(id, new
                {
                    protocolVersion = v is "2024-11-05" or "2025-03-26" or "2025-06-18" or "2025-11-25" ? v : "2025-06-18",
                    capabilities = new { tools = new { } }, serverInfo = new { name = "desk-control", version = "0.1.0" }
                }));
            }
            if (method == "ping") return Done(Reply(id, new { }));
            if (!initialized) return Done(Error(id, -32600, "Initialize first"));
            if (method == "tools/list") return Done(Reply(id, new { tools = Catalog.All }));
            if (method != "tools/call") return Done(Error(id, -32601, "Method not found"));
            var parameters = rpc.GetProperty("params");
            var name = parameters.GetProperty("name").GetString() ?? "";
            var arguments = parameters.TryGetProperty("arguments", out var a) ? a : JsonSerializer.SerializeToElement(new { });
            if (!pending.IsCompleted)
            {
                if (name is "end" or "release") { CancelInFlight(); pending.GetAwaiter().GetResult(); }
                else return Done(Reply(id, Tools.Result("lost", "busy")));
            }
            var request = new CancellationTokenSource();
            inFlight = request;
            inFlightId = id.GetRawText();
            var call = Task.Run<string?>(() =>
            {
                try
                {
                    var reply = Reply(id, tools.Call(name, arguments, request.Token));
                    if (writeLate == null) return reply;
                    writeLate(reply);
                    return null;
                }
                finally { request.Dispose(); }
            });
            pending = call;
            return call;
        }
        catch (JsonException) { return Done(Error(null, -32700, "Parse error")); }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException)
        {
            return Done(Error(id.ValueKind == JsonValueKind.Undefined ? null : id, -32602, "Invalid parameters"));
        }
    }

    static Task<string?> Done(string reply) => Task.FromResult<string?>(reply);

    /// <summary>Cancels the in-flight call and waits for it to finish.</summary>
    public void Shutdown()
    {
        lock (gate)
        {
            CancelInFlight();
            try { HoldRunner.ReleaseAll(); }
            finally { pending.GetAwaiter().GetResult(); }
        }
    }
}
