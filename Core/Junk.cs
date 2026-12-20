using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Media;

namespace DiskPilot.Core;

public enum Risk { Safe, Caution }

/// <summary>One category of removable files (a set of path templates plus safety metadata).</summary>
public sealed class JunkRule : Obs
{
    public string Title { get; set; }
    public string Desc { get; set; }
    public Risk Risk { get; set; }
    public bool NeedsAdmin { get; set; }
    public string[] Paths { get; set; } = new string[0];
    /// <summary>Only files older than this many days are touched (protects files in use right now).</summary>
    public int MinAgeDays { get; set; }
    public bool IsRecycleBin { get; set; }

    public List<string> Resolved = new List<string>();

    long _size; int _files; bool _checked; string _status = "";

    public long Size { get => _size; set { if (Set(ref _size, value)) Raise(nameof(SizeText)); } }
    public int Files { get => _files; set => Set(ref _files, value); }
    public bool Checked { get => _checked; set => Set(ref _checked, value); }
    public string Status { get => _status; set => Set(ref _status, value); }

    public string SizeText => Size > 0 ? Util.Size(Size) : "—";
    public string RiskText => Risk == Risk.Safe ? L.T("بی‌خطر") : L.T("با احتیاط");
    public Brush RiskBrush => Risk == Risk.Safe ? Brushes2.Good : Brushes2.Warn;
    public bool Blocked => NeedsAdmin && !Util.IsAdmin;
    public string AdminText => Blocked ? L.T("نیاز به ادمین") : "";
}

