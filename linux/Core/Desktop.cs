namespace DiskPilot.Core;

/// <summary>The [Desktop Entry] part of a .desktop file.</summary>
public sealed class DesktopEntry
{
    public string File;
    readonly Dictionary<string, string> _keys = new();

    public string this[string key] => _keys.TryGetValue(key, out var v) ? v : "";
    public bool Is(string key) => this[key].Equals("true", StringComparison.OrdinalIgnoreCase);
    public bool IsFalse(string key) => this[key].Equals("false", StringComparison.OrdinalIgnoreCase);

    /// <summary>Name in the app's language when the file has one.</summary>
    public string DisplayName => this["Name[" + L.Current.Code + "]"] is { Length: > 0 } n ? n : this["Name"];

    public static DesktopEntry Load(string file)
    {
        var d = new DesktopEntry { File = file };
        bool inside = false;
        foreach (var raw in System.IO.File.ReadLines(file))
        {
            string line = raw.Trim();
            if (line.StartsWith('[')) { inside = line == "[Desktop Entry]"; continue; }
            int eq = line.IndexOf('=');
            if (inside && eq > 0 && line[0] != '#') d._keys.TryAdd(line[..eq].Trim(), line[(eq + 1)..].Trim());
        }
        return d;
    }

    /// <summary>Returns the file's text with keys of [Desktop Entry] replaced, added, or removed (null value).</summary>
    public static string WithKeys(string text, params (string Key, string Value)[] changes)
    {
        var result = new List<string>();
        bool inside = false, written = false;
        void Write()
        {
            if (written) return;
            written = true;
            // keep blank lines at the end of the section after the new keys
            int at = result.Count;
            while (at > 0 && result[at - 1].Trim().Length == 0) at--;
            result.InsertRange(at, changes.Where(c => c.Value != null).Select(c => c.Key + "=" + c.Value));
        }
        foreach (var line in text.Replace("\r", "").TrimEnd('\n').Split('\n'))
        {
            string t = line.Trim();
            if (t.StartsWith('['))
            {
                if (inside) Write();
                inside = t == "[Desktop Entry]";
            }
            else if (inside && changes.Any(c => t.StartsWith(c.Key + "=", StringComparison.Ordinal) || t.StartsWith(c.Key + " =", StringComparison.Ordinal))) continue;
            result.Add(line);
        }
        if (inside) Write();
        return string.Join("\n", result) + "\n";
    }

    /// <summary>Quotes a program path for an Exec= line.</summary>
    public static string Quote(string path) => "\"" + path.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("`", "\\`").Replace("$", "\\$").Replace("%", "%%") + "\"";
}

public sealed class StartupEntry : Obs
{
    public string Name { get; set; }
    public string Command { get; set; }
    public string Source { get; set; }
    public string FileName;     // "name.desktop"
    public string SystemFile;   // the copy in /etc/xdg/autostart, if there is one

    bool _enabled;
    public bool Enabled { get => _enabled; set => Set(ref _enabled, value); }
}

/// <summary>
/// Programs that start with the desktop session (XDG autostart). Turning one off writes the standard Hidden key to the
/// user's own copy, as GNOME Tweaks and KDE's settings do; files of the system are never changed.
/// </summary>
public static class Startup
{
    const string Marker = "X-DiskPilot-Disabled";
    public static string UserDir => Path.Combine(Dirs.Config, "autostart");
    static string[] SystemDirs => (Environment.GetEnvironmentVariable("XDG_CONFIG_DIRS") is { Length: > 0 } d ? d : "/etc/xdg").Split(':').Select(x => Path.Combine(x, "autostart")).ToArray();

    public static List<StartupEntry> Load()
    {
        var system = new Dictionary<string, string>();
        foreach (var dir in SystemDirs)
            foreach (var f in Files(dir)) system.TryAdd(Path.GetFileName(f), f);
        var user = Files(UserDir).ToDictionary(f => Path.GetFileName(f)!);

        var list = new List<StartupEntry>();
        var desktops = (Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries);
        foreach (var name in system.Keys.Union(user.Keys))
        {
            try
            {
                system.TryGetValue(name, out var sys);
                var e = DesktopEntry.Load(user.TryGetValue(name, out var own) ? own : sys);
                var info = sys != null ? DesktopEntry.Load(sys) : e; // our override may be shorter than the original
                if (info.Is("NoDisplay") || info["Exec"].Length == 0) continue; // parts of the desktop itself
                if (desktops.Length > 0)
                {
                    var only = info["OnlyShowIn"].Split(';', StringSplitOptions.RemoveEmptyEntries);
                    if (only.Length > 0 && !only.Intersect(desktops).Any()) continue;
                    if (info["NotShowIn"].Split(';', StringSplitOptions.RemoveEmptyEntries).Intersect(desktops).Any()) continue;
                }
                list.Add(new StartupEntry
                {
                    Name = info.DisplayName.Length > 0 ? info.DisplayName : Path.GetFileNameWithoutExtension(name), Command = info["Exec"],
                    Source = sys != null ? L.T("همهٔ کاربران") : L.T("کاربر"), FileName = name, SystemFile = sys,
                    Enabled = !e.Is("Hidden") && !e.IsFalse("X-GNOME-Autostart-enabled"),
                });
            }
            catch { }
        }
        return list.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    static string[] Files(string dir)
    {
        try { return Directory.Exists(dir) ? Directory.GetFiles(dir, "*.desktop") : Array.Empty<string>(); }
        catch { return Array.Empty<string>(); }
    }

    public static void Set(StartupEntry e, bool enabled)
    {
        Directory.CreateDirectory(UserDir);
        string own = Path.Combine(UserDir, e.FileName);
        bool exists = File.Exists(own);
        if (enabled)
        {
            if (!exists) return;
            if (e.SystemFile != null && DesktopEntry.Load(own).Is(Marker)) { File.Delete(own); return; } // only our override existed
            File.WriteAllText(own, DesktopEntry.WithKeys(File.ReadAllText(own), ("Hidden", null), ("X-GNOME-Autostart-enabled", null)));
        }
        else if (exists) File.WriteAllText(own, DesktopEntry.WithKeys(File.ReadAllText(own), ("Hidden", "true")));
        else File.WriteAllText(own, DesktopEntry.WithKeys(File.ReadAllText(e.SystemFile), ("Hidden", "true"), (Marker, "true")));
    }

    // ---------- DiskPilot's own entry ----------

    static string OwnFile => Path.Combine(UserDir, "diskpilot.desktop");

    public static bool SelfEnabled
    {
        get { try { return File.Exists(OwnFile) && !DesktopEntry.Load(OwnFile).Is("Hidden"); } catch { return false; } }
        set
        {
            try
            {
                if (!value) { File.Delete(OwnFile); return; }
                Directory.CreateDirectory(UserDir);
                File.WriteAllText(OwnFile, "[Desktop Entry]\nType=Application\nName=DiskPilot\nExec=" + DesktopEntry.Quote(Util.ExePath) + " --tray\nIcon=diskpilot\nTerminal=false\n");
            }
            catch { }
        }
    }
}
