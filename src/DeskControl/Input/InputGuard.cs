namespace DeskControl;

internal readonly record struct WindowIdentity(nint Handle, uint Thread, uint Process);
internal sealed record WindowSurface(string Process, string Package, string Class);
internal sealed record InputWindow(WindowIdentity Identity, string Title, IReadOnlyList<WindowSurface> Surfaces);

internal static class InputGuard
{
    static readonly HashSet<string> RemoteProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "mstsc.exe", "msrdc.exe", "msrdcw.exe", "rdclient.windows.exe", "windows365.exe", "windowsapp.exe",
    };
    static readonly HashSet<string> RemotePackages = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft.RemoteDesktop_8wekyb3d8bbwe", "MicrosoftCorporationII.Windows365_8wekyb3d8bbwe",
    };
    static readonly HashSet<string> RemoteClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "TscShellContainerClass", "TscShellAxHostClass",
    };
    static readonly HashSet<string> CredentialProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "LogonUI.exe", "LockApp.exe", "CredentialUIBroker.exe", "Microsoft.AAD.BrokerPlugin.exe",
        "CloudExperienceHostBroker.exe",
    };
    static readonly HashSet<string> CredentialPackages = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft.AAD.BrokerPlugin_cw5n1h2txyewy", "Microsoft.LockApp_cw5n1h2txyewy",
        "Microsoft.Windows.CloudExperienceHost_cw5n1h2txyewy",
    };

    public static string? ValidateTarget(string? value)
    {
        if (value == null) return null;
        var target = value.Trim();
        if (target.Count(char.IsLetterOrDigit) < 4)
            throw new Refusal("remote_target must be a specific window title substring with at least four letters or digits", "ok") { Code = "args" };
        return target;
    }

    public static void Require(Session session, Func<Native.POINT?, InputWindow?> probe, Native.POINT? point)
    {
        var foreground = RequireWindow(probe(null), session.RemoteTarget, "foreground window");
        if (session.LatestFrame?.Foreground is not WindowIdentity seen || foreground.Identity != seen)
            throw ScreenshotRequired();
        if (point is { } at)
            RequireWindow(probe(at), session.RemoteTarget, "window under the pointer");
    }

    internal static Refusal ScreenshotRequired() =>
        new("take a screenshot before input: the foreground window changed or this session has no current screenshot", "covered")
            { Code = "input:screenshot" };

    static InputWindow RequireWindow(InputWindow? window, string? target, string location)
    {
        if (window == null || window.Surfaces.Count == 0 || window.Surfaces.Any(s => s.Process.Length == 0))
            throw new Refusal($"cannot identify the {location}; return to an identifiable window and take a screenshot", "covered")
                { Code = "input:unknown-window" };
        if (window.Surfaces.Any(s => CredentialProcesses.Contains(s.Process) || CredentialPackages.Contains(s.Package)))
            throw new Refusal($"the {location} is a local sign-in, lock or credential surface; return to your work window and take a screenshot", "covered")
                { Code = "input:credentials" };
        if (window.Surfaces.Any(s => RemoteProcesses.Contains(s.Process) || RemotePackages.Contains(s.Package) || RemoteClasses.Contains(s.Class)) &&
            (target == null || !window.Title.Contains(target, StringComparison.OrdinalIgnoreCase)))
            throw new Refusal($"the {location} is a remote desktop outside the declared target. Only a lead whose job is to drive that remote machine may call pick_target with remote_target set to a specific substring of its window title (at least four letters or digits). Then take a screenshot with the intended foreground window", "covered")
                { Code = "input:remote" };
        return window;
    }
}
