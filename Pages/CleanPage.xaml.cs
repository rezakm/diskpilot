using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using DiskPilot.Core;

namespace DiskPilot.Pages;

public partial class CleanPage : UserControl
{
    readonly List<JunkRule> _rules = JunkEngine.BuildRules();
    bool _busy, _scanned;

    public CleanPage()
    {
        InitializeComponent();
        RuleList.ItemsSource = _rules;
        Loaded += (_, __) => { if (!_scheduleReady) LoadSchedule(); };
        foreach (var r in _rules)
            r.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(JunkRule.Checked)) UpdateTotal(); };
    }

    bool _scheduleReady;

    async void LoadSchedule()
    {
        string freq = await Task.Run(() => Schedule.Frequency);
        foreach (ComboBoxItem item in ScheduleBox.Items)
            if ((string)item.Tag == freq) ScheduleBox.SelectedItem = item;
        ShowLastRun();
        _scheduleReady = true;
    }

    void ShowLastRun()
    {
        string last = Schedule.LastRun;
        ScheduleText.Text = last.Length > 0 ? L.T("آخرین اجرای خودکار: ") + last : "";
    }

    async void Schedule_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_scheduleReady || !(ScheduleBox.SelectedItem is ComboBoxItem item)) return;
        string freq = (string)item.Tag;
        bool ok = await Task.Run(() => Schedule.Set(freq));
        if (ok) return;
        Util.Warn(L.T("زمان‌بندی ثبت نشد. ممکن است Task Scheduler ویندوز غیرفعال باشد."));
        _scheduleReady = false;
        ScheduleBox.SelectedIndex = 0;
        _scheduleReady = true;
    }

    public void StartScan() => Scan_Click(null, null);

    async void Scan_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        SetBusy(true);
        StatusText.Text = L.T("در حال اسکن…");
        foreach (var r in _rules) { r.Status = L.T("در حال بررسی…"); r.Size = 0; }

        await Task.Run(() => Parallel.ForEach(_rules, new ParallelOptions { MaxDegreeOfParallelism = 4 }, JunkEngine.Measure));

        foreach (var r in _rules)
        {
            if (r.Blocked) r.Checked = false;
            else if (!_scanned) r.Checked = r.Risk == Risk.Safe && r.Size > 0;
            else if (r.Size == 0) r.Checked = false;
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

        string msg = Util.Size(picked.Sum(r => r.Size)) + L.T(" در ") + picked.Count + L.T(" دسته حذف می‌شود. این کار قابل بازگشت نیست.");
        var caution = picked.Where(r => r.Risk == Risk.Caution).ToList();
        if (caution.Count > 0)
            msg += L.T("\n\nموارد «با احتیاط» انتخاب‌شده:\n") + string.Join("\n", caution.Select(r => "• " + r.Title + " — " + r.Desc));
        if (!Util.Ask(msg + L.T("\n\nادامه می‌دهید؟"))) return;

        SetBusy(true);
        long freed = 0; int failed = 0;
        foreach (var r in picked)
        {
            r.Status = L.T("در حال حذف…");
            StatusText.Text = L.T("حذف: ") + r.Title;
            int f = 0;
            long got = await Task.Run(() => JunkEngine.Clean(r, out f));
            OpLog.Add("clean", r.Title, got);
            freed += got; failed += f;
        }

        await Task.Run(() => Parallel.ForEach(picked, new ParallelOptions { MaxDegreeOfParallelism = 4 }, JunkEngine.Measure));
        foreach (var r in picked) r.Checked = false;
        SetBusy(false);
        UpdateTotal();
        StatusText.Text = Util.Size(freed) + L.T(" آزاد شد") + (failed > 0 ? " · " + failed + L.T(" فایلِ در حال استفاده رد شد") : "");
    }

    void SelectSafe_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in _rules) r.Checked = r.Risk == Risk.Safe && r.Size > 0 && !r.Blocked;
    }

    void SelectNone_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in _rules) r.Checked = false;
    }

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
        long all = _rules.Sum(r => r.Size);
        TotalText.Text = Util.Size(selected) + L.T(" انتخاب شده");
        if (!_busy) StatusText.Text = L.T("مجموع قابل حذف: ") + Util.Size(all);
        CleanBtn.IsEnabled = !_busy && selected > 0;
    }
}
