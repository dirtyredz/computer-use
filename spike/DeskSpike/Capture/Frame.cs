using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace DeskSpike.Capture;

/// <summary>Metadata for one saved capture: enough to map image pixels back to screen pixels.</summary>
internal sealed class Frame
{
    public string Id { get; set; } = "";
    public string Method { get; set; } = "";
    public string Tag { get; set; } = "";
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public double CaptureMs { get; set; }
    public int ClientLeft { get; set; }
    public int ClientTop { get; set; }
    public int ClientWidth { get; set; }
    public int ClientHeight { get; set; }
    public int SourceWidth { get; set; }
    public int SourceHeight { get; set; }
    public int CropX { get; set; }
    public int CropY { get; set; }
    public int ImageWidth { get; set; }
    public int ImageHeight { get; set; }
    public uint Dpi { get; set; }
    public bool TargetMinimized { get; set; }
    public bool TargetForeground { get; set; }
    public double UniformFraction { get; set; }
    public double BlackFraction { get; set; }
    public string PixelHash { get; set; } = "";
    public string? Png { get; set; }

    public bool LooksBlank => Ok && UniformFraction > 0.995;

    public static Frame Start(string method, string tag, IntPtr hwnd)
    {
        var c = Native.ClientScreenRect(hwnd);
        return new Frame
        {
            Id = Evidence.NewId(method), Method = method, Tag = tag,
            ClientLeft = c.Left, ClientTop = c.Top, ClientWidth = c.Width, ClientHeight = c.Height,
            Dpi = Native.GetDpiForWindow(hwnd), TargetMinimized = Native.IsIconic(hwnd),
            TargetForeground = Native.GetForegroundWindow() == hwnd,
        };
    }

    /// <summary>Crop the source to the client area, compute blank/black stats + hash, save PNG.</summary>
    public void Finish(Bitmap source, Native.RECT sourceScreenRect)
    {
        SourceWidth = source.Width;
        SourceHeight = source.Height;
        CropX = ClientLeft - sourceScreenRect.Left;
        CropY = ClientTop - sourceScreenRect.Top;
        var rect = Rectangle.Intersect(new Rectangle(CropX, CropY, ClientWidth, ClientHeight), new Rectangle(0, 0, source.Width, source.Height));
        if (rect.Width <= 0 || rect.Height <= 0) { Ok = false; Error = "client area outside captured surface"; return; }
        using var crop = source.Clone(rect, PixelFormat.Format32bppArgb);
        ImageWidth = crop.Width;
        ImageHeight = crop.Height;
        Stats(crop);
        Png = Evidence.PathFor(Id + ".png");
        crop.Save(Png, ImageFormat.Png);
        Ok = true;
    }

    void Stats(Bitmap bmp)
    {
        var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var bytes = new byte[data.Stride * data.Height];
            Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
            var counts = new Dictionary<int, int>();
            int black = 0, total = 0;
            for (var y = 0; y < data.Height; y++)
            for (var x = 0; x < data.Width; x++)
            {
                var i = y * data.Stride + x * 4;
                var rgb = bytes[i] | bytes[i + 1] << 8 | bytes[i + 2] << 16;
                counts[rgb] = counts.GetValueOrDefault(rgb) + 1;
                if (bytes[i] < 8 && bytes[i + 1] < 8 && bytes[i + 2] < 8) black++;
                total++;
            }
            UniformFraction = Math.Round(counts.Values.Max() / (double)total, 4);
            BlackFraction = Math.Round(black / (double)total, 4);
            PixelHash = Convert.ToHexString(SHA256.HashData(bytes))[..16];
        }
        finally { bmp.UnlockBits(data); }
    }
}
