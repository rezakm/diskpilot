using System.Text;
using System.Text.Json;

namespace DiskPilot.Core;

/// <summary>User preferences in ~/.config/diskpilot/settings.json.</summary>
public static class Settings
{
    static readonly object Gate = new();
    static string FileName => Path.Combine(Dirs.AppConfig, "settings.json");

    static Dictionary<string, string> Read()
    {
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FileName)) ?? new(); }
        catch { return new(); }
    }

    public static string Get(string name, string fallback = "")
    {
        lock (Gate) return Read().TryGetValue(name, out var v) ? v : fallback;
    }

    public static int GetInt(string name, int fallback) => int.TryParse(Get(name), out int v) ? v : fallback;

    public static void Set(string name, string value)
    {
        lock (Gate)
        {
            try
            {
                var all = Read();
                all[name] = value;
                Directory.CreateDirectory(Dirs.AppConfig);
                string temp = FileName + ".tmp";
                File.WriteAllText(temp, JsonSerializer.Serialize(all, new JsonSerializerOptions { WriteIndented = true }));
                File.Move(temp, FileName, true); // never leaves a half-written file behind
            }
            catch { }
        }
    }

    /// <summary>When on, cleanup moves files to the trash instead of deleting them for good.</summary>
    public static bool RecycleDeletes
    {
        get => Get("Recycle") == "1";
        set => Set("Recycle", value ? "1" : "0");
    }
}

public sealed class OpEntry
{
    public string Time { get; set; }
    public string Kind;
    public string KindText { get; set; }
    public string Detail { get; set; }
    public string SizeText { get; set; }
}

/// <summary>A plain-text record of everything the app deleted, moved or ran, so nothing happens without a trace.</summary>
public static class OpLog
{
    public static string LogFile => Path.Combine(Dirs.AppData, "operations.log");
    static readonly object Gate = new();

    public static void Add(string kind, string detail, long bytes)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Dirs.AppData);
                string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\t" + kind + "\t" + bytes + "\t" + (detail ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace("\r", "");
                File.AppendAllText(LogFile, line + "\n", Encoding.UTF8);
            }
        }
        catch { /* logging must never break the operation itself */ }
    }

    /// <summary>The newest entries first.</summary>
    public static List<OpEntry> Read(int max)
    {
        var list = new List<OpEntry>();
        try
        {
            if (!File.Exists(LogFile)) return list;
            foreach (var line in Enumerable.Reverse(File.ReadAllLines(LogFile)).Take(max))
            {
                var p = line.TrimStart('\uFEFF').Split('\t');
                if (p.Length < 4) continue;
                long.TryParse(p[2], out long bytes);
                list.Add(new OpEntry { Time = p[0], Kind = p[1], Detail = p[3], SizeText = bytes > 0 ? Util.Size(bytes) : "" });
            }
        }
        catch { }
        return list;
    }

    public static void Clear()
    {
        try { lock (Gate) File.Delete(LogFile); } catch { }
    }
}
