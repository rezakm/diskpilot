namespace DiskPilot.Core;

public sealed class DevItem : Obs
{
    public string Path { get; set; }
    public string Kind { get; set; }
    public string AgeText { get; set; }
    public long Size;
    public DateTime LastTouched;
    public string SizeText => Util.Size(Size);

    bool _checked;
    public bool Checked { get => _checked; set => Set(ref _checked, value); }
}

/// <summary>Folders that belong to the system or to installed programs, shared by the duplicate and project searches.</summary>
public static class SystemPaths
{
    static readonly string[] Roots = { "/bin", "/boot", "/dev", "/etc", "/lib", "/lib32", "/lib64", "/nix", "/opt", "/proc", "/root", "/run", "/sbin", "/snap", "/sys", "/usr", "/var" };

    public static bool Contains(string path)
    {
        foreach (var r in Roots)
            if (path.StartsWith(r, StringComparison.Ordinal) && (path.Length == r.Length || path[r.Length] == '/') && !path.StartsWith("/run/media/", StringComparison.Ordinal)) return true;

        // hidden folders at the top of the home folder (.cache, .config, .local, .vscode …) hold files that tools rely on
        string home = Dirs.Home + "/";
        return path.StartsWith(home, StringComparison.Ordinal) && (path[home.Length..].StartsWith('.') || path[home.Length..].StartsWith("snap/", StringComparison.Ordinal));
    }
}

/// <summary>
/// Finds regenerable dependency / build folders inside software projects (node_modules, .venv, bin/obj, target, build…)
/// together with how long the project itself has been untouched.
/// </summary>
public sealed class DevScanner
{
    FastScanner _scanner;
    public long FilesSeen => _scanner?.FilesSeen ?? 0;
    public void Stop() { if (_scanner != null) _scanner.Cancel = true; }
    public long MinSize = 20L * 1024 * 1024;

    static bool Has(string dir, params string[] names) => names.Any(n => File.Exists(System.IO.Path.Combine(dir, n)));
    static bool HasPattern(string dir, params string[] patterns)
    {
        try { return patterns.Any(p => Directory.EnumerateFiles(dir, p).Any()); } catch { return false; }
    }

    /// <summary>Returns the artifact kind when <paramref name="name"/> inside <paramref name="parent"/> is a known regenerable folder.</summary>
    public static string Classify(string name, string parent, string full)
    {
        switch (name)
        {
            case "node_modules": return Has(parent, "package.json") ? "node_modules" : null;
            case ".next": case ".nuxt": case ".turbo": case ".parcel-cache": case ".angular": case ".svelte-kit":
                return Has(parent, "package.json") ? "JS build cache" : null;
            case ".venv": case "venv": case "env":
                return Has(full, "pyvenv.cfg") ? "Python venv" : null;
            case "target": return Has(parent, "Cargo.toml") ? "Rust target" : Has(parent, "pom.xml") ? "Maven target" : null;
            case "bin": case "obj":
                return HasPattern(parent, "*.csproj", "*.fsproj", "*.vbproj") ? ".NET " + name : null;
            case "build":
                return Has(parent, "build.gradle", "build.gradle.kts") ? "Gradle build" : Has(parent, "pubspec.yaml") ? "Flutter build" : null;
            case ".gradle": return Has(parent, "build.gradle", "build.gradle.kts", "settings.gradle", "settings.gradle.kts") ? "Gradle cache" : null;
            case ".dart_tool": return Has(parent, "pubspec.yaml") ? "Dart tool cache" : null;
            default: return null;
        }
    }

    static readonly HashSet<string> Artifacts = new()
    {
        "node_modules", ".next", ".nuxt", ".turbo", ".parcel-cache", ".angular", ".svelte-kit", ".venv", "venv", "env",
        "target", "bin", "obj", "build", ".gradle", ".dart_tool", ".git", ".vs", ".idea", "dist", "__pycache__",
    };

    public List<DevItem> Find(string root)
    {
        _scanner = new FastScanner { BigFileThreshold = long.MaxValue };
        var tree = _scanner.Scan(root);
        if (_scanner.Cancel) return null;
        var items = new List<DevItem>();

        void Walk(DirNode n, string path)
        {
            if (n.Children == null) return;
            foreach (var c in n.Children)
            {
                string full = path.TrimEnd('/') + "/" + c.Name;
                if (c.Size < MinSize || SystemPaths.Contains(full)) continue; // nothing below can reach the minimum either

                string kind = Classify(c.Name, path, full);
                if (kind == null)
                {
                    if (c.Name != "node_modules") Walk(c, full);
                    continue;
                }

                // "last touched" looks at the project's own files, not at the generated folders
                long newest = n.OwnNewest;
                foreach (var s in n.Children)
                    if (!Artifacts.Contains(s.Name) && s.Newest > newest) newest = s.Newest;
                items.Add(new DevItem
                {
                    Path = full, Kind = kind, Size = c.Size,
                    LastTouched = newest > 0 ? DateTimeOffset.FromUnixTimeSeconds(newest).LocalDateTime : DateTime.MinValue,
                });
            }
        }

        Walk(tree, tree.FullPath);
        return items.OrderByDescending(i => i.Size).ToList();
    }

    /// <summary>Deletes one artifact folder. Returns true when it is gone.</summary>
    public static bool Delete(string path)
    {
        // the project may have changed since the scan: check again that this really is a generated folder
        if (Classify(System.IO.Path.GetFileName(path), System.IO.Path.GetDirectoryName(path), path) == null || Util.IsLink(path)) return false;
        if (Settings.RecycleDeletes) { try { Trash.Put(path); } catch { } }
        else Remover.Delete(path, out _);
        return !Directory.Exists(path);
    }
}
