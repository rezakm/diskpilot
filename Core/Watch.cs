using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = System.Windows.Forms;

namespace DiskPilot.Core;

/// <summary>
/// Optional background monitor: a tray icon that warns when a drive runs low, when free space
/// drops sharply within a day, or when removable junk (or the Windows Search index) piles up.
/// </summary>
public static class Watch
{
    const string RegKey = @"Software\DiskPilot";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const long GB = 1024L * 1024 * 1024;

    static WF.NotifyIcon _tray;
    static DispatcherTimer _timer;
    static HashSet<string> _told = new HashSet<string>();
    static DateTime _lastHeavy = DateTime.MinValue;
    static List<string> _heavyAlerts = new List<string>();
    static bool _busy;

    /// <summary>Raised on the UI thread when the user asks for the main window (tray click, second launch).</summary>
    public static Action<string> OpenRequested;

    // ---------- settings ----------

    static int GetInt(string name, int def)
    {
        try { using var k = Registry.CurrentUser.OpenSubKey(RegKey); return k?.GetValue(name) is int v ? v : def; }
        catch { return def; }
    }

    static void SetValue(string name, object value)
    {
        try { using var k = Registry.CurrentUser.CreateSubKey(RegKey); k.SetValue(name, value); } catch { }
    }

    public static bool Enabled
    {
        get => GetInt("Monitor", 0) == 1;
        set { SetValue("Monitor", value ? 1 : 0); if (value) Start(); else Stop(); }
    }

    /// <summary>Warn when a drive has less free space than this many GB.</summary>
    public static int ThresholdGb
    {
        get => GetInt("FreeGb", 15);
        set => SetValue("FreeGb", value);
    }

    static string ExePath => Process.GetCurrentProcess().MainModule.FileName;

    public static bool AutoStart
    {
        get
        {
            try { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("DiskPilot") != null; }
            catch { return false; }
        }
        set
        {
            try
            {
                using var k = Registry.CurrentUser.CreateSubKey(RunKey);
                if (value) k.SetValue("DiskPilot", "\"" + ExePath + "\" --tray");
                else k.DeleteValue("DiskPilot", false);
            }
            catch { }
        }
    }

    // ---------- tray icon ----------

    public static void Init()
    {
        if (Enabled) Start();
    }

    static void Start()
    {
        if (_tray != null) return;
        var menu = new WF.ContextMenuStrip();
        menu.Items.Add(L.T("باز کردن DiskPilot"), null, (_, __) => OpenRequested?.Invoke(null));
        menu.Items.Add(L.T("بررسی همین حالا"), null, async (_, __) => await CheckAsync(true));
        menu.Items.Add(new WF.ToolStripSeparator());
        menu.Items.Add(L.T("خروج"), null, (_, __) => { Stop(); System.Windows.Application.Current.Shutdown(); });

        _tray = new WF.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(ExePath),
            Text = "DiskPilot",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.DoubleClick += (_, __) => OpenRequested?.Invoke(null);
        _tray.BalloonTipClicked += (_, __) => OpenRequested?.Invoke("clean");

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(10) };
        _timer.Tick += async (_, __) => await CheckAsync(false);
        _timer.Start();
        var first = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        first.Tick += async (_, __) => { first.Stop(); await CheckAsync(false); };
        first.Start();
    }

    public static void Stop()
    {
        _timer?.Stop();
        _timer = null;
        if (_tray != null) { _tray.Visible = false; _tray.Dispose(); _tray = null; }
    }

    public static void TellHidden()
    {
        if (_tray == null || GetInt("HiddenTipShown", 0) == 1) return;
        SetValue("HiddenTipShown", 1);
        _tray.ShowBalloonTip(6000, "DiskPilot", L.T("برنامه در پس‌زمینه می‌ماند و فضای درایوها را زیر نظر دارد. برای خروج روی این آیکون راست‌کلیک کنید."), WF.ToolTipIcon.Info);
    }

    // ---------- checks ----------

    /// <summary>Runs the checks and returns every current warning. New warnings also pop up from the tray icon.</summary>
    public static async Task<List<string>> CheckAsync(bool manual)
    {
        if (_busy) return new List<string>();
        _busy = true;
        try
        {
            var alerts = await Task.Run(() => Collect(manual));
            var fresh = alerts.Where(a => !_told.Contains(a.Key)).Select(a => a.Value).ToList();
            _told = new HashSet<string>(alerts.Keys); // a warning that went away may be raised again later
            if (fresh.Count > 0 && _tray != null)
                _tray.ShowBalloonTip(10000, "DiskPilot", string.Join("\n", fresh), WF.ToolTipIcon.Warning);
            return alerts.Values.ToList();
        }
        finally { _busy = false; }
    }

    static Dictionary<string, string> Collect(bool manual)
    {
        var alerts = new Dictionary<string, string>();
        long limit = ThresholdGb * GB;

        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                string letter = d.Name.Substring(0, 1);
                long free = d.AvailableFreeSpace;

                if (free < limit)
                    alerts["low" + letter] = L.T("درایو ") + letter + L.T(": فقط ") + Util.Size(free) + L.T(" فضای خالی مانده است");

                // sharp drop: compare with a baseline that is refreshed once a day
                string name = "Free_" + letter;
                string saved = null;
                using (var k = Registry.CurrentUser.OpenSubKey(RegKey)) saved = k?.GetValue(name) as string;
                var parts = (saved ?? "").Split(';');
                if (parts.Length == 2 && long.TryParse(parts[0], out long ticks) && long.TryParse(parts[1], out long before)
                    && DateTime.UtcNow.Ticks - ticks < TimeSpan.FromHours(24).Ticks && DateTime.UtcNow.Ticks >= ticks)
                {
                    if (before - free >= 10 * GB)
                        alerts["drop" + letter + ticks] = L.T("فضای خالی درایو ") + letter + L.T(" در ۲۴ ساعت گذشته ") + Util.Size(before - free) + L.T(" کم شده است");
                }
                else SetValue(name, DateTime.UtcNow.Ticks + ";" + free);
            }
            catch { }
        }

        // the heavier checks walk folders, so they run at most every six hours (or on demand)
        if (manual || DateTime.UtcNow - _lastHeavy > TimeSpan.FromHours(6))
        {
            _lastHeavy = DateTime.UtcNow;
            var heavy = new List<string>();
            try
            {
                var rules = JunkEngine.BuildRules().Where(r => r.Risk == Risk.Safe).ToList();
                Parallel.ForEach(rules, new ParallelOptions { MaxDegreeOfParallelism = 2 }, JunkEngine.Measure);
                long junk = rules.Sum(r => r.Size);
                if (junk >= 10 * GB) heavy.Add(Util.Size(junk) + L.T(" فایل زائد بی‌خطر قابل پاک‌سازی است"));

                string search = Environment.ExpandEnvironmentVariables(@"%ProgramData%\Microsoft\Search\Data\Applications\Windows");
                FastScanner.Measure(search, 0, out long idx, out _);
                if (idx >= 10 * GB) heavy.Add(L.T("ایندکس جست‌وجوی ویندوز ") + Util.Size(idx) + L.T(" جا گرفته است؛ از صفحهٔ «افزایش کارایی» بازسازی‌اش کنید"));
            }
            catch { }
            _heavyAlerts = heavy;
        }
        for (int i = 0; i < _heavyAlerts.Count; i++) alerts["heavy" + i] = _heavyAlerts[i];
        return alerts;
    }
}
