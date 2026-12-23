using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace DeskControl.Capture;

internal static class ScreenGuard
{
    public static byte[] Pixels(Bitmap bmp)
    {
        var data = bmp.LockBits(new(Point.Empty, bmp.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var bytes = new byte[data.Stride * data.Height];
            Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
            return bytes;
        }
        finally { bmp.UnlockBits(data); }
    }

    public static bool Stable(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) return false;
        if (a.AsSpan().SequenceEqual(b)) return true;
        var left = MemoryMarshal.Cast<byte, int>(a);
        var right = MemoryMarshal.Cast<byte, int>(b);
        int changed = 0;
        for (int i = 0; i < left.Length; i++)
            if (left[i] != right[i] && ++changed > 64) return false;
        return true;
    }
}

internal sealed record Sample(Bitmap Image, byte[] Pixels, WindowIdentity? Foreground) : IDisposable
{
    public void Dispose() => Image.Dispose();

    /// <summary>Captures until two consecutive frames match; at the deadline returns the latest frame instead of refusing.</summary>
    public static Sample Settled(int timeout, Func<(Bitmap Image, WindowIdentity? Foreground)> take)
    {
        long deadline = Environment.TickCount64 + timeout;
        var (image, foreground) = take();
        var pixels = ScreenGuard.Pixels(image);
        while (Environment.TickCount64 < deadline)
        {
            Thread.Sleep(135);
            var (next, nextForeground) = take();
            var nextPixels = ScreenGuard.Pixels(next);
            var stable = ScreenGuard.Stable(pixels, nextPixels);
            image.Dispose();
            (image, pixels, foreground) = (next, nextPixels, nextForeground);
            if (stable) break;
        }
        return new(image, pixels, foreground);
    }
}
