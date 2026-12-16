using System.Drawing.Imaging;

namespace DeskControl.Capture;

internal sealed record Frame(string Id, Geometry Geometry, Rectangle Region, Size Size, long At)
{
    public static Frame Create(Geometry geometry, Rectangle? region, double scale)
    {
        var r = region ?? new Rectangle(Point.Empty, geometry.Client.Size);
        if (r.X < 0 || r.Y < 0 || r.Width <= 0 || r.Height <= 0 ||
            r.X > geometry.Client.Width - r.Width || r.Y > geometry.Client.Height - r.Height ||
            !double.IsFinite(scale) || scale <= 0) throw new Refusal("invalid crop or scale");
        scale = Math.Min(scale, 1280d / Math.Max(r.Width, r.Height));
        int Dimension(int n) => Math.Max(1, (int)Math.Round(n * scale));
        return new(Guid.NewGuid().ToString("N"), geometry, r, new(Dimension(r.Width), Dimension(r.Height)), Environment.TickCount64);
    }

    public Point Map(string id, Geometry current, int x, int y)
    {
        if (Id != id || current != Geometry || Environment.TickCount64 - At > 30000 ||
            !new Rectangle(Point.Empty, Size).Contains(x, y)) throw new Refusal("stale or invalid point");
        return new(Geometry.Client.X + Region.X + (int)((x + .5) * Region.Width / Size.Width),
                   Geometry.Client.Y + Region.Y + (int)((y + .5) * Region.Height / Size.Height));
    }

    public byte[] Encode(Bitmap client)
    {
        using var crop = client.Clone(Region, client.PixelFormat);
        using var image = new Bitmap(crop, Size);
        using var stream = new MemoryStream();
        image.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }
}
