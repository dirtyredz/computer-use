using System.Drawing.Imaging;

namespace DeskControl.Capture;

/// <summary>A screenshot's mapping: region of the virtual screen, scaled to Size. Origin is the virtual screen's top-left corner (negative on multi-monitor layouts).</summary>
internal sealed record Frame(string Id, Point Origin, Rectangle Region, Size Size, WindowIdentity? Foreground)
{
    public static Frame Create(Rectangle screen, Rectangle? region, double scale, WindowIdentity? foreground = null)
    {
        var r = region ?? new Rectangle(Point.Empty, screen.Size);
        if (r.X < 0 || r.Y < 0 || r.Width <= 0 || r.Height <= 0 ||
            r.X > screen.Width - r.Width || r.Y > screen.Height - r.Height ||
            !double.IsFinite(scale) || scale <= 0) throw new Refusal("invalid crop or scale");
        scale = Math.Min(scale, 1280d / Math.Max(r.Width, r.Height));
        int Dimension(int n) => Math.Max(1, (int)Math.Round(n * scale));
        return new(Guid.NewGuid().ToString("N"), screen.Location, r, new(Dimension(r.Width), Dimension(r.Height)), foreground);
    }

    /// <summary>Screenshot pixel (center of that pixel) to physical virtual-desktop coordinates.</summary>
    public Point Map(int x, int y) =>
        new(Origin.X + Region.X + (int)((x + .5) * Region.Width / Size.Width),
            Origin.Y + Region.Y + (int)((y + .5) * Region.Height / Size.Height));

    public byte[] Encode(Bitmap screen)
    {
        using var crop = screen.Clone(Region, screen.PixelFormat);
        using var image = new Bitmap(crop, Size);
        using var stream = new MemoryStream();
        image.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }
}
