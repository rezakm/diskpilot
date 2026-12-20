using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace DiskPilot.Core;

/// <summary>
/// Unattended cleanup of the "safe" categories on a schedule. It is a normal Windows scheduled task that
/// starts this exe with --autoclean, so it works whether or not the app (or its tray icon) is running.
/// </summary>
public static class Schedule
{
    const string TaskName = "DiskPilot Auto Cleanup";
    const string RegKey = @"Software\DiskPilot";

    static string LogFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DiskPilot", "autoclean.log");

    /// <summary>"" (off), "DAILY", "WEEKLY" or "MONTHLY".</summary>
    public static string Frequency
    {
        get
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(RegKey);
                string f = k?.GetValue("AutoClean") as string ?? "";
                // the task may have been removed outside the app
                return f.Length > 0 && Util.Run("schtasks.exe", "/Query /TN \"" + TaskName + "\"", null, 15000) == 0 ? f : "";
            }
            catch { return ""; }
        }
    }

    /// <summary>Creates, changes or removes the scheduled task. Returns false if Windows refused.</summary>
    public static bool Set(string frequency)
    {
        int code;
        if (string.IsNullOrEmpty(frequency))
        {
            Util.Run("schtasks.exe", "/Delete /F /TN \"" + TaskName + "\"", null, 15000);
            code = 0;
        }
        else
        {
            string exe = Process.GetCurrentProcess().MainModule.FileName;
            code = Util.Run("schtasks.exe",
                "/Create /F /TN \"" + TaskName + "\" /SC " + frequency + " /ST 13:00 /TR \"\\\"" + exe + "\\\" --autoclean\"", null, 15000);
        }
        if (code != 0) return false;
        try { using var k = Registry.CurrentUser.CreateSubKey(RegKey); k.SetValue("AutoClean", frequency ?? ""); } catch { }
        return true;
    }

    /// <summary>The last line of the cleanup log, e.g. "2026-11-11 13:00 | freed 1.2 GB".</summary>
    public static string LastRun
    {
        get
        {
            try { return File.Exists(LogFile) ? File.ReadLines(LogFile).LastOrDefault(l => l.Trim().Length > 0) ?? "" : ""; }
            catch { return ""; }
        }
    }

    /// <summary>Runs without any window: cleans every safe category this user is allowed to clean and logs the result.</summary>
    public static void RunHeadless()
    {
        try
        {
            var rules = JunkEngine.BuildRules().Where(r => r.Risk == Risk.Safe && !r.Blocked).ToList();
            Parallel.ForEach(rules, new ParallelOptions { MaxDegreeOfParallelism = 2 }, JunkEngine.Measure);
            long freed = 0; int skipped = 0;
            foreach (var r in rules.Where(r => r.Size > 0))
            {
                freed += JunkEngine.Clean(r, out int failed);
                skipped += failed;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(LogFile));
            string size = Util.Size(freed).Replace("‪", "").Replace("‬", "");
            File.AppendAllText(LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " | freed " + size + " | files in use skipped: " + skipped + Environment.NewLine);
            OpLog.Add("auto", "", freed);
        }
        catch { }
    }
}
