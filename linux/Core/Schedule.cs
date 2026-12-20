namespace DiskPilot.Core;

/// <summary>
/// Unattended cleanup of the user's own "safe" categories. It is a normal systemd user timer that starts this program
/// with --autoclean, so it works whether or not the app (or its tray icon) is running.
/// </summary>
public static class Schedule
{
    const string Unit = "diskpilot-autoclean";
    static string UnitDir => Path.Combine(Dirs.Config, "systemd", "user");
    static string ServiceFile => Path.Combine(UnitDir, Unit + ".service");
    static string TimerFile => Path.Combine(UnitDir, Unit + ".timer");
    static string LogFile => Path.Combine(Dirs.AppData, "autoclean.log");

    static int Systemctl(params string[] args) => Util.Run("systemctl", new[] { "--user" }.Concat(args), null, 15000);

    /// <summary>"" (off), "DAILY", "WEEKLY" or "MONTHLY".</summary>
    public static string Frequency
    {
        get
        {
            string f = Settings.Get("AutoClean");
            // the timer may have been removed outside the app
            return f.Length > 0 && File.Exists(TimerFile) && Systemctl("is-enabled", Unit + ".timer") == 0 ? f : "";
        }
    }

    public static string ServiceText(string exe) =>
        "[Unit]\nDescription=DiskPilot automatic cleanup\n\n[Service]\nType=oneshot\nExecStart=\"" + exe.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("%", "%%").Replace("$", "$$")
        + "\" --autoclean\nNice=10\nIOSchedulingClass=idle\n";

    public static string TimerText(string frequency) =>
        "[Unit]\nDescription=DiskPilot automatic cleanup\n\n[Timer]\nOnCalendar=" + frequency switch { "DAILY" => "*-*-* 13:00:00", "WEEKLY" => "Sun *-*-* 13:00:00", _ => "*-*-01 13:00:00" }
        + "\nPersistent=true\n\n[Install]\nWantedBy=timers.target\n";

    /// <summary>Creates, changes or removes the timer. Returns false if systemd refused.</summary>
    public static bool Set(string frequency)
    {
        try
        {
            if (string.IsNullOrEmpty(frequency))
            {
                Systemctl("disable", "--now", Unit + ".timer");
                File.Delete(TimerFile);
                File.Delete(ServiceFile);
                Systemctl("daemon-reload");
                Settings.Set("AutoClean", "");
                return true;
            }
            Directory.CreateDirectory(UnitDir);
            File.WriteAllText(ServiceFile, ServiceText(Util.ExePath));
            File.WriteAllText(TimerFile, TimerText(frequency));
            if (Systemctl("daemon-reload") != 0 || Systemctl("enable", Unit + ".timer") != 0 || Systemctl("restart", Unit + ".timer") != 0)
            {
                File.Delete(TimerFile);
                File.Delete(ServiceFile);
                return false;
            }
            Settings.Set("AutoClean", frequency);
            return true;
        }
        catch { return false; }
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

    /// <summary>Runs without any window: cleans every safe category that needs no password and logs the result.</summary>
    public static void RunHeadless()
    {
        var rules = JunkEngine.BuildRules().Where(r => r.Risk == Risk.Safe && !r.NeedsAdmin).ToList();
        Parallel.ForEach(rules, new ParallelOptions { MaxDegreeOfParallelism = 2 }, JunkEngine.Measure);
        long freed = 0; int failed = 0;
        var open = new List<string>();
        foreach (var r in rules.Where(r => r.Size > 0))
        {
            freed += JunkEngine.Clean(r, out int f, open);
            failed += f;
        }
        Directory.CreateDirectory(Dirs.AppData);
        string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " | freed " + Util.PlainSize(freed) + (failed > 0 ? " | not deleted: " + failed : "") + (open.Count > 0 ? " | open programs skipped: " + string.Join(", ", open) : "");
        File.AppendAllText(LogFile, line + "\n");
        OpLog.Add("auto", "", freed);
        Console.WriteLine(line);
    }
}
