using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace DiskPilot.Core;

public sealed class StartupEntry : Obs
{
    public string Name { get; set; }
    public string Command { get; set; }
    public string Source { get; set; }
    public bool Machine;            // HKLM: changing it needs admin
    public string ApprovedKey;      // sub key under ...\Explorer\StartupApproved
    public string ValueName;

    bool _enabled;
    public bool Enabled { get => _enabled; set => Set(ref _enabled, value); }
    public bool CanToggle => !Machine || Util.IsAdmin;
}

public sealed class ProcRow
{
    public string Name { get; set; }
    public string Memory { get; set; }
    public double Percent { get; set; }
    public string Count { get; set; }
}

public sealed class PowerPlan
{
    public string Guid { get; set; }
    public string Name { get; set; }
    public bool Active { get; set; }
    public override string ToString() => Name;
}

public sealed class QuickAction
{
    public string Title { get; set; }
    public string Desc { get; set; }
    public string Exe;
    public string Args;
    public bool NeedsAdmin { get; set; }
    public bool Gui;   // launch a window instead of capturing output
    public bool Blocked => NeedsAdmin && !Util.IsAdmin;
    public string AdminText => Blocked ? L.T("نیاز به ادمین") : "";
}

public static class Perf
{
    // ================= startup programs =================

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunKey32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    static RegistryKey Hive(bool machine) =>
        RegistryKey.OpenBaseKey(machine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);

    public static List<StartupEntry> LoadStartup()
    {
        var list = new List<StartupEntry>();

        void FromRegistry(bool machine, string key, string approved, string label)
        {
            try
            {
                using var hive = Hive(machine);
                using var k = hive.OpenSubKey(key);
                if (k == null) return;
                foreach (var name in k.GetValueNames())
                {
                    if (string.IsNullOrEmpty(name)) continue;
                    list.Add(new StartupEntry
                    {
                        Name = name, Command = Convert.ToString(k.GetValue(name)), Source = label,
                        Machine = machine, ApprovedKey = approved, ValueName = name,
                    });
                }
            }
            catch { }
        }

        void FromFolder(bool machine, string folder, string label)
        {
            try
            {
                if (!Directory.Exists(folder)) return;
                foreach (var f in Directory.GetFiles(folder))
                {
                    string file = Path.GetFileName(f);
                    if (file.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    list.Add(new StartupEntry
                    {
                        Name = Path.GetFileNameWithoutExtension(f), Command = f, Source = label,
                        Machine = machine, ApprovedKey = "StartupFolder", ValueName = file,
                    });
                }
            }
            catch { }
        }

        FromRegistry(false, RunKey, "Run", L.T("کاربر"));
        FromRegistry(true, RunKey, "Run", L.T("همهٔ کاربران"));
        FromRegistry(true, RunKey32, "Run32", L.T("همهٔ کاربران (32 بیت)"));
        FromFolder(false, Environment.GetFolderPath(Environment.SpecialFolder.Startup), L.T("پوشهٔ Startup"));
        FromFolder(true, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), L.T("پوشهٔ Startup عمومی"));

        foreach (var e in list) e.Enabled = ReadEnabled(e);
        return list.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    static bool ReadEnabled(StartupEntry e)
    {
        try
        {
            using var hive = Hive(e.Machine);
            using var k = hive.OpenSubKey(Approved + e.ApprovedKey);
            if (k?.GetValue(e.ValueName) is byte[] b && b.Length > 0) return (b[0] & 1) == 0; // 02/06 = on, 03/07 = off
        }
        catch { }
        return true;
    }

    /// <summary>Same mechanism Task Manager uses: the entry stays in place and is only flagged disabled.</summary>
    public static void SetStartup(StartupEntry e, bool enabled)
    {
        using var hive = Hive(e.Machine);
        using var k = hive.CreateSubKey(Approved + e.ApprovedKey);
        var data = new byte[12];
        data[0] = (byte)(enabled ? 2 : 3);
        if (!enabled) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(data, 4);
        k.SetValue(e.ValueName, data, RegistryValueKind.Binary);
    }

    // ================= memory =================

    [StructLayout(LayoutKind.Sequential)]
    struct MEMORYSTATUSEX
    {
        public uint dwLength, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX buffer);

    [DllImport("psapi.dll")]
    static extern bool EmptyWorkingSet(IntPtr process);

    public static void Memory(out long total, out long available)
    {
        var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
        GlobalMemoryStatusEx(ref m);
        total = (long)m.ullTotalPhys;
        available = (long)m.ullAvailPhys;
    }

    public static List<ProcRow> TopProcesses(int count)
    {
        var groups = new Dictionary<string, long[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (!groups.TryGetValue(p.ProcessName, out var v)) groups[p.ProcessName] = v = new long[2];
                v[0] += p.WorkingSet64;
                v[1]++;
            }
            catch { }
            finally { p.Dispose(); }
        }
        var top = groups.OrderByDescending(g => g.Value[0]).Take(count).ToList();
        long max = top.Count > 0 ? Math.Max(1, top[0].Value[0]) : 1;
        return top.Select(g => new ProcRow
        {
            Name = g.Key, Memory = Util.Size(g.Value[0]), Percent = 100.0 * g.Value[0] / max,
            Count = g.Value[1] > 1 ? "×" + g.Value[1] : "",
        }).ToList();
    }

