using System.Text;
using System.Text.Json;
using DeskControl;

Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
string root = Environment.CurrentDirectory;
string targets = "msrdc,WindowsApp,RdClient.Windows,notepad,CalculatorApp,Calculator,mstsc";
for (int i = 0; i < args.Length; i += 2)
{
    if (i + 1 >= args.Length) return 2;
    if (args[i] == "--project") root = Path.GetFullPath(args[i + 1]);
    else if (args[i] == "--targets") targets = args[i + 1];
    else return 2;
}

var allowed = targets.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
    .Select(s => s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? s[..^4] : s)
    .ToHashSet(StringComparer.OrdinalIgnoreCase);
using var store = new FrameStore(root);
using var stop = new CancellationTokenSource();
using var tools = new Tools(store, allowed, stop.Token);
var pending = Task.CompletedTask;
bool initialized = false;

void Reply(JsonElement id, object result) => Console.WriteLine(JsonSerializer.Serialize(new { jsonrpc = "2.0", id, result }));
void Error(object? id, int code, string message) =>
    Console.WriteLine(JsonSerializer.Serialize(new { jsonrpc = "2.0", id, error = new { code, message } }));

try
{
    while (Console.ReadLine() is string line)
    {
        JsonElement id = default;
        try
        {
            var rpc = JsonSerializer.Deserialize<JsonElement>(line);
            var method = rpc.GetProperty("method").GetString();
            if (method == "notifications/cancelled" && !pending.IsCompleted) stop.Cancel();
            if (!rpc.TryGetProperty("id", out id)) continue;
            if (method == "initialize")
            {
                string? v = rpc.GetProperty("params").GetProperty("protocolVersion").GetString();
                Reply(id, new
                {
                    protocolVersion = v is "2024-11-05" or "2025-03-26" or "2025-06-18" or "2025-11-25" ? v : "2025-06-18",
                    capabilities = new { tools = new { } }, serverInfo = new { name = "desk-control", version = "0.1.0" }
                });
                initialized = true;
            }
            else if (method == "ping") Reply(id, new { });
            else if (!initialized) Error(id, -32600, "Initialize first");
            else if (method == "tools/list") Reply(id, new { tools = Catalog.All });
            else if (method == "tools/call")
            {
                var parameters = rpc.GetProperty("params");
                var name = parameters.GetProperty("name").GetString() ?? "";
                var arguments = parameters.TryGetProperty("arguments", out var a) ? a : JsonSerializer.SerializeToElement(new { });
                if (!pending.IsCompleted)
                {
                    if (name == "end") { stop.Cancel(); pending.GetAwaiter().GetResult(); }
                    else { Reply(id, Tools.Result("lost", "busy")); continue; }
                }
                pending = Task.Run(() => Reply(id, tools.Call(name, arguments)));
            }
            else Error(id, -32601, "Method not found");
        }
        catch (JsonException) { Error(null, -32700, "Parse error"); }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException)
        {
            Error(id.ValueKind == JsonValueKind.Undefined ? null : id, -32602, "Invalid parameters");
        }
    }
}
finally
{
    stop.Cancel();
    pending.GetAwaiter().GetResult();
}
return 0;
