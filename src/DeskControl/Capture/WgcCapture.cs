using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using WinRT;

namespace DeskControl.Capture;

/// <summary>
/// E1 candidate B: Windows.Graphics.Capture for one HWND. One-shot: a fresh session per capture,
/// first frame only (the pool is event-driven and emits nothing while content is static).
/// </summary>
internal static unsafe class WgcCapture
{
    static readonly Guid IidDxgiDevice = new("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
    static readonly Guid IidItemInterop = new("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");
    static readonly Guid IidCaptureItem = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
    static IDirect3DDevice? _device;

    [DllImport("d3d11.dll")]
    static extern int D3D11CreateDevice(IntPtr adapter, int driverType, IntPtr software, uint flags, IntPtr levels, uint numLevels, uint sdk, out IntPtr device, out int level, out IntPtr context);

    [DllImport("d3d11.dll")]
    static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgiDevice, out IntPtr graphicsDevice);

    [DllImport("combase.dll", CharSet = CharSet.Unicode)]
    static extern int WindowsCreateString(string s, int len, out IntPtr hstring);

    [DllImport("combase.dll")]
    static extern int WindowsDeleteString(IntPtr hstring);

    [DllImport("combase.dll")]
    static extern int RoGetActivationFactory(IntPtr classId, ref Guid iid, out IntPtr factory);

    public static bool Supported => GraphicsCaptureSession.IsSupported();

    static IDirect3DDevice Device()
    {
        if (_device != null) return _device;
        Marshal.ThrowExceptionForHR(D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, out var dev, out _, out var ctx));
        try
        {
            var iid = IidDxgiDevice;
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(dev, ref iid, out var dxgi));
            try
            {
                Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi, out var insp));
                _device = MarshalInterface<IDirect3DDevice>.FromAbi(insp);
                Marshal.Release(insp);
            }
            finally { Marshal.Release(dxgi); }
        }
        finally { Marshal.Release(ctx); Marshal.Release(dev); }
        return _device;
    }

    static GraphicsCaptureItem ItemFor(IntPtr hwnd)
    {
        const string cls = "Windows.Graphics.Capture.GraphicsCaptureItem";
        Marshal.ThrowExceptionForHR(WindowsCreateString(cls, cls.Length, out var hs));
        try
        {
            var iid = IidItemInterop;
            Marshal.ThrowExceptionForHR(RoGetActivationFactory(hs, ref iid, out var factory));
            try
            {
                var vtbl = *(IntPtr**)factory;
                var createForWindow = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, Guid*, IntPtr*, int>)vtbl[3];
                var itemIid = IidCaptureItem;
                IntPtr item;
                Marshal.ThrowExceptionForHR(createForWindow(factory, hwnd, &itemIid, &item));
                var result = GraphicsCaptureItem.FromAbi(item);
                Marshal.Release(item);
                return result;
            }
            finally { Marshal.Release(factory); }
        }
        finally { WindowsDeleteString(hs); }
    }

    public static Bitmap Take(TargetPin pin, Geometry expected, int timeoutMs)
    {
        var hwnd = pin.Handle;
        CaptureGate.Require(hwnd, pin);
        var item = ItemFor(hwnd);
        using var pool = Direct3D11CaptureFramePool.CreateFreeThreaded(Device(), DirectXPixelFormat.B8G8R8A8UIntNormalized, 1, item.Size);
        using var session = pool.CreateCaptureSession(item);
        session.IsCursorCaptureEnabled = false;
        var got = new TaskCompletionSource<Direct3D11CaptureFrame>();
        pool.FrameArrived += (p, _) =>
        {
            try { var fr = p.TryGetNextFrame(); if (fr != null && !got.TrySetResult(fr)) fr.Dispose(); }
            catch (Exception e) { got.TrySetException(e); }
        };
        pin.Check(expected);
        session.StartCapture();
        if (!got.Task.Wait(timeoutMs) && got.TrySetCanceled()) throw new Refusal("no frame", "blank");
        using var frame = got.Task.Result;
        using var sb = SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface, BitmapAlphaMode.Premultiplied).AsTask().GetAwaiter().GetResult();
        pin.Check(expected);
        using var bmp = ToBitmap(sb);
        if (bmp.Size != expected.Bounds.Size || frame.ContentSize.Width != bmp.Width || frame.ContentSize.Height != bmp.Height)
            throw new Refusal("unmappable frame");
        var crop = expected.Client;
        crop.Offset(-expected.Bounds.X, -expected.Bounds.Y);
        if (!new Rectangle(Point.Empty, bmp.Size).Contains(crop)) throw new Refusal("incomplete client");
        return bmp.Clone(crop, bmp.PixelFormat);
    }

    static Bitmap ToBitmap(SoftwareBitmap sb)
    {
        int w = sb.PixelWidth, h = sb.PixelHeight;
        var buf = new Windows.Storage.Streams.Buffer((uint)(w * h * 4));
        sb.CopyToBuffer(buf);
        var bytes = buf.ToArray();
        for (var i = 3; i < bytes.Length; i += 4) bytes[i] = 255;
        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        for (var y = 0; y < h; y++) Marshal.Copy(bytes, y * w * 4, data.Scan0 + y * data.Stride, w * 4);
        bmp.UnlockBits(data);
        return bmp;
    }
}
