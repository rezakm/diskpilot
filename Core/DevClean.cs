using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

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

public sealed class VhdxInfo
{
    public string Path { get; set; }
    public string SizeText { get; set; }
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
    public bool Cancelled => _scanner != null && _scanner.Cancel;

    const long MinSize = 20L * 1024 * 1024;

    static bool Has(string dir, params string[] names) => names.Any(n => File.Exists(System.IO.Path.Combine(dir, n)));
    static bool HasPattern(string dir, params string[] patterns)
    {
        try { return patterns.Any(p => Directory.EnumerateFiles(dir, p).Any()); } catch { return false; }
    }

    /// <summary>Returns the artifact kind when <paramref name="name"/> inside <paramref name="parent"/> is a known regenerable folder.</summary>
    static string Classify(string name, string parent, string full)
    {
        switch (name.ToLowerInvariant())
        {
            case "node_modules": return Has(parent, "package.json") ? "node_modules" : null;
            case ".next": case ".nuxt": case ".turbo": case ".parcel-cache": case ".angular": case ".svelte-kit":
                return Has(parent, "package.json") ? "JS build cache" : null;
            case ".venv": case "venv": case "env":
                return Has(full, "pyvenv.cfg") ? "Python venv" : null;
            case "target": return Has(parent, "Cargo.toml") ? "Rust target" : Has(parent, "pom.xml") ? "Maven target" : null;
            case "bin": case "obj":
                return HasPattern(parent, "*.csproj", "*.fsproj", "*.vbproj") ? ".NET " + name.ToLowerInvariant() : null;
            case "build":
                return Has(parent, "build.gradle", "build.gradle.kts") ? "Gradle build" : Has(parent, "pubspec.yaml") ? "Flutter build" : null;
            case ".gradle": return Has(parent, "build.gradle", "build.gradle.kts", "settings.gradle", "settings.gradle.kts") ? "Gradle cache" : null;
            case ".dart_tool": return Has(parent, "pubspec.yaml") ? "Dart tool cache" : null;
            case "pods": return Has(parent, "Podfile") ? "CocoaPods" : null;
            default: return null;
        }
    }

    static readonly HashSet<string> Artifacts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "node_modules", ".next", ".nuxt", ".turbo", ".parcel-cache", ".angular", ".svelte-kit", ".venv", "venv", "env",
        "target", "bin", "obj", "build", ".gradle", ".dart_tool", "pods", ".git", ".vs", ".idea", "dist", "__pycache__",
    };

    static readonly string[] SkipMarks = { @":\Windows", @"\Program Files", @":\ProgramData", @"\$Recycle.Bin", @"\System Volume Information", @"\AppData" };
    static readonly Regex ToolFolder = new Regex(@"^[A-Za-z]:\\Users\\[^\\]+\\\.[^\\]+$", RegexOptions.Compiled);

    public List<DevItem> Find(string root)
    {
        _scanner = new FastScanner { BigFileThreshold = long.MaxValue };
        var tree = _scanner.Scan(root);
        var items = new List<DevItem>();
        if (_scanner.Cancel) return null;

        void Walk(DirNode n, string path)
        {
            if (n.Children == null) return;
            foreach (var c in n.Children)
            {
                string full = path.TrimEnd('\\') + "\\" + c.Name;
                if (SkipMarks.Any(m => full.IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0) || ToolFolder.IsMatch(full)) continue;

                string kind = c.Size >= MinSize ? Classify(c.Name, path, full) : null;
                if (kind == null)
                {
                    if (!c.Name.Equals("node_modules", StringComparison.OrdinalIgnoreCase)) Walk(c, full);
                    continue;
                }

                // "last touched" looks at the project's own files, not at the generated folders
                long newest = n.OwnNewest;
                foreach (var s in n.Children)
                    if (!Artifacts.Contains(s.Name) && s.Newest > newest) newest = s.Newest;
                DateTime touched;
                try { touched = newest > 0 ? DateTime.FromFileTimeUtc(newest).ToLocalTime() : DateTime.MinValue; }
                catch { touched = DateTime.MinValue; }

                items.Add(new DevItem { Path = full, Kind = kind, Size = c.Size, LastTouched = touched });
            }
        }

        Walk(tree, tree.FullPath);
        return items.OrderByDescending(i => i.Size).ToList();
    }

    /// <summary>Deletes one artifact folder. Returns true when it is gone.</summary>
    public static bool Delete(string path)
    {
        if (Settings.RecycleDeletes) Shell.Recycle(new[] { path });
        else Util.Run("cmd.exe", "/c rd /s /q \"" + path + "\"");
        return !Directory.Exists(path);
    }
}

/// <summary>Docker and WSL keep their data in growing virtual disks; these helpers report and shrink them.</summary>
public static class DevTools
{
    public static bool DockerAvailable()
    {
        try { return Util.Run("where.exe", "docker", null, 5000) == 0; } catch { return false; }
    }

    public static List<VhdxInfo> FindVhdx()
    {
        var found = new List<string>();
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        foreach (var dir in new[] { System.IO.Path.Combine(local, "wsl"), System.IO.Path.Combine(local, "Docker"), System.IO.Path.Combine(local, "Packages") })
        {
            try
            {
                if (!Directory.Exists(dir)) continue;
                // Packages is huge: only look where WSL distributions keep their disk
                if (dir.EndsWith("Packages"))
                {
                    foreach (var p in Directory.GetDirectories(dir))
                    {
                        string ls = System.IO.Path.Combine(p, "LocalState");
                        if (Directory.Exists(ls)) found.AddRange(Directory.GetFiles(ls, "*.vhdx"));
                    }
                }
                else found.AddRange(Directory.GetFiles(dir, "*.vhdx", SearchOption.AllDirectories));
            }
            catch { }
        }
        return found.Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(f => new { f, len = new FileInfo(f).Length }).OrderByDescending(x => x.len)
            .Select(x => new VhdxInfo { Path = x.f, SizeText = Util.Size(x.len) }).ToList();
    }

    /// <summary>Shrinks a WSL/Docker virtual disk to the space it really uses. Needs admin; WSL (and Docker) are shut down first.</summary>
    public static void CompactVhdx(string path, Action<string> log)
    {
        long before = new FileInfo(path).Length;
        log("> wsl --shutdown");
        Util.Run("wsl.exe", "--shutdown", null, 60000);
        System.Threading.Thread.Sleep(3000);

        string script = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "diskpilot-compact.txt");
        File.WriteAllText(script, "select vdisk file=\"" + path + "\"\r\nattach vdisk readonly\r\ncompact vdisk\r\ndetach vdisk\r\n");
        log("> diskpart: compact vdisk");
        int code = Util.Run("diskpart.exe", "/s \"" + script + "\"", log);
        try { File.Delete(script); } catch { }

        long after = new FileInfo(path).Length;
        log((code == 0 ? "Done: " : "diskpart exit code " + code + ": ") + StripMarks(Util.Size(before)) + " -> " + StripMarks(Util.Size(after)));
    }

    static string StripMarks(string s) => s.Replace("‪", "").Replace("‬", "");
}
