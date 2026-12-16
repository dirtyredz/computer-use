using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace DeskControl;

internal sealed class FrameStore : IDisposable
{
    readonly string root, session, log;
    public string Root => root;
    readonly Queue<string> frames = new();
    readonly FileStream active;
    bool closed;

    static void Check(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new Refusal("reparse point");
    }

    static void Private(string directory)
    {
        var acl = new DirectorySecurity();
        acl.SetAccessRuleProtection(true, false);
        using var user = WindowsIdentity.GetCurrent();
        acl.AddAccessRule(new FileSystemAccessRule(user.User!, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        new DirectoryInfo(directory).Create(acl);
        Check(directory);
    }

    public FrameStore(string project)
    {
        var dir = new DirectoryInfo(project);
        if (!dir.Exists || dir.FullName.StartsWith(@"\\", StringComparison.Ordinal)) throw new Refusal("local project required");
        for (var p = dir; p != null; p = p.Parent) Check(p.FullName);
        var temp = Directory.CreateDirectory(Path.Combine(dir.FullName, ".tmp")).FullName;
        Check(temp);
        root = Path.Combine(temp, "desk");
        Private(root);
        foreach (var old in Directory.EnumerateDirectories(root))
        {
            if (!Guid.TryParseExact(Path.GetFileName(old), "N", out _)) continue;
            try
            {
                Check(old);
                var marker = Path.Combine(old, ".active");
                if (!File.Exists(marker)) continue;
                Check(marker);
                using (File.Open(marker, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
                Clean(old);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or Refusal) { }
        }
        var id = Guid.NewGuid().ToString("N");
        log = Path.Combine(root, id + ".jsonl");
        session = Path.Combine(root, id);
        Private(session);
        active = File.Open(Path.Combine(session, ".active"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var file = File.Open(log, FileMode.CreateNew);
    }

    void Verify()
    {
        for (var p = new DirectoryInfo(root); p != null; p = p.Parent) Check(p.FullName);
    }

    public string Save(byte[] png)
    {
        lock (frames)
        {
            if (closed) throw new Refusal("session ended");
            Verify();
            Check(session);
            var path = Path.Combine(session, Guid.NewGuid().ToString("N") + ".png");
            using var file = File.Open(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            file.Write(png);
            frames.Enqueue(path);
            while (frames.Count > 3) File.Delete(frames.Dequeue());
            return path;
        }
    }

    /// <summary>Deletes this session's frames (target stopped); the session and its log stay open.</summary>
    public void Purge()
    {
        lock (frames)
        {
            if (closed) return;
            Verify();
            Check(session);
            while (frames.Count > 0) { File.Delete(frames.Peek()); frames.Dequeue(); }
        }
    }

    public void Record(string action, long ms, string state, string? text = null, int? x = null, int? y = null,
        int? amount = null, long? sinceApproval = null, string? reason = null)
    {
        Verify();
        Check(log);
        var line = JsonSerializer.Serialize(new
        {
            utc = DateTime.UtcNow, action, ms, state, x, y, amount, approval_ms = sinceApproval, reason,
            length = text?.Length,
            sha256 = text == null ? null : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..8]
        });
        File.AppendAllText(log, line + "\n");
    }

    static void Clean(string path)
    {
        Check(path);
        foreach (var file in Directory.EnumerateFiles(path, "*.png"))
            if (Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out _)) File.Delete(file);
        File.Delete(Path.Combine(path, ".active"));
        Directory.Delete(path);
    }

    public void Dispose()
    {
        lock (frames)
        {
            if (closed) return;
            closed = true;
            active.Dispose();
            Verify();
            Clean(session);
        }
    }
}
