namespace DeskSpike;

/// <summary>
/// Sign-off regression cases for the input path, run by `DeskSpike selftest`. Uses a fake injector, so no real input
/// is ever sent; the stop-chord swallow on a live hook and the focus race remain human checks.
/// </summary>
internal static class InputSelfTest
{
    public static void Run(Action<string, bool, string> Case)
    {
        var real = Input.Injector;
        var calls = new List<Native.INPUT[]>();
        var give = new Queue<uint>();
        Input.Injector = b => { calls.Add(b); return give.Count > 0 ? give.Dequeue() : (uint)b.Length; };
        try
        {
            // 3: the gate runs before each batch and a refusal means nothing is injected.
            var gateRuns = 0;
            Input.SendBatch(_ => gateRuns++, Input.UnicodeBatch('a'));
            Input.SendBatch(_ => gateRuns++, Input.UnicodeBatch('b'));
            Case("gate-runs-before-every-batch", gateRuns == 2 && calls.Count == 2, $"gate {gateRuns}, injected {calls.Count}");
            calls.Clear();
            var refused = false;
            try { Input.SendBatch(_ => throw new Refusal("focus moved"), Input.UnicodeBatch('a')); } catch (Refusal) { refused = true; }
            Case("gate-refusal-aborts-batch", refused && calls.Count == 0, $"refused {refused}, injected {calls.Count}");

            // 4: a short insertion releases every down whose up was not inserted.
            calls.Clear(); give.Enqueue(1);
            var r1 = Input.SendBatch(_ => { }, Input.UnicodeBatch('a'));
            Case("short-key-releases-down", r1.Inserted == 1 && r1.Released == 1 && calls.Count == 2 && (calls[1][0].u.ki.dwFlags & Native.KEYEVENTF_KEYUP) != 0, $"released {r1.Released}");
            calls.Clear(); give.Enqueue(2);
            var r2 = Input.Chord(_ => { }, 0x11, 0x12, 0x10, 0x08);
            var undo = calls.Count == 2 ? calls[1].Select(i => (int)i.u.ki.wVk).ToArray() : [];
            Case("short-chord-releases-held-modifiers", r2.Released == 2 && undo.SequenceEqual([0x12, 0x11]), $"released vk {string.Join(",", undo.Select(v => "0x" + v.ToString("X")))}");
            calls.Clear(); give.Enqueue(2);
            var r3 = Input.Click(_ => { }, 10, 10);
            Case("short-click-releases-button", r3.Released == 1 && calls.Count == 2 && (calls[1][0].u.mi.dwFlags & Native.MOUSEEVENTF_LEFTUP) != 0, $"released {r3.Released}");
            calls.Clear(); give.Enqueue(4);
            var r4 = Input.SendBatch(_ => { }, Input.ScanBatch('a', Native.GetKeyboardLayout(0)) ?? Input.UnicodeBatch('a'));
            Case("complete-batch-releases-nothing", r4.Released == 0 && calls.Count == 1, $"released {r4.Released}");

            // 5: stop-chord swallow decisions.
            var c = new StopChord();
            var bare = c.Feed(0x08, true, false, false, false);
            c.Feed(0x08, false, false, false, false);
            var down = c.Feed(0x08, true, true, true, true);
            var rep = c.Feed(0x08, true, true, true, true);
            var up = c.Feed(0x08, false, true, true, true);
            var other = c.Feed(0x41, true, true, true, true);
            var again = c.Feed(0x08, true, true, true, true);
            Case("chord-swallows-final-key-and-trips-once",
                bare is { Trip: false, Swallow: false } && down is { Trip: true, Swallow: true } && rep is { Trip: false, Swallow: true }
                && up is { Trip: false, Swallow: true } && other is { Trip: false, Swallow: false } && again.Trip, "bare/down/repeat/up/other/again");

            var c2 = new StopChord();
            var fwdDown = c2.Feed(0x08, true, true, false, false);
            var fwdRep = c2.Feed(0x08, true, true, true, true);
            var fwdUp = c2.Feed(0x08, false, true, true, true);
            Case("chord-forwarded-down-gets-its-up",
                fwdDown == default && fwdRep == default && fwdUp == default && c2.Feed(0x08, true, true, true, true).Trip, "early down/repeat/up pass, next press trips");

            var released = 0;
            Action? queued = null;
            var tgt = new IntPtr(7);
            var fg = tgt;
            StopWatcher.ReleaseIfTarget(tgt, tgt, () => fg, a => queued = a, () => released++);
            fg = new IntPtr(9);
            queued!();
            Case("chord-release-focus-moved-injects-nothing", released == 0, $"released {released}");
            fg = tgt; queued!();
            Case("chord-release-target-foreground-injects", released == 1, $"released {released}");
            queued = null;
            StopWatcher.ReleaseIfTarget(new IntPtr(9), tgt, () => tgt, a => queued = a, () => released++);
            Case("chord-release-other-foreground-queues-nothing", queued == null && released == 1, "not queued");

            // evidence output is confined to the project's .tmp/s0.
            var root = Path.Combine(Path.GetTempPath(), "deskspike-root-" + Guid.NewGuid().ToString("N"));
            var outside = Path.Combine(Path.GetTempPath(), "deskspike-outside-" + Guid.NewGuid().ToString("N"));
            var refusedOut = false;
            try { Evidence.Allowed(outside, root); } catch (Refusal) { refusedOut = true; }
            var sibling = false;
            try { Evidence.Allowed(Path.Combine(root, ".tmp", "s0-evil"), root); } catch (Refusal) { sibling = true; }
            Case("evidence-dir-outside-s0-refused", refusedOut && sibling && !Directory.Exists(outside) && !Directory.Exists(root), "refused before creating anything");
            Case("evidence-dir-inside-s0-allowed", Evidence.Allowed(Path.Combine(root, ".tmp", "s0", "x"), root).EndsWith("x") && Evidence.Allowed(null, root).EndsWith("s0"), "inside allowed");

            // E1 readback goes through Summarize: never the text itself.
            const string probeText = "SENTINEL-readback-text";
            var summary = System.Text.Json.JsonSerializer.Serialize(Targets.Summarize("prefix " + probeText, probeText), Evidence.Json);
            Case("sentinel-readback-summary-redacted", !summary.Contains(probeText) && summary.Contains("sha256=") && summary.Contains("true"), summary.Replace(Environment.NewLine, " "));

            // 2: only the harness-started, host-titled mstsc window may be pinned.
            var a = new IntPtr(1); var b = new IntPtr(2);
            Case("mstsc-none-yet", Targets.PickMstsc([(a, 100, "other - Remote Desktop Connection")], 200, "guest") == IntPtr.Zero, "foreign pid ignored");
            Case("mstsc-wrong-host", Targets.PickMstsc([(a, 200, "elsewhere - Remote Desktop Connection")], 200, "guest") == IntPtr.Zero, "title host mismatch ignored");
            Case("mstsc-single-match", Targets.PickMstsc([(a, 100, "guest"), (b, 200, "guest - Remote Desktop Connection")], 200, "guest") == b, "pid + host match");
            var two = false;
            try { Targets.PickMstsc([(a, 200, "guest"), (b, 200, "guest")], 200, "guest"); } catch (Refusal) { two = true; }
            Case("mstsc-two-matches-refused", two, "ambiguous refused");

            // 6: typed text never reaches evidence, on approve or refuse; the prompt shows it only for approval.
            const string sentinel = "SENTINEL-s3cr3t-text";
            calls.Clear();
            var session = new Session { Hwnd = 0, Pid = 1, Process = "DeskSpike", ContentProcess = "DeskSpike", Kind = "selftest", Title = "selftest", DeadlineUtc = DateTime.UtcNow.AddMinutes(1), Persist = false };
            using var stop = new StopWatcher(session.DeadlineUtc, session.Handle);
            string? prompt = null;
            Guard.PromptOverride = p => { prompt = p; return "n"; };
            try
            {
                var declined = new Actions(session, stop, autoConfirm: false, front: false).Type(sentinel, "unicode", 0);
                var declinedJson = System.Text.Json.JsonSerializer.Serialize(declined, Evidence.Json);
                Case("sentinel-declined-not-in-evidence", !declinedJson.Contains(sentinel) && declinedJson.Contains("declined") &&prompt!.Contains(sentinel), "prompt shows text, evidence does not");
            }
            finally { Guard.PromptOverride = null; }
            var approved = new Actions(session, stop, autoConfirm: true, front: false).Type(sentinel, "unicode", 0);
            var approvedJson = System.Text.Json.JsonSerializer.Serialize(approved, Evidence.Json);
            Case("sentinel-approved-not-in-evidence", !approvedJson.Contains(sentinel) && approvedJson.Contains("sha256=") && calls.Count == 0, $"refused at gate (fake pin), injected {calls.Count}");
            var redacted = string.Join(" ", Evidence.RedactArgs(["type", "--text", sentinel, "--mode", "scan"]));
            Case("sentinel-args-redacted", !redacted.Contains(sentinel) && redacted.Contains("len=20"), redacted);
            foreach (var probe in new[] { "e1", "e5" })
            {
                var evidence = System.Text.Json.JsonSerializer.Serialize(new { cmd = probe, args = Evidence.RedactArgs([probe, "--probe", sentinel, "--auto-confirm"]) }, Evidence.Json);
                Case($"sentinel-{probe}-probe-redacted", !evidence.Contains(sentinel) && evidence.Contains("len=20") && evidence.Contains("--auto-confirm"), evidence.Replace(Environment.NewLine, " "));
            }
        }
        finally { Input.Injector = real; Guard.PromptOverride = null; }
    }
}
