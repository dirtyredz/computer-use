using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace DeskControl.Owner;

internal sealed class Glow : PassiveForm
{
    const int Center = 80;
    readonly System.Windows.Forms.Timer timer = new() { Interval = 32 };
    readonly OwnerUi ui;
    readonly PassiveForm stopButton = new()
    {
        FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false,
        StartPosition = FormStartPosition.Manual, Bounds = new(0, 0, 90, 28)
    };
    readonly Bitmap halo = Halo();
    Point? last;
    long motion;
    float angle;
    int seconds = -1;
    bool animating, focused, stopped;
    TargetPin? current;
    public nint StopHandle { get; }

    public Glow(OwnerUi ui)
    {
        this.ui = ui;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Bounds = new(-500, -500, 160, 160);
        if (!SetWindowDisplayAffinity(Handle, 0x11)) throw new Refusal("capture exclusion failed");
        var stop = new Button { Dock = DockStyle.Fill, Text = "Stop", BackColor = Color.FromArgb(255, 138, 51) };
        stop.Click += (_, _) => ui.Pin?.Lease.Stop();
        stopButton.Controls.Add(stop);
        StopHandle = stopButton.Handle;
        if (!SetWindowDisplayAffinity(StopHandle, 0x11)) throw new Refusal("capture exclusion failed");
        timer.Tick += (_, _) => RefreshGlow();
        timer.Start();
        Disposed += (_, _) => { timer.Dispose(); halo.Dispose(); stopButton.Dispose(); };
    }

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x80020; return cp; }
    }

    static Bitmap Halo()
    {
        var bmp = new Bitmap(112, 112, PixelFormat.Format32bppPArgb);
        // Convolve the mockup's 12% plateau and linear falloff with a 6 px Gaussian.
        var weights = Enumerable.Range(-18, 37).Select(i => Math.Exp(-i * i / 72d)).ToArray();
        var sum = weights.Sum();
        var row = new double[112, 112];
        for (int y = 0; y < 112; y++)
        for (int x = 0; x < 112; x++)
        for (int i = -18; i <= 18; i++)
        {
            var d = Math.Sqrt(Math.Pow(x + i - 56, 2) + Math.Pow(y - 56, 2));
            row[x, y] += Math.Clamp((36 - d) / (36 * .88), 0, 1) * weights[i + 18] / sum;
        }
        for (int y = 0; y < 112; y++)
        for (int x = 0; x < 112; x++)
        {
            double a = 0;
            for (int i = -18; i <= 18; i++)
                if (y + i is >= 0 and < 112) a += row[x, y + i] * weights[i + 18] / sum;
            bmp.SetPixel(x, y, Color.FromArgb((int)(255 * .32 * a), 255, 138, 51));
        }
        return bmp;
    }

    void RefreshGlow()
    {
        var pin = ui.Pin;
        if (pin != current)
        {
            current = pin;
            focused = stopped = false;
            seconds = -1;
        }
        if (pin == null) return;
        if (pin.Lease.Reason != null)
        {
            if (stopped) return;
            stopped = true;
            Hide();
            stopButton.Hide();
            ui.Stopped();
            return;
        }
        try
        {
            pin.MonitorWindow();
            bool foreground = Native.GetForegroundWindow() == pin.Handle;
            if (foreground && !focused) ui.TargetFocused();
            focused = foreground;
            if (!Visible) { Show(); stopButton.Show(this); }
            if (!Native.GetCursorPos(out var p)) throw new Refusal("no cursor");
            var pos = new Point(p.X, p.Y);
            long now = Environment.TickCount64;
            if (last is Point old && pos != old)
            {
                motion = now;
                angle = (float)(Math.Atan2(pos.Y - old.Y, pos.X - old.X) * 180 / Math.PI);
            }
            double pulse = (now - Interlocked.Read(ref ui.ClickTime)) / 360d;
            bool moving = now - motion < 100, active = moving || pulse < 1;
            if (!active && !animating && pos == last && seconds == pin.Lease.Remaining) return;
            last = pos;
            animating = active;
            seconds = pin.Lease.Remaining;
            using var frame = new Bitmap(160, 160, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(frame))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.TranslateTransform(Center, Center);
                if (moving) { g.RotateTransform(angle); g.TranslateTransform(-12, 0); g.ScaleTransform(1.42f, .88f); }
                g.DrawImage(halo, -56, -56, 112, 112);
                g.ResetTransform();
                if (pulse < 1)
                {
                    using var pen = new Pen(Color.FromArgb((int)(184 * (1 - pulse)), 255, 138, 51), 1.5f);
                    float r = (float)(12 + 22 * pulse);
                    g.DrawEllipse(pen, Center - r, Center - r, 2 * r, 2 * r);
                }
                int x = p.X < 80 ? 92 : 10, y = p.Y < 80 ? 120 : 14;
                g.FillRectangle(Brushes.Black, x, y, 56, 22);
                g.DrawString($"{seconds / 60:00}:{seconds % 60:00}", SystemFonts.MessageBoxFont!, Brushes.Orange, x + 4, y + 2);
            }
            Present(frame, new Point(pos.X - Center, pos.Y - Center));
        }
        catch (Refusal e) { pin.Lease.Stop(e.State); }
        catch { pin.Lease.Stop("indicator failed"); }
    }

    void Present(Bitmap image, Point location)
    {
        var dc = CreateCompatibleDC(0);
        var bmp = image.GetHbitmap(Color.FromArgb(0));
        var old = SelectObject(dc, bmp);
        try
        {
            var size = image.Size;
            var zero = Point.Empty;
            uint blend = 0x01FF0000; // AC_SRC_ALPHA, constant alpha 255
            if (!UpdateLayeredWindow(Handle, 0, ref location, ref size, dc, ref zero, 0, ref blend, 2))
                throw new Refusal("indicator failed");
        }
        finally { SelectObject(dc, old); DeleteObject(bmp); DeleteDC(dc); }
    }

    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(nint h, uint affinity);
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(nint h, nint dest, ref Point pos, ref Size size,
        nint source, ref Point origin, uint key, ref uint blend, uint flags);
    [DllImport("gdi32.dll")] static extern nint CreateCompatibleDC(nint source);
    [DllImport("gdi32.dll")] static extern nint SelectObject(nint dc, nint obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(nint dc);
}
