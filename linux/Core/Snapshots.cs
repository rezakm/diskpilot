using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace DiskPilot.Core;

public sealed class SnapInfo
{
    public string File;
    public DateTime Time;
    public override string ToString() => Time.ToString("yyyy-MM-dd  HH:mm");
}

/// <summary>
/// Remembers folder sizes from earlier scans so a new scan can show exactly what grew or shrank.
/// Stored per scanned folder in ~/.local/share/diskpilot/snapshots; the newest 12 are kept.
/// </summary>
public static class Snapshots
{
    public const int MaxDepth = 6;
    public const long MinSize = 5L * 1024 * 1024;
    const int Keep = 12;

    static string Dir => Path.Combine(Dirs.AppData, "snapshots");

    // a short hash of the path: mount points can contain any character
    static string Prefix(string root) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root)))[..10].ToLowerInvariant() + "_";

    public static void Save(DirNode root)
    {
        Directory.CreateDirectory(Dir);
        string rootPath = root.FullPath;
        var sb = new StringBuilder();
        void Walk(DirNode n, string path, int depth)
        {
            sb.Append(n.Size).Append('|').Append(path.Replace("\n", "\\n")).Append('\n');
            if (n.Children == null || depth >= MaxDepth) return;
            foreach (var c in n.Children)
                if (c.Size >= MinSize) Walk(c, path.TrimEnd('/') + "/" + c.Name, depth + 1);
        }
        Walk(root, rootPath, 0);
        File.WriteAllText(Path.Combine(Dir, Prefix(rootPath) + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".txt"), sb.ToString());

        foreach (var old in List(rootPath).Skip(Keep))
        {
            try { File.Delete(old.File); } catch { }
        }
    }

    /// <summary>Earlier snapshots of this folder, newest first.</summary>
    public static List<SnapInfo> List(string root)
    {
        var list = new List<SnapInfo>();
        try
        {
            if (!Directory.Exists(Dir)) return list;
            string prefix = Prefix(root);
            foreach (var f in Directory.GetFiles(Dir, prefix + "*.txt"))
                if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(f)[prefix.Length..], "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t))
                    list.Add(new SnapInfo { File = f, Time = t });
        }
        catch { }
        return list.OrderByDescending(s => s.Time).ToList();
    }

    public static Dictionary<string, long> Load(SnapInfo snap)
    {
        var map = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var line in File.ReadLines(snap.File))
        {
            int bar = line.IndexOf('|');
            if (bar > 0 && long.TryParse(line[..bar], out long size)) map[line[(bar + 1)..].Replace("\\n", "\n")] = size;
        }
        return map;
    }
}
