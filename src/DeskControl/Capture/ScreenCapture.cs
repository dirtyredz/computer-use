using System.Drawing.Imaging;

namespace DeskControl.Capture;

/// <summary>The whole virtual screen (every monitor). The process is PerMonitorV2, so coordinates are physical pixels.</summary>
internal static class ScreenCapture
{
    public static Rectangle Bounds => new(Native.GetSystemMetrics(Native.SM_XVIRTUALSCREEN), Native.GetSystemMetrics(Native.SM_YVIRTUALSCREEN),
        Native.GetSystemMetrics(Native.SM_CXVIRTUALSCREEN), Native.GetSystemMetrics(Native.SM_CYVIRTUALSCREEN));

    public static Bitmap Take()
    {
        var b = Bounds;
        var bmp = new Bitmap(b.Width, b.Height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.CopyFromScreen(b.Location, Point.Empty, b.Size, CopyPixelOperation.SourceCopy);
        return bmp;
    }
}