public static class JunkEngine
{
    public static List<JunkRule> BuildRules()
    {
        const string chromium = @"\User Data\*\";
        string[] ChromiumCaches(string baseDir) => new[]
        {
            baseDir + chromium + "Cache", baseDir + chromium + "Code Cache", baseDir + chromium + "GPUCache",
            baseDir + chromium + @"Service Worker\CacheStorage", baseDir + chromium + @"Service Worker\ScriptCache",
            baseDir + @"\User Data\ShaderCache", baseDir + @"\User Data\GrShaderCache",
        };

        var electronApps = new[] { "Code", "Cursor", "Windsurf", "discord", "Slack", @"Microsoft\Teams", "Claude", "Postman", "Antigravity" };
        var electronDirs = new[] { "Cache", "Code Cache", "GPUCache", "CachedData", "CachedExtensionVSIXs", "DawnCache", @"Service Worker\CacheStorage", "logs" };

        return new List<JunkRule>
        {
            // ---------- safe: regenerated automatically, no user data ----------
            new JunkRule { Title = L.T("فایل‌های موقت کاربر"), Desc = L.T("پوشهٔ Temp کاربر؛ فقط فایل‌های قدیمی‌تر از یک روز"), Risk = Risk.Safe, MinAgeDays = 1,
                Paths = new[] { @"%TEMP%" } },
            new JunkRule { Title = L.T("فایل‌های موقت ویندوز"), Desc = L.T(@"C:\Windows\Temp؛ فقط فایل‌های قدیمی‌تر از یک روز"), Risk = Risk.Safe, MinAgeDays = 1, NeedsAdmin = true,
                Paths = new[] { @"%WINDIR%\Temp" } },
            new JunkRule { Title = L.T("فایل‌های دانلودشدهٔ Windows Update"), Desc = L.T("بستهٔ آپدیت‌هایی که قبلاً نصب شده‌اند"), Risk = Risk.Safe, NeedsAdmin = true,
                Paths = new[] { @"%WINDIR%\SoftwareDistribution\Download" } },
            new JunkRule { Title = L.T("کش Delivery Optimization"), Desc = L.T("کش اشتراک‌گذاری آپدیت ویندوز"), Risk = Risk.Safe, NeedsAdmin = true,
                Paths = new[] { @"%WINDIR%\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache" } },
            new JunkRule { Title = L.T("دامپ‌های کرش و گزارش خطا"), Desc = L.T("Memory dump، Minidump و گزارش‌های WER"), Risk = Risk.Safe,
                Paths = new[] { @"%LOCALAPPDATA%\CrashDumps", @"%WINDIR%\Minidump", @"%WINDIR%\MEMORY.DMP", @"%WINDIR%\LiveKernelReports",
                                @"%PROGRAMDATA%\Microsoft\Windows\WER\ReportArchive", @"%PROGRAMDATA%\Microsoft\Windows\WER\ReportQueue",
                                @"%LOCALAPPDATA%\Microsoft\Windows\WER" } },
            new JunkRule { Title = L.T("لاگ‌های قدیمی ویندوز"), Desc = L.T("لاگ‌های CBS و DISM قدیمی‌تر از ۷ روز"), Risk = Risk.Safe, NeedsAdmin = true, MinAgeDays = 7,
                Paths = new[] { @"%WINDIR%\Logs\CBS", @"%WINDIR%\Logs\DISM", @"%WINDIR%\Logs\WindowsUpdate" } },
            new JunkRule { Title = L.T("کش تصاویر بندانگشتی"), Desc = L.T("thumbcache و iconcache؛ ویندوز دوباره می‌سازد"), Risk = Risk.Safe,
                Paths = new[] { @"%LOCALAPPDATA%\Microsoft\Windows\Explorer\thumbcache_*.db", @"%LOCALAPPDATA%\Microsoft\Windows\Explorer\iconcache_*.db" } },
            new JunkRule { Title = L.T("کش Google Chrome"), Desc = L.T("فقط کش؛ تاریخچه، رمزها و بوکمارک‌ها دست نمی‌خورند"), Risk = Risk.Safe,
                Paths = ChromiumCaches(@"%LOCALAPPDATA%\Google\Chrome") },
            new JunkRule { Title = L.T("کش Microsoft Edge"), Desc = L.T("فقط کش مرورگر"), Risk = Risk.Safe,
                Paths = ChromiumCaches(@"%LOCALAPPDATA%\Microsoft\Edge") },
            new JunkRule { Title = L.T("کش Brave / Firefox"), Desc = L.T("فقط کش مرورگر"), Risk = Risk.Safe,
                Paths = ChromiumCaches(@"%LOCALAPPDATA%\BraveSoftware\Brave-Browser")
                        .Concat(new[] { @"%LOCALAPPDATA%\Mozilla\Firefox\Profiles\*\cache2" }).ToArray() },
            new JunkRule { Title = L.T("کش برنامه‌ها (VS Code، Cursor، Discord، Slack…)"), Desc = L.T("کش و لاگ برنامه‌های Electron؛ تنظیمات و افزونه‌ها می‌مانند"), Risk = Risk.Safe,
                Paths = electronApps.SelectMany(a => electronDirs.Select(d => @"%APPDATA%\" + a + @"\" + d)).ToArray() },
            new JunkRule { Title = L.T("کش CapCut"), Desc = L.T("کش ویرایشگر ویدیو؛ پروژه‌ها دست نمی‌خورند"), Risk = Risk.Safe,
                Paths = new[] { @"%LOCALAPPDATA%\CapCut\User Data\Cache" } },
            new JunkRule { Title = L.T("کش شیدرهای گرافیکی"), Desc = L.T("کش شیدر DirectX / NVIDIA / AMD"), Risk = Risk.Safe,
                Paths = new[] { @"%LOCALAPPDATA%\D3DSCache", @"%LOCALAPPDATA%\NVIDIA\DXCache", @"%LOCALAPPDATA%\NVIDIA\GLCache", @"%LOCALAPPDATA%\AMD\DxCache" } },

            // ---------- caution: safe for the system, but must be re-downloaded / rebuilt ----------
            new JunkRule { Title = L.T("سطل بازیافت (همهٔ درایوها)"), Desc = L.T("فایل‌هایی که خودتان حذف کرده‌اید برای همیشه پاک می‌شوند"), Risk = Risk.Caution, IsRecycleBin = true },
            new JunkRule { Title = L.T("کش npm"), Desc = L.T("در نصب بعدی، پکیج‌ها دوباره دانلود می‌شوند"), Risk = Risk.Caution,
                Paths = new[] { @"%LOCALAPPDATA%\npm-cache" } },
            new JunkRule { Title = L.T("کش Yarn"), Desc = L.T("در نصب بعدی، پکیج‌ها دوباره دانلود می‌شوند"), Risk = Risk.Caution,
                Paths = new[] { @"%LOCALAPPDATA%\Yarn\Cache" } },
            new JunkRule { Title = L.T("کش pip"), Desc = L.T("wheelهای دانلودشدهٔ پایتون"), Risk = Risk.Caution,
                Paths = new[] { @"%LOCALAPPDATA%\pip\Cache" } },
            new JunkRule { Title = L.T("کش uv"), Desc = L.T("کش پکیج‌های پایتون uv؛ دوباره دانلود می‌شود"), Risk = Risk.Caution,
                Paths = new[] { @"%LOCALAPPDATA%\uv\cache" } },
            new JunkRule { Title = L.T("کش Gradle"), Desc = L.T("وابستگی‌ها و توزیع‌های Gradle؛ build بعدی کندتر است"), Risk = Risk.Caution,
                Paths = new[] { @"%USERPROFILE%\.gradle\caches", @"%USERPROFILE%\.gradle\daemon", @"%USERPROFILE%\.gradle\wrapper\dists" } },
            new JunkRule { Title = L.T("کش NuGet"), Desc = L.T("پکیج‌های ‎.NET؛ در restore بعدی دوباره دانلود می‌شوند"), Risk = Risk.Caution,
                Paths = new[] { @"%USERPROFILE%\.nuget\packages", @"%LOCALAPPDATA%\NuGet\v3-cache" } },
            new JunkRule { Title = L.T("Snapshotهای شبیه‌ساز اندروید"), Desc = L.T("شبیه‌سازها می‌مانند ولی بار بعد از صفر بوت می‌شوند"), Risk = Risk.Caution,
                Paths = new[] { @"%USERPROFILE%\.android\avd\*\snapshots" } },
            new JunkRule { Title = L.T("دانلودهای ناقص IDM"), Desc = L.T("دانلودهای نیمه‌کاره از بین می‌روند و باید از اول شروع شوند"), Risk = Risk.Caution,
                Paths = new[] { @"%APPDATA%\IDM\DwnlData", @"%APPDATA%\IDM\GrabberData" } },
        };
    }

    // ---------- path templates ----------

    public static List<string> Resolve(string template)
    {
        var result = new List<string>();
        string p = Environment.ExpandEnvironmentVariables(template);
        if (p.IndexOf('*') < 0)
        {
            if (Directory.Exists(p) || File.Exists(p)) result.Add(p);
            return result;
        }

        var parts = p.Split('\\');
        var current = new List<string> { parts[0] + "\\" };
        for (int i = 1; i < parts.Length && current.Count > 0; i++)
        {
            bool last = i == parts.Length - 1;
            var next = new List<string>();
            foreach (var c in current)
            {
                try
                {
                    if (parts[i].IndexOf('*') >= 0)
                        next.AddRange(last ? Directory.GetFileSystemEntries(c, parts[i]) : Directory.GetDirectories(c, parts[i]));
                    else
                    {
                        string q = Path.Combine(c, parts[i]);
                        if (Directory.Exists(q) || (last && File.Exists(q))) next.Add(q);
                    }
                }
                catch { }
            }
            current = next;
        }
        return current;
    }

    // ---------- measure ----------

    public static void Measure(JunkRule r)
    {
        long total = 0; int files = 0;
        if (r.IsRecycleBin)
        {
            var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO)) };
            if (SHQueryRecycleBin(null, ref info) == 0) { total = info.i64Size; files = (int)info.i64NumItems; }
        }
        else
        {
            r.Resolved = r.Paths.SelectMany(Resolve).Distinct(StringComparer.OrdinalIgnoreCase)
                          .Where(p => !Util.IsReparse(p)).ToList();
            foreach (var p in r.Resolved)
            {
                FastScanner.Measure(p, r.MinAgeDays, out long b, out int f);
                total += b; files += f;
            }
        }
        r.Size = total;
        r.Files = files;
        r.Status = total == 0 ? L.T("چیزی برای حذف نیست") : files + L.T(" فایل");
    }

