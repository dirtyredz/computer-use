using System.Text.Json;

namespace DeskSpike;

/// <summary>Writes JSON + PNG evidence under the MAIN checkout's .tmp/s0 (survives worktree pruning).</summary>
internal static class Evidence
{
    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true, IncludeFields = true };

    public static string Root { get; } = ResolveRoot();

    static string ResolveRoot()
    {
        var env = Environment.GetEnvironmentVariable("DESKSPIKE_OUT");
        if (!string.IsNullOrEmpty(env)) return Directory.CreateDirectory(env).FullName;
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var git = Path.Combine(dir.FullName, ".git");
            if (Directory.Exists(git)) return Make(dir.FullName);
            if (File.Exists(git))
            {
                // linked worktree: "gitdir: <main>/.git/worktrees/<name>"
                var line = File.ReadAllText(git).Trim();
                var gitdir = line.StartsWith("gitdir:") ? line[7..].Trim() : "";
                var main = Directory.GetParent(gitdir)?.Parent?.Parent?.FullName;
                return Make(main ?? dir.FullName);
            }
            dir = dir.Parent;
        }
        throw new InvalidOperationException("repo root not found");
    }

    static string Make(string repo) => Directory.CreateDirectory(Path.Combine(repo, ".tmp", "s0")).FullName;

    public static string NewId(string prefix) => $"{prefix}-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}";

    public static string Write(string name, object payload)
    {
        var path = Path.Combine(Root, name.EndsWith(".json") ? name : name + ".json");
        File.WriteAllText(path, JsonSerializer.Serialize(payload, Json));
        return path;
    }

    /// <summary>Typed text never reaches evidence: length plus the first 8 hex chars of its SHA-256.</summary>
    public static string Describe(string text) =>
        $"len={text.Length} sha256={Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)))[..8].ToLowerInvariant()}";

    /// <summary>Command-line args for evidence with every typed-text value (--text, and the E1/E5 --probe) replaced by Describe().</summary>
    public static string[] RedactArgs(string[] args)
    {
        var o = (string[])args.Clone();
        for (var i = 0; i + 1 < o.Length; i++) if (o[i] is "--text" or "--probe") o[i + 1] = Describe(o[i + 1]);
        return o;
    }

    public static string PathFor(string file) => Path.Combine(Root, file);

    public static T? Read<T>(string name)
    {
        var path = Path.Combine(Root, name);
        return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path)) : default;
    }
}

