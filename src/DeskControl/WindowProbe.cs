using System.Text;

namespace DeskControl;

internal static class WindowProbe
{
    public static InputWindow? Read(Native.POINT? point)
    {
        if (point == null) Session.Desktop();
        nint Hit() => point is { } at ? Native.WindowFromPoint(at) : Native.GetForegroundWindow();
        var hit = Hit();
        if (hit == 0) return null;
        var root = Native.GetAncestor(hit, Native.GA_ROOT);
        var identity = Identify(root);
        if (identity == null) return null;

        var surfaces = new List<WindowSurface>();
        if (!ReadSurfaces(root, identity.Value, surfaces)) return null;
        var owner = Native.GetAncestor(root, Native.GA_ROOTOWNER);
        if (owner != 0 && owner != root &&
            (Identify(owner) is not WindowIdentity ownerIdentity || !ReadSurfaces(owner, ownerIdentity, surfaces)))
            return null;
        var title = Native.Text(root);
        var currentHit = Hit();
        if (currentHit == 0 || Native.GetAncestor(currentHit, Native.GA_ROOT) != root || Identify(root) != identity)
            return null;
        return new(identity.Value, title, surfaces);
    }

    static WindowIdentity? Identify(nint window)
    {
        if (window == 0) return null;
        uint thread = Native.GetWindowThreadProcessId(window, out uint process);
        return thread == 0 || process == 0 ? null : new(window, thread, process);
    }

    static bool ReadSurfaces(nint root, WindowIdentity identity, List<WindowSurface> surfaces)
    {
        var surface = ReadSurface(root, identity.Process);
        if (surface == null) return false;
        surfaces.Add(surface);
        if (!surface.Process.Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
            return true;

        // The frame belongs to Windows. Its cross-process child identifies the actual app.
        var children = new HashSet<uint>();
        bool complete = true;
        Native.EnumChildWindows(root, (child, _) =>
        {
            if (!Native.IsWindowVisible(child)) return true;
            if (Identify(child) is not WindowIdentity childIdentity) return complete = false;
            if (childIdentity.Process == identity.Process || !children.Add(childIdentity.Process)) return true;
            var content = ReadSurface(child, childIdentity.Process);
            if (content == null) return complete = false;
            surfaces.Add(content);
            return true;
        }, 0);
        return complete && children.Count != 0;
    }

    static WindowSurface? ReadSurface(nint window, uint pid)
    {
        using var process = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (process.IsInvalid) return null;
        var path = new StringBuilder(1024);
        int length = path.Capacity;
        if (!Native.QueryFullProcessImageName(process, 0, path, ref length)) return null;
        var package = new StringBuilder(128);
        length = package.Capacity;
        int status = Native.GetPackageFamilyName(process, ref length, package);
        if (status != 0 && status != Native.APPMODEL_ERROR_NO_PACKAGE) return null;
        var processName = Path.GetFileName(path.ToString());
        return processName.Length == 0 ? null : new(processName, package.ToString(), Native.Class(window));
    }
}
