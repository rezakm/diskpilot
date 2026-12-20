using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DiskPilot.Core;

namespace DiskPilot.Pages;

public partial class DevPage : UserControl
{
    List<DevItem> _all = new List<DevItem>();
    List<DevItem> _shown = new List<DevItem>();
    DevScanner _scanner;
    string _customRoot;
    bool _loaded, _toolBusy;
    readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
    readonly Stopwatch _watch = new Stopwatch();

    public DevPage()
    {
        InitializeComponent();
        _timer.Tick += (_, __) =>
        {
            if (_scanner != null) StatusText.Text = L.T("فهرست کردن فایل‌ها: ") + _scanner.FilesSeen.ToString("N0");
        };
    }

    public async void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        var drives = DashboardPage.LoadDrives();
        DriveBox.ItemsSource = drives;
        DriveBox.SelectedItem = drives.FirstOrDefault(d => d.Root.Equals(DashboardPage.SystemRoot, StringComparison.OrdinalIgnoreCase)) ?? drives.FirstOrDefault();

        var info = await Task.Run(() => new { Docker = DevTools.DockerAvailable(), Disks = DevTools.FindVhdx() });
        DockerDfBtn.IsEnabled = DockerPruneBtn.IsEnabled = info.Docker;
        VhdxList.ItemsSource = info.Disks;
    }

    void Drive_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (DriveBox.SelectedItem != null) _customRoot = null;
    }

    void PickFolder_Click(object sender, RoutedEventArgs e)
    {
        using var dlg = new System.Windows.Forms.FolderBrowserDialog { Description = L.T("پوشه‌ای که پروژه‌هایتان در آن است"), ShowNewFolderButton = false };
        if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        DriveBox.SelectedItem = null;
        _customRoot = dlg.SelectedPath;
        StatusText.Text = _customRoot;
    }

    async void Scan_Click(object sender, RoutedEventArgs e)
    {
        if (_scanner != null) return;
        string root = _customRoot ?? (DriveBox.SelectedItem as DriveCard)?.Root;
        if (root == null) return;

        var scanner = _scanner = new DevScanner();
        ScanBtn.IsEnabled = false;
        DeleteBtn.IsEnabled = false;
        CancelBtn.Visibility = Visibility.Visible;
        ItemList.Visibility = Visibility.Collapsed;
        EmptyText.Text = L.T("در حال جست‌وجو…");
        EmptyText.Visibility = Visibility.Visible;
        _watch.Restart();
        _timer.Start();

        List<DevItem> items = null;
        try { items = await Task.Run(() => scanner.Find(root)); }
        catch (Exception ex) { Util.Warn(L.T("جست‌وجو ناموفق بود:\n") + ex.Message); }

        _timer.Stop();
        _watch.Stop();
        _scanner = null;
        ScanBtn.IsEnabled = true;
        CancelBtn.Visibility = Visibility.Collapsed;

        if (items == null)
        {
            StatusText.Text = L.T("جست‌وجو لغو شد.");
            EmptyText.Text = L.T("درایو یا پوشهٔ پروژه‌هایتان را انتخاب کنید و جست‌وجو را شروع کنید.");
            return;
        }

        foreach (var i in items)
        {
            int days = i.LastTouched == DateTime.MinValue ? -1 : (int)(DateTime.Now - i.LastTouched).TotalDays;
            i.AgeText = days < 0 ? "" : days < 1 ? L.T("امروز تغییر کرده") : days < 60 ? days + L.T(" روز بدون تغییر") : (days / 30) + L.T(" ماه بدون تغییر");
            i.PropertyChanged += (_, a) => { if (a.PropertyName == nameof(DevItem.Checked)) UpdateTotal(); };
        }
        _all = items;
        ApplyFilter();
    }

    void Cancel_Click(object sender, RoutedEventArgs e) => _scanner?.Stop();

    void Age_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loaded && _all.Count > 0 && _scanner == null) ApplyFilter();
    }

    void ApplyFilter()
    {
        int minDays = int.Parse((string)((ComboBoxItem)AgeBox.SelectedItem).Tag);
        DateTime cutoff = DateTime.Now.AddDays(-minDays);
        _shown = _all.Where(i => minDays == 0 || (i.LastTouched != DateTime.MinValue && i.LastTouched < cutoff)).ToList();
        foreach (var i in _all.Except(_shown)) i.Checked = false;
        ItemList.ItemsSource = _shown;

        StatusText.Text = _shown.Count + L.T(" پوشه · ") + Util.Size(_shown.Sum(i => i.Size))
                        + (_shown.Count < _all.Count ? "  (" + L.T("از مجموع ") + _all.Count + ")" : "");
        bool any = _shown.Count > 0;
        ItemList.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        if (!any) EmptyText.Text = _all.Count == 0 ? L.T("پوشهٔ قابل پاک‌سازی‌ای در پروژه‌ها پیدا نشد.") : L.T("هیچ پروژه‌ای این‌قدر قدیمی نیست؛ بازهٔ زمانی را کوتاه‌تر کنید.");
        UpdateTotal();
    }

    void SelectAll_Click(object sender, RoutedEventArgs e) { foreach (var i in _shown) i.Checked = true; }
    void SelectNone_Click(object sender, RoutedEventArgs e) { foreach (var i in _all) i.Checked = false; }

    void UpdateTotal()
    {
        long selected = _shown.Where(i => i.Checked).Sum(i => i.Size);
        TotalText.Text = selected > 0 ? Util.Size(selected) + L.T(" انتخاب شده") : "";
        DeleteBtn.IsEnabled = selected > 0 && _scanner == null;
    }

    void Open_Click(object sender, RoutedEventArgs e)
    {
        if (ItemList.SelectedItem is DevItem i) Util.OpenInExplorer(i.Path);
    }

    async void Delete_Click(object sender, RoutedEventArgs e)
    {
        var picked = _shown.Where(i => i.Checked).ToList();
        if (picked.Count == 0) return;
        if (!Util.Ask(picked.Count + L.T(" پوشه (") + Util.Size(picked.Sum(i => i.Size)) + L.T(") برای همیشه حذف شود؟\n\nاین پوشه‌ها با نصب دوبارهٔ وابستگی‌ها یا build دوباره ساخته می‌شوند، ولی به سطل بازیافت نمی‌روند.")))
            return;

        DeleteBtn.IsEnabled = false;
        long freed = 0; int failed = 0;
        foreach (var i in picked)
        {
            StatusText.Text = L.T("حذف: ") + i.Path;
            bool ok = await Task.Run(() => DevScanner.Delete(i.Path));
            if (ok) { freed += i.Size; _all.Remove(i); OpLog.Add("dev", i.Path, i.Size); } else failed++;
        }
        ApplyFilter();
        StatusText.Text = Util.Size(freed) + L.T(" آزاد شد") + (failed > 0 ? " · " + failed + L.T(" پوشه کامل حذف نشد") : "");
    }

    // ---------- Docker / WSL ----------

    void Log(string line) => Dispatcher.BeginInvoke(new Action(() =>
    {
        LogText.Text += line + "\n";
        LogScroll.ScrollToEnd();
    }));

    async Task RunTool(Action work)
    {
        if (_toolBusy) return;
        _toolBusy = true;
        try { await Task.Run(work); }
        catch (Exception ex) { Log("Error: " + ex.Message); }
        _toolBusy = false;
    }

    async void DockerDf_Click(object sender, RoutedEventArgs e) =>
        await RunTool(() => { Log("> docker system df"); Util.Run("docker.exe", "system df", Log, 60000); });

    async void DockerPrune_Click(object sender, RoutedEventArgs e)
    {
        if (!Util.Ask(L.T("همهٔ ایمیج‌های بدون کانتینر، کانتینرهای متوقف‌شده و کش build داکر حذف شوند؟\n\nVolumeها (دیتابیس‌ها و دادهٔ کانتینرها) دست نمی‌خورند. ایمیج‌های حذف‌شده در صورت نیاز دوباره دانلود می‌شوند."))) return;
        await RunTool(() => { Log("> docker system prune -a -f"); Util.Run("docker.exe", "system prune -a -f", Log); });
    }

    async void Compact_Click(object sender, RoutedEventArgs e)
    {
        if (!(((FrameworkElement)sender).DataContext is VhdxInfo disk)) return;
        if (!Util.IsAdmin) { Util.Warn(L.T("فشرده‌سازی دیسک مجازی به دسترسی ادمین نیاز دارد. از دکمهٔ «اجرا با دسترسی ادمین» در نوار کناری استفاده کنید.")); return; }
        if (!Util.Ask(L.T("WSL و Docker Desktop برای فشرده‌سازی خاموش می‌شوند و کانتینرها و ترمینال‌های لینوکس باز بسته خواهند شد. ادامه می‌دهید؟\n\n") + disk.Path)) return;
        await RunTool(() => DevTools.CompactVhdx(disk.Path, Log));
        VhdxList.ItemsSource = await Task.Run(DevTools.FindVhdx);
    }
}
