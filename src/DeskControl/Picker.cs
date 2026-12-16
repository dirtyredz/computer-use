namespace DeskControl;

internal class PassiveForm : Form
{
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000088; // NOACTIVATE | TOOLWINDOW | TOPMOST
            return cp;
        }
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x21) { m.Result = 3; return; } // MA_NOACTIVATE
        base.WndProc(ref m);
    }
}

internal sealed class Picker : PassiveForm
{
    public TargetPin? Selected;
    public Picker(HashSet<string> targets, CancellationToken revoked)
    {
        Text = "Desk Control";
        ShowInTaskbar = false;
        FormBorderStyle = FormBorderStyle.FixedToolWindow;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new(530, 325);
        var list = new FlowLayoutPanel { AutoScroll = true, Bounds = new(10, 62, 510, 200) };
        var allow = new Button { Text = "Allow", Enabled = false, Bounds = new(400, 275, 110, 36) };
        var cancel = new Button { Text = "Cancel", Bounds = new(278, 275, 110, 36) };
        Controls.AddRange([new Label { Bounds = new(14, 10, 500, 50),
            Text = "Bring one window forward. Allow screenshots and input for 15 minutes.\nStop with Ctrl + Alt + Shift + Backspace." }, list, allow, cancel]);
        Window? picked = null;
        foreach (var h in Native.TopLevelWindows())
        {
            if (!Native.IsWindowVisible(h) || Native.IsIconic(h)) continue;
            try
            {
                var win = Window.Read(h);
                if (!targets.Contains(win.Content.Name) || string.IsNullOrEmpty(Native.Text(h))) continue;
                var row = new RadioButton { Text = $"{win.Content.Name} [{win.Content.Pid}]  {Native.Text(h)}",
                    AutoEllipsis = true, UseMnemonic = false, Size = new(470, 36) };
                row.CheckedChanged += (_, _) =>
                {
                    if (!row.Checked) return;
                    picked = win;
                    allow.Enabled = true;
                };
                list.Controls.Add(row);
            }
            catch { continue; }
        }
        cancel.Click += (_, _) => Close();
        allow.Click += (_, _) =>
        {
            if (picked != null && !revoked.IsCancellationRequested)
                Selected = new(picked, new Lease(() => Environment.TickCount64));
            Close();
        };
        long start = Environment.TickCount64;
        var timer = new System.Windows.Forms.Timer { Interval = 100 };
        timer.Tick += (_, _) => { if (revoked.IsCancellationRequested || Environment.TickCount64 - start >= 60000) Close(); };
        FormClosed += (_, _) => timer.Dispose();
        timer.Start();
    }
}

internal sealed class OwnerUi : IDisposable
{
    readonly Thread thread;
    readonly ManualResetEventSlim ready = new();
    readonly CancellationTokenSource cancel = new();
    public TargetPin? Pin { get; private set; }
    public long ClickTime;
    public OwnerUi(HashSet<string> targets, Action cleanup, CancellationToken token)
    {
        using var registration = token.Register(cancel.Cancel);
        thread = new(() =>
        {
            try
            {
                using var dialog = new Picker(targets, cancel.Token);
                Application.Run(dialog);
                Pin = dialog.Selected;
                if (Pin == null) return;
                using var stop = new StopWatcher(Pin.Lease);
                Pin.Lease.Require();
                using var glow = new Glow(Pin, this);
                glow.Shown += (_, _) => ready.Set();
                Application.Run(glow);
            }
            catch { Pin?.Lease.Stop("indicator unavailable"); }
            finally
            {
                Pin?.Lease.Stop();
                ready.Set();
                cleanup();
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
    }

    public void Dispose()
    {
        cancel.Cancel();
        Pin?.Lease.Stop();
        thread.Join();
    }
}
