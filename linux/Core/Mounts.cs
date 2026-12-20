using System.Text;

namespace DiskPilot.Core;

public sealed class Volume
{
    public string Root, FileSystem, Device, Label = "";
    public bool Removable, Network;
    public long Total, Free, Available;
}

/// <summary>Mounted file systems, read from /proc/self/mountinfo.</summary>
public static class Mounts
{
    static readonly HashSet<string> Local = new()
    {
        "ext2", "ext3", "ext4", "btrfs", "xfs", "f2fs", "zfs", "bcachefs", "jfs", "reiserfs", "nilfs2",
        "ntfs", "ntfs3", "fuseblk", "vfat", "exfat", "hfsplus", "apfs",
    };
    static readonly HashSet<string> Remote = new() { "nfs", "nfs4", "cifs", "smb3", "fuse.sshfs", "fuse.rclone" };

    // mounts that are parts of the system rather than places where people keep files
    static readonly string[] Hidden = { "/boot", "/efi", "/snap", "/var/snap", "/var/lib/docker", "/var/lib/containers", "/var/lib/flatpak", "/run", "/proc", "/sys", "/dev", "/usr" };

    sealed record Entry(string Root, string Point, string Type, string Source, string Device);

    static List<Entry> Read()
    {
        var list = new List<Entry>();
        foreach (var line in File.ReadLines("/proc/self/mountinfo"))
        {
            // 36 35 98:0 /root /mount/point options optional-fields... - type source super-options
            int dash = line.IndexOf(" - ", StringComparison.Ordinal);
            if (dash < 0) continue;
            var a = line[..dash].Split(' ');
            var b = line[(dash + 3)..].Split(' ');
            if (a.Length >= 5 && b.Length >= 2) list.Add(new Entry(Unescape(a[3]), Unescape(a[4]), b[0], Unescape(b[1]), a[2]));
        }
        return list;
    }

    /// <summary>Spaces and a few other characters are written as octal escapes such as \040.</summary>
    public static string Unescape(string s)
    {
        if (!s.Contains('\\')) return s;
        var bytes = new List<byte>();
        var src = Encoding.UTF8.GetBytes(s);
        for (int i = 0; i < src.Length; i++)
        {
            if (src[i] == '\\' && i + 3 < src.Length && src[i + 1] is >= (byte)'0' and <= (byte)'3')
            {
                bytes.Add((byte)((src[i + 1] - '0') * 64 + (src[i + 2] - '0') * 8 + (src[i + 3] - '0')));
                i += 3;
            }
            else bytes.Add(src[i]);
        }
        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    /// <summary>Every mount point, used to stay on one file system while walking or deleting.</summary>
    public static HashSet<string> Points()
    {
        try { return Read().Select(m => m.Point).ToHashSet(); }
        catch { return new HashSet<string>(); }
    }

    public static bool IsPoint(string path) => Points().Contains(path.Length > 1 ? path.TrimEnd('/') : path);

    /// <summary>The drives a person would recognise: the system disk first, then everything else by path.</summary>
    public static List<Volume> Volumes()
    {
        var list = new List<Volume>();
        var seen = new HashSet<string>();
        List<Entry> entries;
        try { entries = Read(); } catch { return list; }

        // a later mount on the same point hides the earlier one
        foreach (var m in entries.GroupBy(e => e.Point).Select(g => g.Last()).OrderBy(e => e.Point != "/").ThenBy(e => e.Point, StringComparer.Ordinal))
        {
            bool root = m.Point == "/";
            if (!root)
            {
                if (!Local.Contains(m.Type) && !Remote.Contains(m.Type)) continue;
                if (Hidden.Any(h => m.Point == h || m.Point.StartsWith(h + "/", StringComparison.Ordinal)) && !m.Point.StartsWith("/run/media/", StringComparison.Ordinal)) continue;
                if (!Directory.Exists(m.Point)) continue; // single files bind-mounted by containers
            }
            if (!seen.Add(m.Device + "|" + m.Root)) continue; // the same folder mounted twice
            try
            {
                var d = new DriveInfo(m.Point);
                if (d.TotalSize <= 0) continue;
                list.Add(new Volume
                {
                    Root = m.Point, FileSystem = m.Type == "fuseblk" ? "ntfs" : m.Type, Device = m.Source, Label = LabelOf(m.Source),
                    Network = Remote.Contains(m.Type), Removable = IsRemovable(m),
                    Total = d.TotalSize, Free = d.TotalFreeSpace, Available = d.AvailableFreeSpace,
                });
            }
            catch { }
        }
        return list;
    }

    static bool IsRemovable(Entry m)
    {
        if (m.Point.StartsWith("/media/", StringComparison.Ordinal) || m.Point.StartsWith("/run/media/", StringComparison.Ordinal)) return true;
        try
        {
            string sys = new DirectoryInfo("/sys/dev/block/" + m.Device).ResolveLinkTarget(true)?.FullName;
            if (sys == null) return false;
            string flag = Path.Combine(sys, "removable");
            if (!File.Exists(flag)) flag = Path.Combine(Path.GetDirectoryName(sys)!, "removable"); // a partition: ask its disk
            return File.Exists(flag) && File.ReadAllText(flag).Trim() == "1";
        }
        catch { return false; }
    }

    static string LabelOf(string device)
    {
        try
        {
            if (!device.StartsWith("/dev/", StringComparison.Ordinal) || !Directory.Exists("/dev/disk/by-label")) return "";
            string real = new FileInfo(device).ResolveLinkTarget(true)?.FullName ?? device;
            foreach (var l in new DirectoryInfo("/dev/disk/by-label").GetFileSystemInfos())
                if (l.ResolveLinkTarget(true)?.FullName == real) return l.Name.Replace("\\x20", " ");
        }
        catch { }
        return "";
    }
}
