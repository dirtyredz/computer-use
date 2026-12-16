using System.Drawing;

namespace DeskSpike.Capture;

/// <summary>E1 candidate A: PrintWindow(PW_RENDERFULLCONTENT) into a GDI bitmap of the window rect.</summary>
internal static class PrintWindowCapture
{
    public static Frame Take(IntPtr hwnd, string tag)
    {
        CaptureGate.Require(hwnd);
        var f = Frame.Start("printwindow", tag, hwnd);
        var t = Clock.Ms;
        try
        {
            Native.GetWindowRect(hwnd, out var wr);
            if (wr.Width <= 0 || wr.Height <= 0) { f.Error = "empty window rect"; return f; }
            using var bmp = new Bitmap(wr.Width, wr.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            bool ok;
            using (var g = Graphics.FromImage(bmp))
            {
                var hdc = g.GetHdc();
                ok = Native.PrintWindow(hwnd, hdc, Native.PW_RENDERFULLCONTENT);
                g.ReleaseHdc(hdc);
            }
            f.CaptureMs = Math.Round(Clock.Ms - t, 1);
            if (!ok) { f.Error = "PrintWindow returned false"; return f; }
            f.Finish(bmp, wr);
        }
        catch (Exception e) { f.Error = e.Message; }
        return f;
    }
}
