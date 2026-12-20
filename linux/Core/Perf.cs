using System.Text.RegularExpressions;

namespace DiskPilot.Core;

public sealed class ProcRow
{
    public string Name { get; set; }
    public string Memory { get; set; }
    public double Percent { get; set; }
    public string Count { get; set; }
}

public sealed class PowerProfile
{
    public string Id;
    public bool Active;
    public override string ToString() => Id switch
    {
        "performance" => L.T("بیشترین کارایی"), "balanced" => L.T("متعادل"), "power-saver" => L.T("کم‌مصرف"), _ => Id,
    };
}

public sealed class QuickAction
{
    public string Title { get; set; }
    public string Desc { get; set; }
    public string[] Command;
    public bool NeedsRoot;
    /// <summary>Harmless command whose matching output lines are shown before asking for confirmation.</summary>
    public string[] Preview;
    public Regex PreviewLines;
    public bool ReadOnly;      // only shows information: no confirmation needed
    public bool Gui;           // opens a window
    public string AdminText => NeedsRoot && !Util.IsRoot ? L.T("نیاز به رمز سیستم") : "";
}

public static class Perf
{
    // ================= memory and processor =================

    public static void Memory(out long total, out long available)
    {
        total = available = 0;
        try
        {
            foreach (var l in File.ReadLines("/proc/meminfo"))
            {
                if (l.StartsWith("MemTotal:", StringComparison.Ordinal)) total = Kb(l);
                else if (l.StartsWith("MemAvailable:", StringComparison.Ordinal)) { available = Kb(l); break; }
            }
        }
        catch { }
    }

    static long Kb(string line) => long.TryParse(new string(line.Where(char.IsDigit).ToArray()), out long kb) ? kb * 1024 : 0;

    public static string Processor()
    {
        try
        {
            foreach (var l in File.ReadLines("/proc/cpuinfo"))
                if (l.StartsWith("model name", StringComparison.Ordinal) || l.StartsWith("Model\t", StringComparison.Ordinal)) return l[(l.IndexOf(':') + 1)..].Trim();
        }
        catch { }
        return System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString();
    }

    public static List<ProcRow> TopProcesses(int count)
    {
        var groups = new Dictionary<string, (long Bytes, int Count)>();
        foreach (var d in Directory.GetDirectories("/proc"))
        {
            if (!char.IsDigit(Path.GetFileName(d)[0])) continue;
            try
            {
                // statm: size resident shared … in pages; shared pages are left out so they are not counted for every process
                var f = File.ReadAllText(d + "/statm").Split(' ');
                long own = Math.Max(0, long.Parse(f[1]) - long.Parse(f[2])) * Environment.SystemPageSize;
                if (own == 0) continue;
                string name = File.ReadAllText(d + "/comm").Trim();
                groups.TryGetValue(name, out var v);
                groups[name] = (v.Bytes + own, v.Count + 1);
            }
            catch { }
        }
        var top = groups.OrderByDescending(g => g.Value.Bytes).Take(count).ToList();
        double max = top.Count > 0 ? Math.Max(1, top[0].Value.Bytes) : 1;
        return top.Select(g => new ProcRow
        {
            Name = g.Key, Memory = Util.Size(g.Value.Bytes), Percent = 100.0 * g.Value.Bytes / max, Count = g.Value.Count > 1 ? "×" + g.Value.Count : "",
        }).ToList();
    }

    // ================= power profiles (power-profiles-daemon or tuned-ppd) =================

    public static List<PowerProfile> PowerProfiles() => Util.Has("powerprofilesctl") ? ParseProfiles(Util.Capture("powerprofilesctl", "list")) : new();

    public static List<PowerProfile> ParseProfiles(string text) =>
        Regex.Matches(text, @"^(\*)?[ ]{0,2}([a-z][a-z-]*):\s*$", RegexOptions.Multiline)
            .Select(m => new PowerProfile { Id = m.Groups[2].Value, Active = m.Groups[1].Success }).ToList();

    public static bool SetPowerProfile(string id) => Util.Run("powerprofilesctl", new[] { "set", id }, null, 15000) == 0;