    /// <summary>Asks every accessible process to release unused working-set pages. Returns bytes of RAM gained.</summary>
    public static long TrimMemory()
    {
        Memory(out _, out long before);
        foreach (var p in Process.GetProcesses())
        {
            try { EmptyWorkingSet(p.Handle); }
            catch { }
            finally { p.Dispose(); }
        }
        System.Threading.Thread.Sleep(600);
        Memory(out _, out long after);
        return Math.Max(0, after - before);
    }

    // ================= power plans =================

    public static List<PowerPlan> PowerPlans()
    {
        var list = new List<PowerPlan>();
        foreach (Match m in Regex.Matches(Util.RunCapture("powercfg.exe", "/list"), @"([0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12})\s+\((.+?)\)\s*(\*)?"))
            list.Add(new PowerPlan { Guid = m.Groups[1].Value, Name = m.Groups[2].Value, Active = m.Groups[3].Success });
        return list;
    }

    public static void SetPowerPlan(string guid) => Util.Run("powercfg.exe", "/setactive " + guid);

    /// <summary>Unhides the "Ultimate Performance" scheme that Windows ships disabled.</summary>
    public static string AddUltimatePlan() =>
        Util.RunCapture("powercfg.exe", "-duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61");

    // ================= one-click actions =================

    public static List<QuickAction> QuickActions()
    {
        string sys = (Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\").TrimEnd('\\');
        // The Windows Search index can silently grow to tens of GB; it is only readable/removable as admin.
        string searchDir = Environment.ExpandEnvironmentVariables(@"%ProgramData%\Microsoft\Search\Data\Applications\Windows");
        FastScanner.Measure(searchDir, 0, out long searchSize, out _);
        string searchDesc = (searchSize > 0 ? L.T("حجم فعلی: ") + Util.Size(searchSize) + " · " : "")
                          + L.T("ایندکس حذف و خودکار از نو ساخته می‌شود؛ جست‌وجو تا چند ساعت کندتر است");

        return new List<QuickAction>
        {
            new QuickAction { Title = L.T("بازسازی ایندکس جست‌وجوی ویندوز"), Desc = searchDesc, Exe = "cmd.exe", NeedsAdmin = true,
                Args = "/c net stop WSearch /y & rd /s /q \"" + searchDir + "\" & net start WSearch" },
            new QuickAction { Title = L.T("پاک‌سازی کش DNS"), Desc = L.T("رفع کندی یا خطای باز شدن سایت‌ها"), Exe = "ipconfig.exe", Args = "/flushdns" },
            new QuickAction { Title = L.T("بهینه‌سازی / TRIM درایو سیستم"), Desc = L.T("برای SSD فرمان TRIM و برای HDD یکپارچه‌سازی"), Exe = "defrag.exe", Args = sys + " /O", NeedsAdmin = true },
            new QuickAction { Title = L.T("پاک‌سازی اجزای قدیمی ویندوز (WinSxS)"), Desc = L.T("حذف نسخه‌های قدیمی آپدیت‌ها؛ چند دقیقه طول می‌کشد"), Exe = "dism.exe", Args = "/Online /Cleanup-Image /StartComponentCleanup", NeedsAdmin = true },
            new QuickAction { Title = L.T("خاموش کردن Hibernate"), Desc = L.T("فایل hiberfil.sys حذف می‌شود (چند گیگابایت)"), Exe = "powercfg.exe", Args = "/h off", NeedsAdmin = true },
            new QuickAction { Title = L.T("نمایش فضای Restore Pointها"), Desc = L.T("فضای مخفی اشغال‌شده توسط System Restore"), Exe = "vssadmin.exe", Args = "list shadowstorage", NeedsAdmin = true },
            new QuickAction { Title = L.T("محدود کردن فضای Restore Point به ۳٪"), Desc = L.T("نقاط بازیابی قدیمی حذف و فضای مخفی آزاد می‌شود"), Exe = "vssadmin.exe", Args = $"resize shadowstorage /for={sys} /on={sys} /maxsize=3%", NeedsAdmin = true },
            new QuickAction { Title = L.T("باز کردن Disk Cleanup ویندوز"), Desc = L.T("ابزار داخلی ویندوز برای فایل‌های سیستمی"), Exe = "cleanmgr.exe", Args = "/d " + sys, Gui = true },
            new QuickAction { Title = L.T("تنظیمات جلوه‌های بصری"), Desc = L.T("برای سیستم‌های ضعیف: Adjust for best performance"), Exe = "SystemPropertiesPerformance.exe", Args = "", Gui = true },
        };
    }
}