    // ---------- clean ----------

    /// <summary>Deletes everything the rule covers. Returns freed bytes; files in use are skipped.</summary>
    public static long Clean(JunkRule r, out int failed)
    {
        failed = 0;
        long freed = 0;
        if (r.IsRecycleBin)
        {
            long before = r.Size;
            SHEmptyRecycleBin(IntPtr.Zero, null, 7 /* no confirmation, no progress UI, no sound */);
            return before;
        }

        DateTime cutoff = r.MinAgeDays > 0 ? DateTime.UtcNow.AddDays(-r.MinAgeDays) : DateTime.MaxValue;
        if (Settings.RecycleDeletes) return Recycle(r, cutoff);
        foreach (var p in r.Resolved)
        {
            try
            {
                if (File.Exists(p)) DeleteFile(new FileInfo(p), cutoff, ref freed, ref failed);
                else if (Directory.Exists(p)) DeleteTree(new DirectoryInfo(p), cutoff, ref freed, ref failed, false);
            }
            catch { failed++; }
        }
        return freed;
    }

    /// <summary>Recycle-bin variant of Clean: slower, but everything can be restored from the bin.</summary>
    static long Recycle(JunkRule r, DateTime cutoff)
    {
        var paths = new List<string>();
        foreach (var p in r.Resolved)
        {
            try
            {
                if (File.Exists(p)) { if (IsOld(new FileInfo(p), cutoff)) paths.Add(p); }
                else if (Directory.Exists(p))
                {
                    // whole entries when everything goes; single files when only old ones may be touched
                    if (r.MinAgeDays == 0) paths.AddRange(Directory.GetFileSystemEntries(p).Where(e => !Util.IsReparse(e)));
                    else CollectOld(new DirectoryInfo(p), cutoff, paths);
                }
            }
            catch { }
        }
        Shell.Recycle(paths);

        long left = 0;
        foreach (var p in r.Resolved)
        {
            FastScanner.Measure(p, r.MinAgeDays, out long b, out _);
            left += b;
        }
        return Math.Max(0, r.Size - left);
    }

