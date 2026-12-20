using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media;
using Microsoft.Win32.SafeHandles;

namespace DiskPilot.Core;

/// <summary>A folder that can live on another drive (cache, SDK data, emulator images…).</summary>
public sealed class MoveItem : Obs
{
    public string Key { get; set; }          // folder name used on the target drive
    public string Title { get; set; }
    public string Desc { get; set; }
    public string Source { get; set; }       // expanded original path
    public string EnvVar { get; set; }       // optional: tool-specific variable that points to the folder

    long _size; bool _exists, _moved, _busy; string _target = "";

    public long Size { get => _size; set { if (Set(ref _size, value)) Raise(nameof(SizeText)); } }
    public bool Exists { get => _exists; set { if (Set(ref _exists, value)) RaiseState(); } }
    public bool Moved { get => _moved; set { if (Set(ref _moved, value)) RaiseState(); } }
    public bool Busy { get => _busy; set { if (Set(ref _busy, value)) RaiseState(); } }
    public string Target { get => _target; set { if (Set(ref _target, value)) RaiseState(); } }

    void RaiseState()
    {
        Raise(nameof(StateText)); Raise(nameof(StateBrush)); Raise(nameof(CanMove)); Raise(nameof(CanRestore));
    }

    public string SizeText => Exists ? Util.Size(Size) : "—";
    public string EnvText => string.IsNullOrEmpty(EnvVar) ? "" : EnvVar;
    public string StateText => Busy ? L.T("در حال پردازش…") : !Exists ? L.T("موجود نیست") : Moved ? L.T("منتقل‌شده به  ") + Target : L.T("روی درایو اصلی");
    public Brush StateBrush => Busy ? Brushes2.Warn : !Exists ? Brushes2.Sub : Moved ? Brushes2.Good : Brushes2.Accent;
    public bool CanMove => Exists && !Moved && !Busy;
    public bool CanRestore => Exists && Moved && !Busy;
}

/// <summary>
/// Moves a folder to another drive and leaves an NTFS junction at the old location, so every program
/// keeps working with the old path. Where a tool has its own setting, the matching user environment
/// variable is updated as well.
/// </summary>
public static class Relocator
{
    public static List<MoveItem> BuildItems()
    {
        MoveItem I(string key, string title, string desc, string path, string env = null) =>
            new MoveItem { Key = key, Title = title, Desc = desc, Source = Environment.ExpandEnvironmentVariables(path), EnvVar = env };

        return new List<MoveItem>
        {
            I("uv-cache", L.T("کش uv"), L.T("کش پکیج‌های پایتون uv"), @"%LOCALAPPDATA%\uv\cache", "UV_CACHE_DIR"),
            I("npm-cache", L.T("کش npm"), L.T("کش پکیج‌های Node.js"), @"%LOCALAPPDATA%\npm-cache", "npm_config_cache"),
            I("yarn-cache", L.T("کش Yarn"), L.T("کش پکیج‌های Yarn"), @"%LOCALAPPDATA%\Yarn\Cache", "YARN_CACHE_FOLDER"),
            I("pnpm-store", L.T("مخزن pnpm"), "content-addressable store", @"%LOCALAPPDATA%\pnpm\store"),
            I("pip-cache", L.T("کش pip"), L.T("wheelهای دانلودشدهٔ پایتون"), @"%LOCALAPPDATA%\pip\Cache", "PIP_CACHE_DIR"),
            I("gradle", "Gradle", L.T("کش وابستگی‌ها، دیمن و wrapper"), @"%USERPROFILE%\.gradle", "GRADLE_USER_HOME"),
            I("maven-repo", L.T("مخزن Maven"), "‎.m2/repository", @"%USERPROFILE%\.m2\repository"),
            I("nuget-packages", L.T("پکیج‌های NuGet"), "global packages folder", @"%USERPROFILE%\.nuget\packages", "NUGET_PACKAGES"),
            I("cargo-registry", L.T("رجیستری Cargo"), L.T("crateهای دانلودشدهٔ Rust"), @"%USERPROFILE%\.cargo\registry"),
            I("android-avd", L.T("شبیه‌سازهای اندروید (AVD)"), L.T("ایمیج و دیتای شبیه‌سازها"), @"%USERPROFILE%\.android\avd", "ANDROID_AVD_HOME"),
            I("android-sdk", "Android SDK", L.T("پلتفرم‌ها، build-tools و system-imageها"), @"%LOCALAPPDATA%\Android\Sdk"),
            I("playwright", L.T("مرورگرهای Playwright"), L.T("Chromium / Firefox / WebKit تست"), @"%LOCALAPPDATA%\ms-playwright", "PLAYWRIGHT_BROWSERS_PATH"),
            I("dot-cache", L.T("پوشهٔ ‎.cache"), L.T("مدل‌های HuggingFace و کش ابزارهای دیگر"), @"%USERPROFILE%\.cache"),
            I("lmstudio", "LM Studio", L.T("مدل‌های زبانی دانلودشده"), @"%USERPROFILE%\.lmstudio"),
            I("conda-pkgs", L.T("پکیج‌های Conda"), L.T("کش پکیج‌های conda"), @"%USERPROFILE%\.conda\pkgs"),
            I("idm-temp", L.T("پوشهٔ موقت IDM"), L.T("فایل‌های در حال دانلود"), @"%APPDATA%\IDM\DwnlData"),
            I("capcut", L.T("دیتای CapCut"), L.T("کش و پروژه‌های CapCut"), @"%LOCALAPPDATA%\CapCut\User Data"),
        };
    }