    // ================= one-click actions =================

    public static List<QuickAction> QuickActions()
    {
        var list = new List<QuickAction>();
        void Add(string needs, QuickAction a) { if (Util.Has(needs)) list.Add(a); }

        Add("fstrim", new() { Title = L.T("بهینه‌سازی (TRIM) درایوهای SSD"), Desc = L.T("به SSD خبر می‌دهد کدام بخش‌ها خالی‌اند تا سرعت نوشتن حفظ شود"), Command = new[] { "fstrim", "-av" }, NeedsRoot = true });
        Add("apt-get", new() { Title = L.T("حذف بسته‌های بلااستفاده"), Desc = L.T("وابستگی‌ها و کرنل‌های قدیمی که دیگر هیچ برنامه‌ای لازمشان ندارد"),
            Preview = new[] { "apt-get", "-s", "autoremove" }, PreviewLines = new Regex(@"^Remv (\S+)"), Command = new[] { "env", "DEBIAN_FRONTEND=noninteractive", "apt-get", "autoremove", "-y" }, NeedsRoot = true });
        if (!Util.Has("apt-get"))
            Add("dnf", new() { Title = L.T("حذف بسته‌های بلااستفاده"), Desc = L.T("وابستگی‌ها و کرنل‌های قدیمی که دیگر هیچ برنامه‌ای لازمشان ندارد"),
                Preview = new[] { "dnf", "autoremove", "--assumeno" }, PreviewLines = new Regex(@"^\s+(\S+)\s+(?:x86_64|aarch64|noarch|i686)\s"), Command = new[] { "dnf", "autoremove", "-y" }, NeedsRoot = true });
        Add("flatpak", new() { Title = L.T("حذف زیرساخت‌های بلااستفادهٔ Flatpak"), Desc = L.T("runtimeهایی که دیگر هیچ برنامه‌ای از آن‌ها استفاده نمی‌کند"), Command = new[] { "flatpak", "uninstall", "--unused", "-y" } });
        Add("resolvectl", new() { Title = L.T("پاک‌سازی کش DNS"), Desc = L.T("رفع کندی یا خطای باز شدن سایت‌ها"), Command = new[] { "resolvectl", "flush-caches" } });
        Add("systemd-analyze", new() { Title = L.T("چه چیزی روشن شدن سیستم را کند می‌کند؟"), Desc = L.T("زمان شروع هر سرویس را از کندترین نشان می‌دهد؛ چیزی تغییر نمی‌کند"), Command = new[] { "systemd-analyze", "blame", "--no-pager" }, ReadOnly = true });
        Add("systemctl", new() { Title = L.T("سرویس‌های ناموفق"), Desc = L.T("سرویس‌های سیستم که با خطا متوقف شده‌اند؛ چیزی تغییر نمی‌کند"), Command = new[] { "systemctl", "--failed", "--no-pager" }, ReadOnly = true });

        string disks = new[] { "gnome-disks", "partitionmanager" }.FirstOrDefault(Util.Has);
        if (disks != null) list.Add(new() { Title = L.T("باز کردن برنامهٔ مدیریت دیسک"), Desc = L.T("ابزار خود دسکتاپ برای پارتیشن‌ها و تست دیسک"), Command = new[] { disks }, Gui = true });
        string monitor = new[] { "gnome-system-monitor", "plasma-systemmonitor", "mate-system-monitor", "xfce4-taskmanager" }.FirstOrDefault(Util.Has);
        if (monitor != null) list.Add(new() { Title = L.T("باز کردن پایشگر سیستم"), Desc = L.T("ابزار خود دسکتاپ برای دیدن و بستن برنامه‌ها"), Command = new[] { monitor }, Gui = true });
        return list;
    }

    /// <summary>What an action would remove, according to its own dry run.</summary>
    public static List<string> PreviewItems(QuickAction a)
    {
        var items = new List<string>();
        if (a.Preview != null)
            Util.Run(a.Preview[0], a.Preview.Skip(1), l => { var m = a.PreviewLines.Match(l); if (m.Success) lock (items) items.Add(m.Groups[1].Value); }, 60000);
        return items;
    }
}