    static bool IsOld(FileInfo f, DateTime cutoff) => f.LastWriteTimeUtc <= cutoff || f.CreationTimeUtc <= cutoff;

    static void CollectOld(DirectoryInfo dir, DateTime cutoff, List<string> acc)
    {
        if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) return;
        FileSystemInfo[] entries;
        try { entries = dir.GetFileSystemInfos(); } catch { return; }
        foreach (var e in entries)
        {
            if (e is DirectoryInfo d) CollectOld(d, cutoff, acc);
            else if (e is FileInfo f && IsOld(f, cutoff)) acc.Add(f.FullName);
        }
    }

    static void DeleteFile(FileInfo f, DateTime cutoff, ref long freed, ref int failed)
    {
        try
        {
            if (f.LastWriteTimeUtc > cutoff && f.CreationTimeUtc > cutoff) return;
            long len = f.Length;
            if ((f.Attributes & FileAttributes.ReadOnly) != 0) f.Attributes &= ~FileAttributes.ReadOnly;
            f.Delete();
            freed += len;
        }
        catch { failed++; }
    }

    static void DeleteTree(DirectoryInfo dir, DateTime cutoff, ref long freed, ref int failed, bool removeSelf)
    {
        if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) return; // never descend into junctions

        FileSystemInfo[] entries;
        try { entries = dir.GetFileSystemInfos(); }
        catch { failed++; return; }

        foreach (var e in entries)
        {
            if (e is DirectoryInfo d) DeleteTree(d, cutoff, ref freed, ref failed, true);
            else if (e is FileInfo f) DeleteFile(f, cutoff, ref freed, ref failed);
        }

        if (removeSelf)
        {
            try { dir.Delete(false); } catch { /* not empty: some files were kept or locked */ }
        }
    }

    [StructLayout(LayoutKind.Sequential)] // x64 layout (the app is built x64-only)
    struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHQueryRecycleBin(string pszRootPath, ref SHQUERYRBINFO pSHQueryRBInfo);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHEmptyRecycleBin(IntPtr hwnd, string pszRootPath, uint dwFlags);
}
