using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using DeskControl;
using DeskControl.Http;

Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
string root = Environment.CurrentDirectory;
int idleSeconds = Lease.IdleReleaseSeconds;
bool observeOnly = false;
int httpPort = 0;
string? tokenFile = null;
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--observe-only") continue; // ruling 7: full control always; flag accepted but ignored (stale registrations)
    if (++i >= args.Length) return 2;
    if (args[i - 1] == "--project") root = Path.GetFullPath(args[i]);
    else if (args[i - 1] == "--http") { if (!int.TryParse(args[i], out httpPort) || httpPort is < 1 or > 65535) return 2; }
    else if (args[i - 1] == "--token-file") tokenFile = args[i];
    else if (args[i - 1] != "--idle-seconds" || !int.TryParse(args[i], out idleSeconds) || idleSeconds is < 1 or > 86400) return 2;
}
if ((httpPort == 0) != (tokenFile == null)) return 2;
string token = "";
if (tokenFile != null)
{
    try { token = HttpHost.ReadToken(tokenFile); }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 2; }
    if (token.Length == 0) return 2;
}

using var store = new FrameStore(root);
using var tools = new Tools(store, TimeSpan.FromSeconds(idleSeconds), observeOnly) { StickyOwnerStop = httpPort != 0 };

AppDomain.CurrentDomain.ProcessExit += (_, _) => HoldRunner.OnExit();
AppDomain.CurrentDomain.UnhandledException += (_, _) => HoldRunner.OnExit();
Console.CancelKeyPress += (_, _) => HoldRunner.OnExit();

if (httpPort != 0)
{
    var exit = new CancellationTokenSource();
    var finished = new ManualResetEventSlim();
    var http = new McpServer(tools);
    using var host = new HttpHost(http, token, httpPort, () => exit.Cancel());
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; exit.Cancel(); };
    AppDomain.CurrentDomain.ProcessExit += (_, _) => { exit.Cancel(); finished.Wait(10_000); };
    using var term = PosixSignalRegistration.Create(PosixSignal.SIGTERM, c => { c.Cancel = true; exit.Cancel(); });
    try { host.Start(); }
    catch (HttpListenerException e) { Console.Error.WriteLine("cannot listen: " + e.Message); return 3; }
    _ = host.Run();
    Console.Error.WriteLine($"desk-control listening on http://127.0.0.1:{httpPort}/mcp");
    exit.Token.WaitHandle.WaitOne();
    host.Close();
    http.Shutdown();
    tools.Dispose();
    finished.Set();
    return 0;
}

var server = new McpServer(tools, Console.WriteLine);
try
{
    while (Console.ReadLine() is string line)
    {
        var task = server.Handle(line);
        if (task.IsCompleted && task.Result is string reply) Console.WriteLine(reply);
    }
}
finally { server.Shutdown(); }
return 0;
