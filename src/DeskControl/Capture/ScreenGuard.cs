using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace DeskControl.Capture;

internal static class ScreenGuard
{
    public static bool NewText(string previous, string current, string text)
    {
        int Occurrences(string value) => value.Split(text, StringSplitOptions.None).Length - 1;
        return text.Length > 0 && Occurrences(current) > Occurrences(previous);
    }

    public static void Inspect(string text)
    {
        string[] disconnect = ["disconnected", "reconnecting", "connection was lost", "connection has ended", "connection lost"];
        string[] auth = ["verify your identity", "approve sign", "authenticator", "multi-factor", "multifactor",
            "verification code", "enter your password", "windows security", "sign-in options", "session locked",
            "press ctrl", "enter credentials", "enter your pin", "two-factor", "MFA", "unlock your"];
        if (disconnect.Any(s => text.Contains(s, StringComparison.OrdinalIgnoreCase)))
            throw new Refusal("remote disconnected", "disconnected");
        if (auth.Any(s => text.Contains(s, StringComparison.OrdinalIgnoreCase)))
            throw new Refusal("authentication required", "locked");
    }

    public static string Read(byte[] bgra, Size size)
    {
        var reader = OcrEngine.TryCreateFromUserProfileLanguages() ?? throw new Refusal("OCR unavailable", "locked");
        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(bgra.AsBuffer(), BitmapPixelFormat.Bgra8,
            size.Width, size.Height, BitmapAlphaMode.Ignore);
        return reader.RecognizeAsync(bitmap).AsTask().GetAwaiter().GetResult().Text;
    }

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

    public static bool Blank(byte[] bytes)
    {
        var pixels = MemoryMarshal.Cast<byte, int>(bytes);
        int candidate = 0, votes = 0;
        foreach (var pixel in pixels)
        {
            if (votes == 0) candidate = pixel;
            votes += pixel == candidate ? 1 : -1;
        }
        return votes > pixels.Length * .98 && pixels.Count(candidate) > pixels.Length * .995;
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

internal sealed record Sample(Bitmap Image, Geometry Geometry, byte[] Pixels, string Readback) : IDisposable
{
    public void Dispose() => Image.Dispose();

    public static Sample Settled(TargetPin pin, int timeout = 4000, bool readText = false, Geometry? expected = null)
    {
        var geometry = pin.Check(expected);
        long deadline = Environment.TickCount64 + timeout;
        byte[]? previous = null;
        while (Environment.TickCount64 < deadline)
        {
            var image = WgcCapture.Take(pin, geometry, (int)Math.Clamp(deadline - Environment.TickCount64, 1, 1500));
            try
            {
                var pixels = ScreenGuard.Pixels(image);
                if (ScreenGuard.Blank(pixels)) throw new Refusal("uniform frame", "blank");
                if (previous != null && ScreenGuard.Stable(previous, pixels))
                {
                    var text = pin.Remote || readText ? ScreenGuard.Read(pixels, image.Size) : "";
                    if (pin.Remote) ScreenGuard.Inspect(text);
                    pin.Check(geometry);
                    if (Environment.TickCount64 > deadline) break;
                    var sample = new Sample(image, geometry, pixels, text);
                    image = null!;
                    return sample;
                }
                previous = pixels;
            }
            finally { image?.Dispose(); }
            Thread.Sleep(135);
        }
        throw new Refusal("unstable", "blank");
    }
}
