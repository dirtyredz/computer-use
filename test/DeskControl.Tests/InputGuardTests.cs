using System.Text.Json;
using DeskControl;
using DeskControl.Capture;
using DeskControl.Owner;

internal static class InputGuardTests
{
    public static void Run(string project, Action<bool, string> check, bool headless)
    {
        using var store = new FrameStore(project);
        static InputWindow Window(int id, string process, string title = "", params WindowSurface[] hosted) =>
            new(new(id, (uint)id, (uint)id), title, [new(process, "", ""), .. hosted]);
        var local = Window(1, "notepad.exe");
        var remote = Window(2, "msrdc.exe", "Demo Desktop PC");
        var other = Window(3, "mstsc.exe", "Other Work PC");
        var secondLocal = Window(7, "notepad.exe");
        InputWindow? foreground = local;
        InputWindow? underPointer = local;
        Action? afterCapture = null;
        using var tools = new Tools(store, TimeSpan.FromMinutes(1), false)
        {
            CreateOwnerUi = (purge, root) => headless ? new TestOwner() : new OwnerUi(purge, root, watchMouse: _ => new SilentMouseWatcher()),
            ProbeWindow = point => point == null ? foreground : underPointer,
            CaptureBitmap = () =>
            {
                var size = ScreenCapture.Bounds.Size;
                var bitmap = new Bitmap(size.Width, size.Height);
                afterCapture?.Invoke();
                return bitmap;
            },
        };
        var previousInjector = Input.Injector;
        var previousModifiers = Input.OwnerModifiersHeld;
        int batches = 0;
        Action? afterBatch = null;
        Input.Injector = batch => { batches++; afterBatch?.Invoke(); return (uint)batch.Length; };
        Input.OwnerModifiersHeld = () => false;
        try
        {
            JsonElement Call(string name, object args) =>
                JsonSerializer.SerializeToElement(tools.Call(name, JsonSerializer.SerializeToElement(args), default));
            static bool Error(JsonElement result) => result.GetProperty("isError").GetBoolean();
            void Shot() => check(!Error(Call("screenshot", new { scale = .05 })), "synthetic screenshot published");
            var key = new { key = "Enter" };
            var click = new { x = 1, y = 1 };
            JsonElement Denied(string tool, object args, string message, string test)
            {
                int before = batches;
                var result = Call(tool, args);
                var detail = result.GetProperty("content")[0].GetProperty("text").GetString()!;
                if (!Error(result) || !detail.Contains(message, StringComparison.OrdinalIgnoreCase) || batches != before)
                    throw new InvalidOperationException($"{test}: {detail} (injected {batches - before} batches)");
                check(true, test);
                return result;
            }
            void KeyAllowed(string test)
            {
                int before = batches;
                check(!Error(Call("key", key)) && batches == before + 1, test);
            }

            Denied("key", key, "screenshot", "input before a screenshot is refused with zero injected batches");
            foreground = remote;
            var deniedClick = Denied("click", click, "take a screenshot before input", "coordinate input without a frame requires a screenshot");
            using (var detail = JsonDocument.Parse(deniedClick.GetProperty("content")[0].GetProperty("text").GetString()!))
                check(detail.RootElement.GetProperty("idle_remaining_s").GetInt32() > 0,
                    "coordinate refusal leaves the lease active");
            Shot();
            Denied("key", key, "pick_target", "remote foreground refuses input with zero injected batches");
            Denied("type", new { text = "ab", allowCapsLock = true }, "pick_target", "remote foreground refuses typing");
            foreground = local;
            Denied("key", key, "screenshot", "foreground change refuses input");
            Shot();
            KeyAllowed("new screenshot authorizes the current foreground");
            underPointer = remote;
            Denied("click", click, "pick_target", "background remote window under click refuses input");
            Denied("scroll", new { amount = 1 }, "pick_target", "background remote window under scroll refuses input");
            Denied("scroll_to_end", new { }, "pick_target", "background remote window under scroll_to_end refuses input");
            foreground = null;
            Denied("key", key, "identify", "unknown foreground fails closed");
            foreground = local;
            underPointer = null;
            Denied("click", click, "identify", "unknown pointer window fails closed");

            foreground = remote;
            Denied("pick_target", new { remote_target = "  *  " }, "title", "trivial remote target is refused");
            check(!Error(Call("pick_target", new { remote_target = "demo desktop" })), "specific title substring can be declared");
            KeyAllowed("declared remote foreground accepts input");
            foreground = local;
            underPointer = remote;
            Denied("key", key, "screenshot", "focus refusal leaves the remote declaration active");
            Shot();
            int beforeClick = batches;
            check(!Error(Call("click", click)) && batches == beforeClick + 2, "declared remote pointer target accepts a click");
            foreground = other;
            Shot();
            Denied("key", key, "pick_target", "remote with a nonmatching title refuses input");

            foreground = Window(4, "ApplicationFrameHost.exe", remote.Title,
                new WindowSurface("RdClient.Windows.exe", "Microsoft.RemoteDesktop_8wekyb3d8bbwe", "Windows.UI.Core.CoreWindow"));
            Shot();
            KeyAllowed("declared remote app behind ApplicationFrameHost accepts input");
            foreground = Window(5, "ApplicationFrameHost.exe", remote.Title,
                new WindowSurface("Microsoft.AAD.BrokerPlugin.exe", "Microsoft.AAD.BrokerPlugin_cw5n1h2txyewy", "Windows.UI.Core.CoreWindow"));
            Shot();
            Denied("key", key, "credential", "hosted AAD broker refuses even with a matching title");
            foreach (var process in new[] { "LogonUI.exe", "LockApp.exe", "CredentialUIBroker.exe" })
            {
                foreground = Window(6, process, remote.Title);
                Denied("key", key, "credential", process + " refuses even with a matching title");
            }

            foreground = local;
            Shot();
            int beforeType = batches;
            afterBatch = () => foreground = secondLocal;
            var typed = Call("type", new { text = "ab", allowCapsLock = true });
            afterBatch = null;
            check(Error(typed) && batches == beforeType + 1 &&
                typed.GetProperty("content")[0].GetProperty("text").GetString()!.Contains("typed 1 of 2"),
                "foreground change stops the next typing batch");
            afterCapture = () => foreground = foreground == local ? secondLocal : local;
            Shot();
            afterCapture = null;
            Denied("key", key, "screenshot", "foreground change during capture requires a new screenshot");
            Call("release", new { });
            Denied("key", key, "screenshot", "new session requires its own screenshot");
            foreground = remote;
            Shot();
            Denied("key", key, "pick_target", "release clears remote opt-in");
        }
        finally
        {
            Input.Injector = previousInjector;
            Input.OwnerModifiersHeld = previousModifiers;
        }
    }

    sealed class SilentMouseWatcher : IDisposable
    {
        public void Dispose() { }
    }
}
