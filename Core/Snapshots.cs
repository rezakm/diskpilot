using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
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
/// Stored per drive in %LOCALAPPDATA%\DiskPilot\snapshots (a few hundred KB each, the newest 12 are kept).
/// </summary>
public static class Snapshots
{
    public const int MaxDepth = 6;
    public const long MinSize = 5L * 1024 * 1024;
    const int Keep = 12;

    static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DiskPilot", "snapshots");

    static string Prefix(string root) => char.ToUpperInvariant(root[0]) + "_";

    public static void Save(DirNode root)
    {
        Directory.CreateDirectory(Dir);
        string rootPath = root.FullPath;
        var sb = new StringBuilder();
        void Walk(DirNode n, string path, int depth)
        {
            sb.Append(n.Size).Append('|').AppendLine(path);
            if (n.Children == null || depth >= MaxDepth) return;
            foreach (var c in n.Children)
                if (c.Size >= MinSize) Walk(c, path.TrimEnd('\\') + "\\" + c.Name, depth + 1);
        }
        Walk(root, rootPath, 0);
        File.WriteAllText(Path.Combine(Dir, Prefix(rootPath) + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt"), sb.ToString(), Encoding.UTF8);

        foreach (var old in List(rootPath).Skip(Keep))
        {
            try { File.Delete(old.File); } catch { }
        }
    }

    /// <summary>Earlier snapshots of this drive, newest first.</summary>
    public static List<SnapInfo> List(string root)
    {
        var list = new List<SnapInfo>();
        try
        {
            if (!Directory.Exists(Dir)) return list;
            foreach (var f in Directory.GetFiles(Dir, Prefix(root) + "*.txt"))
            {
                string stamp = Path.GetFileNameWithoutExtension(f).Substring(2);
                if (DateTime.TryParseExact(stamp, "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t))
                    list.Add(new SnapInfo { File = f, Time = t });
            }
        }
        catch { }
        return list.OrderByDescending(s => s.Time).ToList();
    }

    public static Dictionary<string, long> Load(SnapInfo snap)
    {
        var map = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in File.ReadLines(snap.File, Encoding.UTF8))
        {
            int bar = line.IndexOf('|');
            if (bar > 0 && long.TryParse(line.Substring(0, bar), out long size)) map[line.Substring(bar + 1)] = size;
        }
        return map;
    }
}
