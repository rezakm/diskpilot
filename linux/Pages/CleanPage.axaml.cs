using Avalonia.Controls;
using Avalonia.Interactivity;
using DiskPilot.Core;

namespace DiskPilot.Pages;

public partial class CleanPage : UserControl
{
    List<JunkRule> _rules = new();
    bool _loaded, _busy, _scanned, _scheduleReady;

    public CleanPage() { InitializeComponent(); }

    public async void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        _rules = JunkEngine.BuildRules();
        RuleList.ItemsSource = _rules;
        foreach (var r in _rules)
            r.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(JunkRule.Checked)) UpdateTotal(); };

        string freq = await Task.Run(() => Schedule.Frequency);
        ScheduleBox.SelectedItem = ScheduleBox.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == freq);
        string last = Schedule.LastRun;
        ScheduleText.Text = last.Length > 0 ? L.T("آخرین اجرای خودکار: ") + "\u200E" + last + "\u200E" : "";
        _scheduleReady = true;
    }

    async void Schedule_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_scheduleReady || ScheduleBox.SelectedItem is not ComboBoxItem item) return;
        string freq = (string)item.Tag;
        if (await Task.Run(() => Schedule.Set(freq))) return;
        _scheduleReady = false;
        ScheduleBox.SelectedIndex = 0;
        _scheduleReady = true;
        await Dialogs.Warn(L.T("زمان‌بندی ثبت نشد. این امکان به systemd نیاز دارد."));
    }

    public void StartScan()
    {
        EnsureLoaded();
        Scan_Click(null, null);
    }

    static Task MeasureAll(List<JunkRule> rules) => Task.Run(() => Parallel.ForEach(rules, new ParallelOptions { MaxDegreeOfParallelism = 4 }, JunkEngine.Measure));

    async void Scan_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        SetBusy(true);
        StatusText.Text = L.T("در حال اسکن…");
        foreach (var r in _rules) { r.Status = L.T("در حال بررسی…"); r.Size = 0; }
        await MeasureAll(_rules);
        foreach (var r in _rules)
        {
            if (r.Blocked || r.Size == 0) r.Checked = false;
            else if (!_scanned) r.Checked = r.Risk == Risk.Safe;
        }
        _scanned = true;
        SetBusy(false);
        UpdateTotal();
    }

    async void Clean_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var picked = _rules.Where(r => r.Checked && r.Size > 0 && !r.Blocked).ToList();
        if (picked.Count == 0) return;

        string msg = Util.Size(picked.Sum(r => r.Size)) + L.T(" در ") + picked.Count + (Settings.RecycleDeletes
            ? L.T(" دسته پاک می‌شود. فایل‌های خودتان به سطل زباله می‌روند؛ فایل‌های موقت و سیستمی برای همیشه حذف می‌شوند.")
            : L.T(" دسته حذف می‌شود. این کار قابل بازگشت نیست."));
        var caution = picked.Where(r => r.Risk == Risk.Caution).ToList();
        if (caution.Count > 0)
            msg += L.T("\n\nموارد «با احتیاط» انتخاب‌شده:\n") + string.Join("\n", caution.Select(r => "• " + r.Title + " — " + r.Desc));
        if (!await Dialogs.Ask(msg + L.T("\n\nادامه می‌دهید؟"))) return;

        SetBusy(true);
        long freed = 0; int failed = 0;
        var open = new List<string>();
        foreach (var r in picked.Where(r => !r.NeedsAdmin))
        {
            r.Status = L.T("در حال حذف…");
            StatusText.Text = L.T("حذف: ") + r.Title;
            int f = 0;
            long got = await Task.Run(() => JunkEngine.Clean(r, out f, open));
            if (got > 0) OpLog.Add("clean", r.Title, got);
            freed += got; failed += f;
        }

        // all system items together, so the password is asked for only once
        var system = picked.Where(r => r.NeedsAdmin).ToList();
        bool refused = false;
        if (system.Count > 0)
        {
            StatusText.Text = L.T("در حال حذف فایل‌های سیستمی…");
            var before = system.ToDictionary(r => r, r => r.Size);
            refused = Util.ElevationRefused(await Task.Run(() => JunkEngine.CleanSystem(system)));
            await MeasureAll(system);
            foreach (var r in system)
            {
                long got = Math.Max(0, before[r] - r.Size);
                if (got > 0 && !refused) OpLog.Add("clean", r.Title, got);
                freed += refused ? 0 : got;
            }
        }

        await MeasureAll(picked.Where(r => !r.NeedsAdmin).ToList());
        foreach (var r in picked) r.Checked = false;
        SetBusy(false);
        UpdateTotal();
        StatusText.Text = Util.Size(freed) + L.T(" آزاد شد") + (failed > 0 ? " · " + failed + L.T(" فایل حذف نشد") : "") + (refused ? " · " + L.T("موارد سیستمی بدون رمز پاک نشدند") : "");
        if (open.Count > 0)
            await Dialogs.Info(L.T("این برنامه‌ها باز بودند و کششان دست نخورد. آن‌ها را ببندید و دوباره پاک‌سازی کنید:\n\n") + string.Join(", ", open));
    }

    void SelectSafe_Click(object sender, RoutedEventArgs e) { foreach (var r in _rules) r.Checked = r.Risk == Risk.Safe && r.Size > 0 && !r.Blocked; }
    void SelectNone_Click(object sender, RoutedEventArgs e) { foreach (var r in _rules) r.Checked = false; }

    void SetBusy(bool busy)
    {
        _busy = busy;
        ScanBtn.IsEnabled = !busy;
        CleanBtn.IsEnabled = !busy && _scanned;
    }

    void UpdateTotal()
    {
        if (!_scanned) return;
        long selected = _rules.Where(r => r.Checked && !r.Blocked).Sum(r => r.Size);
        TotalText.Text = Util.Size(selected) + L.T(" انتخاب شده");
        if (!_busy) StatusText.Text = L.T("مجموع قابل حذف: ") + Util.Size(_rules.Sum(r => r.Size));
        CleanBtn.IsEnabled = !_busy && selected > 0;
    }
}
