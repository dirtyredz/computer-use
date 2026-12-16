using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace DeskControl.Owner;

internal enum PillState { Hidden, Rest, Hover, Pressed }

internal sealed class PillInteraction(Action stop)
{
    public PillState State { get; private set; } = PillState.Hidden;
    bool armed;

    public void Reset(bool visible)
    {
        armed = false;
        State = visible ? PillState.Rest : PillState.Hidden;
    }

    public void Move(bool inside)
    {
        if (State != PillState.Hidden)
            State = !inside ? PillState.Rest : armed ? PillState.Pressed : PillState.Hover;
    }

    public void Down(bool inside, nint extraInfo = 0)
    {
        if (extraInfo == Input.Tag) return;
        armed = inside && State != PillState.Hidden;
        Move(inside);
    }

    public void Up(bool inside, nint extraInfo = 0)
    {
        if (extraInfo == Input.Tag) return;
        if (!armed) return;
        armed = false;
        Move(inside);
        if (inside) stop();
    }
}

internal sealed class StopPill : LayeredForm
{
    const int PillWidth = 212, PillHeight = 40;
    readonly PillInteraction interaction;

    public StopPill(Action stop)
    {
        interaction = new(stop);
        AccessibleName = "Stop agent";
        AccessibleRole = AccessibleRole.PushButton;
        Cursor = Cursors.Hand;
        Bounds = Placement(PrimaryBounds, 96);
        VisibleChanged += (_, _) => interaction.Reset(Visible);
        MouseMove += (_, e) => interaction.Move(Hit(ClientSize, e.Location));
        MouseLeave += (_, _) => interaction.Move(false);
        MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) interaction.Down(Hit(ClientSize, e.Location), GetMessageExtraInfo());
        };
        MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) interaction.Up(Hit(ClientSize, e.Location), GetMessageExtraInfo());
        };
        MouseCaptureChanged += (_, _) =>
        {
            if (!Capture) interaction.Up(false);
        };
    }

    const int GWL_EXSTYLE = -20;
    const nint WS_EX_TRANSPARENT = 0x20;

    /// <summary>
    /// While the agent injects input the pill gets WS_EX_TRANSPARENT so the system hit test skips it for every process
    /// (HTTRANSPARENT only passes clicks to windows of the same thread). Callable from any thread; the style change is
    /// delivered synchronously to the pill thread, which must never wait on the caller.
    /// </summary>
    public void SetClickThrough(bool on)
    {
        var hwnd = Volatile.Read(ref handle);
        if (hwnd == 0) return;
        var style = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        var next = on ? style | WS_EX_TRANSPARENT : style & ~WS_EX_TRANSPARENT;
        if (next != style) SetWindowLongPtr(hwnd, GWL_EXSTYLE, next);
    }

    nint handle;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Volatile.Write(ref handle, Handle);
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        Volatile.Write(ref handle, 0);
        base.OnHandleDestroyed(e);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern nint GetWindowLongPtr(nint h, int index);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern nint SetWindowLongPtr(nint h, int index, nint value);

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern nint GetMessageExtraInfo();

    internal static Rectangle Placement(Rectangle monitor, int dpi)
    {
        int Scale(int pixels) => (pixels * dpi + 48) / 96;
        int width = Scale(PillWidth);
        return new(monitor.Left + (monitor.Width - width) / 2, monitor.Top + Scale(13), width, Scale(PillHeight));
    }

    internal static bool Hit(Size size, Point point)
    {
        if (!new Rectangle(Point.Empty, size).Contains(point)) return false;
        double radius = size.Height / 2d;
        double x = point.X + .5, y = point.Y + .5 - radius;
        double dx = x - Math.Clamp(x, radius, size.Width - radius);
        return dx * dx + y * y <= radius * radius;
    }

    static Rectangle PrimaryBounds => Screen.PrimaryScreen?.Bounds ?? SystemInformation.VirtualScreen;

    public void RefreshPill(Glow owner, long now)
    {
        var bounds = Placement(PrimaryBounds, DeviceDpi);
        if (!Visible)
        {
            Bounds = bounds;
            Show(owner);
        }
        using var frame = Render(bounds.Size, interaction.State, now);
        Present(frame, bounds.Location);
    }

    internal static Bitmap Render(Size size, PillState state, long now)
    {
        var frame = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(frame);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.ScaleTransform(size.Width / (float)PillWidth, size.Height / (float)PillHeight);
        bool pressed = state == PillState.Pressed, hot = state != PillState.Rest;
        if (pressed)
        {
            g.TranslateTransform(PillWidth * .02f, PillHeight * .02f);
            g.ScaleTransform(.96f, .96f);
        }
        Color Shade(int r, int green, int b) => pressed
            ? Color.FromArgb((int)(r * .84), (int)(green * .84), (int)(b * .84))
            : Color.FromArgb(r, green, b);
        var orange = Shade(255, 138, 51);
        using var body = Rounded(1, 1, PillWidth - 2, PillHeight - 2, 19);
        using var background = new SolidBrush(hot ? Shade(52, 36, 29) : Shade(23, 25, 30));
        using var outline = new Pen(hot ? orange : Color.FromArgb(85, Color.White), hot ? 2 : 1);
        g.FillPath(background, body);
        g.DrawPath(outline, body);

        float pulse = (1 - MathF.Cos(MathF.Tau * (now % 1600) / 1600f)) / 2;
        float radius = 8 + 3 * pulse;
        using var ring = new SolidBrush(Color.FromArgb((int)(38 - 30 * pulse), orange));
        using var dot = new SolidBrush(orange);
        g.FillEllipse(ring, 25 - radius, 20 - radius, radius * 2, radius * 2);
        g.FillEllipse(dot, 21, 16, 8, 8);

        using var font = new Font("Segoe UI Semibold", 14, FontStyle.Regular, GraphicsUnit.Pixel);
        using var format = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center };
        using var label = new SolidBrush(Shade(255, 255, 255));
        using var divider = new SolidBrush(Color.FromArgb(71, label.Color));
        using var action = new SolidBrush(hot ? Shade(255, 180, 120) : orange);
        using var icon = Rounded(142, 14.5f, 11, 11, 2);
        g.DrawString("Agent active", font, label, new PointF(39, 20), format);
        g.FillRectangle(divider, 128, 10, 1, 20);
        g.FillPath(action, icon);
        g.DrawString("Stop", font, action, new PointF(161, 20), format);
        return frame;
    }

    static GraphicsPath Rounded(float x, float y, float width, float height, float radius)
    {
        var path = new GraphicsPath();
        float d = radius * 2;
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + width - d, y, d, d, 270, 90);
        path.AddArc(x + width - d, y + height - d, d, d, 0, 90);
        path.AddArc(x, y + height - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
