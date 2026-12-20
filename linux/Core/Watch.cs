using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;

namespace DiskPilot.Core;

/// <summary>
/// Optional background monitor: a tray icon that warns when a drive runs low, when free space drops sharply within a
/// day, or when removable junk piles up.
/// </summary>
public static class Watch
{
    const long GB = 1024L * 1024 * 1024;

    static TrayIcon _tray;
    static DispatcherTimer _timer;
    static HashSet<string> _told = new();
    static DateTime _lastHeavy = DateTime.MinValue;
    static List<string> _heavyAlerts = new();
    static bool _busy;

    /// <summary>Raised on the UI thread when the user asks for the main window from the tray.</summary>
    public static Action<string> OpenRequested;
    public static Action QuitRequested;

    public static bool Enabled
    {
        get => Settings.Get("Monitor") == "1";
        set { Settings.Set("Monitor", value ? "1" : "0"); if (value) Start(); else Stop(); }
    }

    /// <summary>Warn when a drive has less free space than this many GB.</summary>
    public static int ThresholdGb
    {
        get => Settings.GetInt("FreeGb", 15);
        set => Settings.Set("FreeGb", value.ToString());
    }

    public static void Init()
    {
        if (Enabled) Start();
    }

    static void Start()
    {
        if (_timer != null) return;
        try
        {
            NativeMenuItem Item(string text, Action action)
            {
                var i = new NativeMenuItem(text);
                i.Click += (_, _) => action();
                return i;
            }
            var menu = new NativeMenu();
            menu.Items.Add(Item(L.T("باز کردن DiskPilot"), () => OpenRequested?.Invoke(null)));
            menu.Items.Add(Item(L.T("بررسی همین حالا"), async () => await CheckAsync(true)));
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(Item(L.T("خروج"), () => QuitRequested?.Invoke()));
            _tray = new TrayIcon { ToolTipText = "DiskPilot", Menu = menu, Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://diskpilot/Assets/icon.png"))), IsVisible = true };
            _tray.Clicked += (_, _) => OpenRequested?.Invoke(null);
            TrayIcon.SetIcons(Application.Current!, new TrayIcons { _tray });
        }
        catch { _tray = null; /* the desktop has no tray; notifications still work */ }

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(10) };
        _timer.Tick += async (_, _) => await CheckAsync(false);
        _timer.Start();
        DispatcherTimer.RunOnce(async () => { if (_timer != null) await CheckAsync(false); }, TimeSpan.FromSeconds(20));
    }

    public static void Stop()
    {
        _timer?.Stop();
        _timer = null;
        _tray?.Dispose();
        _tray = null;
    }

    public static void TellHidden()
    {
        if (Settings.Get("HiddenTipShown") == "1") return;
        Settings.Set("HiddenTipShown", "1");
        Notify(L.T("برنامه در پس‌زمینه می‌ماند و فضای درایوها را زیر نظر دارد. برای باز کردن پنجره، آیکون برنامه یا خود DiskPilot را دوباره اجرا کنید."), false);
    }

    static void Notify(string text, bool warning) => Task.Run(() =>
    {
        if (Util.Has("notify-send")) Util.Run("notify-send", new[] { "-a", "DiskPilot", "-i", warning ? "dialog-warning" : "diskpilot", "--", "DiskPilot", text }, null, 10000);
    });

    /// <summary>Runs the checks and returns every current warning. New warnings also pop up as notifications.</summary>
    public static async Task<List<string>> CheckAsync(bool manual)
    {
        if (_busy) return new List<string>();
        _busy = true;
        try
        {
            var alerts = await Task.Run(() => Collect(manual));
            var fresh = alerts.Where(a => !_told.Contains(a.Key)).Select(a => a.Value).ToList();
            _told = new HashSet<string>(alerts.Keys); // a warning that went away may be raised again later
            if (fresh.Count > 0 && _timer != null) Notify(string.Join("\n", fresh), true);
            return alerts.Values.ToList();
        }
        finally { _busy = false; }
    }

    static Dictionary<string, string> Collect(bool manual)
    {
        var alerts = new Dictionary<string, string>();
        long limit = ThresholdGb * GB;

        foreach (var v in Mounts.Volumes().Where(v => !v.Network && !v.Removable))
        {
            // a small partition is not "low" just because it is smaller than the limit
            if (v.Available < Math.Min(limit, v.Total / 10))
                alerts["low" + v.Root] = L.T("درایو ") + v.Root + L.T(": فقط ") + Util.Size(v.Available) + L.T(" فضای خالی مانده است");

            // sharp drop: compare with a baseline that is refreshed once a day
            string name = "Free:" + v.Root;
            var parts = Settings.Get(name).Split(';');
            if (parts.Length == 2 && long.TryParse(parts[0], out long ticks) && long.TryParse(parts[1], out long before)
                && DateTime.UtcNow.Ticks >= ticks && DateTime.UtcNow.Ticks - ticks < TimeSpan.FromHours(24).Ticks)
            {
                if (before - v.Available >= 10 * GB)
                    alerts["drop" + v.Root + ticks] = L.T("فضای خالی درایو ") + v.Root + L.T(" در ۲۴ ساعت گذشته ") + Util.Size(before - v.Available) + L.T(" کم شده است");
            }
            else Settings.Set(name, DateTime.UtcNow.Ticks + ";" + v.Available);
        }

        // measuring junk walks many folders, so it runs at most every six hours (or on demand)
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
            }
            catch { }
            _heavyAlerts = heavy;
        }
        for (int i = 0; i < _heavyAlerts.Count; i++) alerts["heavy" + i] = _heavyAlerts[i];
        return alerts;
    }
}
