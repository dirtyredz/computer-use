using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace DeskControl.Owner;

internal sealed class Glow : LayeredForm
{
    const int Center = 80;
    readonly System.Windows.Forms.Timer timer = new() { Interval = 32 };
    readonly OwnerUi ui;
    readonly StopPill stopButton;
    readonly Bitmap halo = Halo();
    Point? last;
    long motion;
    float angle;
    bool animating, stopped;
    Session? current;
    public nint StopHandle { get; }

    /// <summary>False when the OS refused to hide the glow and pill from screen capture (headless sessions).</summary>
    public bool CaptureExcluded { get; }

    public Glow(OwnerUi ui, Func<nint, bool> exclude)
    {
        this.ui = ui;
        Bounds = new(-500, -500, 160, 160);
        bool glowHidden = exclude(Handle);
        stopButton = new StopPill(ui.StopPressed);
        StopHandle = stopButton.Handle;
        CaptureExcluded = glowHidden & exclude(StopHandle);
        Input.ClickThrough = () => stopButton.SetClickThrough(true);
        timer.Tick += (_, _) => RefreshGlow();
        timer.Start();
        Disposed += (_, _) => { Input.ClickThrough = () => { }; timer.Dispose(); halo.Dispose(); stopButton.Dispose(); };
    }

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x20; return cp; }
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
        stopButton.SetClickThrough(Input.Injecting);
        var pin = ui.Current;
        if (pin != current)
        {
            current = pin;
            stopped = false;
            last = null;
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
            Session.Desktop();
            if (!Visible) Show();
            long now = Environment.TickCount64;
            stopButton.RefreshPill(this, now);
            if (!Native.GetCursorPos(out var p)) throw new Refusal("no cursor");
            var pos = new Point(p.X, p.Y);
            if (last is Point old && pos != old)
            {
                motion = now;
                angle = (float)(Math.Atan2(pos.Y - old.Y, pos.X - old.X) * 180 / Math.PI);
            }
            double pulse = (now - Interlocked.Read(ref ui.ClickTime)) / 360d;
            bool moving = now - motion < 100, active = moving || pulse < 1;
            if (!active && !animating && pos == last) return;
            last = pos;
            animating = active;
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
            }
            Present(frame, new Point(pos.X - Center, pos.Y - Center));
        }
        catch (Refusal e) { pin.Lease.Stop(e.State); }
        catch { pin.Lease.Stop("indicator failed"); }
    }

    /// <summary>WDA_EXCLUDEFROMCAPTURE. WDA_MONITOR is deliberately not a fallback: it blacks the window out in captures.</summary>
    internal static bool ExcludeFromCapture(nint h) => SetWindowDisplayAffinity(h, 0x11);

    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(nint h, uint affinity);
}

internal abstract class LayeredForm : PassiveForm
{
    protected LayeredForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
    }

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x80000; return cp; }
    }

    protected void Present(Bitmap image, Point location)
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

    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(nint h, nint dest, ref Point pos, ref Size size,
        nint source, ref Point origin, uint key, ref uint blend, uint flags);
    [DllImport("gdi32.dll")] static extern nint CreateCompatibleDC(nint source);
    [DllImport("gdi32.dll")] static extern nint SelectObject(nint dc, nint obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(nint dc);
}