    public static void Refresh(MoveItem it)
    {
        bool exists = Directory.Exists(it.Source);
        bool moved = exists && Util.IsReparse(it.Source);
        string target = moved ? (JunctionTarget(it.Source) ?? "") : "";
        long size = 0;
        if (exists)
            FastScanner.Measure(moved && target.Length > 0 ? target : it.Source, 0, out size, out _);

        it.Target = target;
        it.Size = size;
        it.Moved = moved;
        it.Exists = exists;
    }

    /// <summary>Move item.Source into targetRoot\Key and leave a junction behind. Throws with a readable message on failure.</summary>
    public static void Move(MoveItem it, string targetRoot, bool setEnv, Action<string> log)
    {
        string src = it.Source.TrimEnd('\\');
        string dst = Path.Combine(targetRoot, it.Key);

        if (!Directory.Exists(src)) throw new InvalidOperationException(L.T("پوشهٔ مبدأ وجود ندارد."));
        if (Util.IsReparse(src)) throw new InvalidOperationException(L.T("این پوشه قبلاً منتقل شده است."));
        if (string.Equals(Path.GetPathRoot(src), Path.GetPathRoot(dst), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(L.T("مقصد باید روی درایو دیگری باشد."));
        if (Directory.Exists(dst) && Directory.GetFileSystemEntries(dst).Length > 0)
            throw new InvalidOperationException(L.T("پوشهٔ مقصد خالی نیست:  ") + dst);

        var drive = new DriveInfo(Path.GetPathRoot(dst));
        if (!string.Equals(drive.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(L.T("درایو مقصد باید NTFS باشد."));
        if (drive.AvailableFreeSpace < it.Size + 512L * 1024 * 1024)
            throw new InvalidOperationException(L.T("فضای خالی درایو مقصد کافی نیست."));

        // Renaming the folder fails if any program has a file open inside it: a cheap, reliable "in use" test.
        string staging = src + ".dp-moving";
        if (Directory.Exists(staging)) throw new InvalidOperationException(L.T("یک انتقال ناتمام قبلی پیدا شد:  ") + staging);
        try { Directory.Move(src, staging); }
        catch (Exception ex)
        {
            throw new InvalidOperationException(L.T("پوشه در حال استفاده است. برنامه‌هایی که از آن استفاده می‌کنند را ببندید و دوباره تلاش کنید.\n") + ex.Message);
        }

        try
        {
            log(L.T("کپی به  ") + dst + " …");
            Directory.CreateDirectory(dst);
            int code = Util.Run("robocopy.exe", $"\"{staging}\" \"{dst}\" /E /COPY:DAT /DCOPY:DAT /R:1 /W:1 /MT:16 /XJ /NFL /NDL /NP /NJH /NJS");
            if (code >= 8 || code < 0) throw new IOException(L.T("کپی کامل نشد (robocopy کد ") + code + ").");

            log(L.T("ساخت junction در مسیر قبلی…"));
            MakeJunction(src, dst);
        }
        catch
        {
            // roll back: original data is still intact in the staging folder
            try { if (Directory.Exists(src) && Util.IsReparse(src)) Directory.Delete(src, false); } catch { }
            try { Directory.Move(staging, src); } catch { }
            try { Util.Run("cmd.exe", $"/c rd /s /q \"{dst}\""); } catch { }
            throw;
        }

        log(L.T("حذف نسخهٔ قدیمی…"));
        Util.Run("cmd.exe", $"/c rd /s /q \"{staging}\"");

        if (setEnv && !string.IsNullOrEmpty(it.EnvVar))
        {
            Environment.SetEnvironmentVariable(it.EnvVar, dst, EnvironmentVariableTarget.User);
            log(L.T("متغیر محیطی ") + it.EnvVar + L.T(" تنظیم شد."));
        }
        OpLog.Add("move", src + "  ->  " + dst, it.Size);
        log(L.T("انتقال «") + it.Title + L.T("» کامل شد."));
    }

    /// <summary>Bring a relocated folder back to its original place.</summary>
    public static void Restore(MoveItem it, Action<string> log)
    {
        string src = it.Source.TrimEnd('\\');
        if (!Util.IsReparse(src)) throw new InvalidOperationException(L.T("این پوشه منتقل نشده است."));
        string dst = JunctionTarget(src);
        if (string.IsNullOrEmpty(dst) || !Directory.Exists(dst)) throw new InvalidOperationException(L.T("مقصد junction پیدا نشد."));

        long size;
        FastScanner.Measure(dst, 0, out size, out _);
        if (new DriveInfo(Path.GetPathRoot(src)).AvailableFreeSpace < size + 512L * 1024 * 1024)
            throw new InvalidOperationException(L.T("فضای خالی درایو اصلی برای بازگردانی کافی نیست."));

        Directory.Delete(src, false); // removes only the junction, never the data
        log(L.T("بازگردانی به  ") + src + " …");
        int code = Util.Run("robocopy.exe", $"\"{dst}\" \"{src}\" /E /MOVE /COPY:DAT /DCOPY:DAT /R:1 /W:1 /MT:16 /XJ /NFL /NDL /NP /NJH /NJS");
        if (code >= 8 || code < 0)
        {
            // put things back the way they were so nothing is left half-way
            try { Util.Run("robocopy.exe", $"\"{src}\" \"{dst}\" /E /MOVE /R:1 /W:1 /XJ /NFL /NDL /NP /NJH /NJS"); } catch { }
            try { if (Directory.Exists(src)) Directory.Delete(src, true); MakeJunction(src, dst); } catch { }
            throw new IOException(L.T("بازگردانی کامل نشد (robocopy کد ") + code + ").");
        }

        if (!string.IsNullOrEmpty(it.EnvVar))
        {
            string cur = Environment.GetEnvironmentVariable(it.EnvVar, EnvironmentVariableTarget.User);
            if (string.Equals(cur?.TrimEnd('\\'), dst.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                Environment.SetEnvironmentVariable(it.EnvVar, null, EnvironmentVariableTarget.User);
        }
        OpLog.Add("restore", dst + "  ->  " + src, size);
        log(L.T("بازگردانی «") + it.Title + L.T("» کامل شد."));
    }

    static void MakeJunction(string link, string target)
    {
        var sb = new StringBuilder();
        int code = Util.Run("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"", l => sb.AppendLine(l));
        if (code != 0 || !Directory.Exists(link))
            throw new IOException(L.T("ساخت junction ناموفق بود: ") + sb);
    }

    public static string JunctionTarget(string path)
    {
        try
        {
            using var h = CreateFileW(path, 0, 7, IntPtr.Zero, 3, 0x02000000 /*BACKUP_SEMANTICS*/, IntPtr.Zero);
            if (h.IsInvalid) return null;
            var sb = new StringBuilder(1024);
            uint n = GetFinalPathNameByHandleW(h, sb, (uint)sb.Capacity, 0);
            if (n == 0 || n > sb.Capacity) return null;
            string s = sb.ToString();
            if (s.StartsWith(@"\\?\UNC\")) return @"\\" + s.Substring(8);
            if (s.StartsWith(@"\\?\")) return s.Substring(4);
            return s;
        }
        catch { return null; }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sa, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern uint GetFinalPathNameByHandleW(SafeFileHandle h, StringBuilder path, uint len, uint flags);
}
