using System.Globalization;
using System.Text.RegularExpressions;

namespace DiskPilot.Core;

public enum AppKind { Deb, Rpm, Snap, Flatpak }

public sealed class AppEntry
{
    public string Name { get; set; }
    public string Detail { get; set; }      // source · version · publisher
    public AppKind Kind;
    public string Id;                       // package, snap or Flatpak id
    public bool UserInstall;                // Flatpak: installed for this user only
    public long Size;
    public string SizeText => Size > 0 ? Util.Size(Size) : "—";
}

/// <summary>Programs with a window (those that have a menu entry) from the system's packages, Snap and Flatpak.</summary>
public static class Apps
{
    public static List<AppEntry> Load()
    {
        var list = new List<AppEntry>();
        foreach (var source in new Func<List<AppEntry>>[] { Packages, Snaps, Flatpaks })
        {
            try { list.AddRange(source()); } catch { }
        }
        return list.OrderByDescending(a => a.Size).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // ---------- distribution packages ----------

    static List<AppEntry> Packages()
    {
        const string menu = "/usr/share/applications";
        if (!Directory.Exists(menu)) return new();
        var names = new Dictionary<string, string>(); // .desktop file -> title
        foreach (var f in Directory.GetFiles(menu, "*.desktop"))
        {
            try
            {
                var d = DesktopEntry.Load(f);
                if (!d.Is("NoDisplay") && !d.Is("Hidden") && d["Type"] == "Application" && d.DisplayName.Length > 0) names[f] = d.DisplayName;
            }
            catch { }
        }
        if (names.Count == 0) return new();

        if (Util.Has("dpkg-query"))
        {
            var owners = ParseOwners(Util.Capture("dpkg-query", new[] { "-S" }.Concat(names.Keys).ToArray()), names);
            if (owners.Count == 0) return new();
            return ParseDeb(Util.Capture("dpkg-query", new[] { "-W", "-f=${Package}\\t${Version}\\t${Installed-Size}\\t${Essential}\\t${Maintainer}\\n" }.Concat(owners.Keys).ToArray()), owners);
        }
        if (Util.Has("rpm"))
        {
            var list = new Dictionary<string, AppEntry>();
            foreach (var (file, title) in names)
            {
                var f = Util.Capture("rpm", "-qf", "--qf", "%{NAME}\\t%{VERSION}\\t%{SIZE}\\t%{VENDOR}\\n", file).Trim().Split('\t');
                if (f.Length == 4 && SafeName(f[0])) list.TryAdd(f[0], Entry(AppKind.Rpm, f[0], title, "RPM", f[1], f[3], long.TryParse(f[2], out long b) ? b : 0));
            }
            return list.Values.ToList();
        }
        return new();
    }

    /// <summary>Lines such as "firefox:amd64, other: /usr/share/applications/firefox.desktop".</summary>
    public static Dictionary<string, string> ParseOwners(string text, Dictionary<string, string> titles)
    {
        var owners = new Dictionary<string, string>();
        foreach (var line in text.Split('\n'))
        {
            int at = line.IndexOf(": /", StringComparison.Ordinal);
            if (at < 0 || !titles.TryGetValue(line[(at + 2)..].Trim(), out var title)) continue;
            string package = line[..at].Split(',')[0].Trim().Split(':')[0];
            if (SafeName(package)) owners.TryAdd(package, title);
        }
        return owners;
    }

    public static List<AppEntry> ParseDeb(string text, Dictionary<string, string> owners)
    {
        var list = new List<AppEntry>();
        foreach (var line in text.Split('\n'))
        {
            var f = line.TrimEnd('\r').Split('\t');
            if (f.Length < 5 || !owners.TryGetValue(f[0], out var title) || f[3] == "yes") continue;
            long.TryParse(f[2], out long kb);
            list.Add(Entry(AppKind.Deb, f[0], title, "APT", f[1], Regex.Replace(f[4], @"\s*<.*?>", ""), kb * 1024));
        }
        return list;
    }

    static AppEntry Entry(AppKind kind, string id, string title, string source, string version, string publisher, long size) => new()
    {
        Kind = kind, Id = id, Name = title, Size = size,
        Detail = string.Join("  ·  ", new[] { source, version, publisher == "(none)" ? "" : publisher, title.Equals(id, StringComparison.OrdinalIgnoreCase) ? "" : id }.Where(s => !string.IsNullOrWhiteSpace(s))),
    };

    // ---------- Snap and Flatpak ----------

    static List<AppEntry> Snaps() => Util.Has("snap") ? ParseSnaps(Util.Capture("snap", "list"),
        (name, rev) => Native.Stat("/var/lib/snapd/snaps/" + name + "_" + rev + ".snap", out var st) ? st.DiskSize : 0) : new();

    public static List<AppEntry> ParseSnaps(string text, Func<string, string, long> size)
    {
        var list = new List<AppEntry>();
        foreach (var line in text.Split('\n').Skip(1))
        {
            var f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (f.Length < 6 || !SafeName(f[0])) continue;
            if (f[^1].Split(',').Any(n => n is "base" or "snapd" or "core" or "gadget" or "kernel" or "disabled") || f[0] is "snapd" or "bare" || f[0].StartsWith("gnome-", StringComparison.Ordinal) && char.IsDigit(f[0][6])) continue;
            list.Add(Entry(AppKind.Snap, f[0], f[0], "Snap", f[1], f[4].TrimEnd('*'), size(f[0], f[2])));
        }
        return list;
    }

    static List<AppEntry> Flatpaks() => Util.Has("flatpak") ? ParseFlatpaks(Util.Capture("flatpak", "list", "--app", "--columns=application,name,version,size,installation")) : new();

    public static List<AppEntry> ParseFlatpaks(string text)
    {
        var list = new List<AppEntry>();
        foreach (var line in text.Split('\n'))
        {
            var f = line.TrimEnd('\r').Split('\t');
            if (f.Length < 5 || !SafeName(f[0])) continue;
            var e = Entry(AppKind.Flatpak, f[0], f[1], "Flatpak", f[2], "", ParseSize(f[3]));
            e.UserInstall = f[4].Trim() == "user";
            list.Add(e);
        }
        return list;
    }

    /// <summary>"1.2 GB" as printed by Flatpak (decimal units, possibly with a no-break space).</summary>
    public static long ParseSize(string s)
    {
        var m = Regex.Match(s, @"([\d.,]+)\s*([kKMGT]?)B?");
        if (!m.Success || !double.TryParse(m.Groups[1].Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) return 0;
        return (long)(v * m.Groups[2].Value switch { "k" or "K" => 1e3, "M" => 1e6, "G" => 1e9, "T" => 1e12, _ => 1 });
    }

    // ---------- removal ----------

    public static bool SafeName(string id) => Regex.IsMatch(id, @"\A[A-Za-z0-9][A-Za-z0-9+._-]*\z");

    // removing any of these would leave the computer without a desktop, network or package manager
    static readonly HashSet<string> Vital = new()
    {
        "gnome-shell", "gdm3", "gdm", "lightdm", "sddm", "plasma-desktop", "plasma-workspace", "cinnamon", "cinnamon-session", "xfce4-session", "mate-session-manager", "budgie-desktop",
        "cosmic-session", "xserver-xorg-core", "xwayland", "mutter", "kwin-wayland", "kwin-x11", "systemd", "systemd-sysv", "network-manager", "NetworkManager", "sudo", "polkitd", "pkexec",
        "apt", "dpkg", "dnf", "dnf5", "rpm", "snapd", "flatpak", "bash", "coreutils", "grub-common", "dbus",
    };

    public static List<string> VitalAmong(IEnumerable<string> packages) => packages.Where(Vital.Contains).ToList();

    /// <summary>Every package that would go together with this one, according to the package manager's own dry run.</summary>
    public static List<string> AlsoRemoved(AppEntry app)
    {
        var all = new List<string>();
        if (app.Kind == AppKind.Deb)
            Util.Run("apt-get", new[] { "-s", "remove", app.Id }, l => { var m = Regex.Match(l, @"^Remv (\S+)"); if (m.Success) lock (all) all.Add(m.Groups[1].Value); }, 60000);
        else if (app.Kind == AppKind.Rpm)
            Util.Run("dnf", new[] { "remove", "--assumeno", app.Id }, l => { var m = Regex.Match(l, @"^\s+(\S+)\s+(?:x86_64|aarch64|noarch|i686)\s"); if (m.Success) lock (all) all.Add(m.Groups[1].Value); }, 60000);
        return all.Where(p => p != app.Id).Distinct().ToList();
    }

    /// <summary>Uninstalls with the matching package manager. Returns its exit code.</summary>
    public static int Uninstall(AppEntry app, Action<string> log)
    {
        if (!SafeName(app.Id)) throw new ArgumentException(app.Id);
        return app.Kind switch
        {
            AppKind.Deb => Util.RunRoot(new[] { "env", "DEBIAN_FRONTEND=noninteractive", "apt-get", "remove", "-y", app.Id }, log),
            AppKind.Rpm => Util.RunRoot(new[] { "dnf", "remove", "-y", app.Id }, log),
            AppKind.Snap => Util.RunRoot(new[] { "snap", "remove", app.Id }, log),
            _ => Util.Run("flatpak", new[] { "uninstall", app.UserInstall ? "--user" : "--system", "-y", app.Id }, log), // asks for the password itself
        };
    }
}
