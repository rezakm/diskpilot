using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using DiskPilot.Core;

namespace DiskPilot.Pages;

public partial class DevPage : UserControl
{
    List<DevItem> _all = new(), _shown = new();
    DevScanner _scanner;
    string _customRoot;
    bool _loaded, _toolBusy;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };

    public DevPage()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => { if (_scanner != null) StatusText.Text = L.T("فهرست کردن فایل‌ها: ") + _scanner.FilesSeen.ToString("N0"); };
    }

    public void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        DriveBox.ItemsSource = DashboardPage.ScanRoots();
        DriveBox.SelectedIndex = 0;
        DockerCard.IsVisible = Util.Has("docker");
    }

    void Drive_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (DriveBox.SelectedItem != null) _customRoot = null;
    }

    async void PickFolder_Click(object sender, RoutedEventArgs e)
    {
        if (await Dialogs.PickFolder(this, L.T("پوشه‌ای که پروژه‌هایتان در آن است")) is not { } path) return;
        DriveBox.SelectedItem = null;
        _customRoot = path;
        StatusText.Text = path;
    }

    async void Scan_Click(object sender, RoutedEventArgs e)
    {
        string root = _customRoot ?? (DriveBox.SelectedItem as DriveCard)?.Root;
        if (_scanner != null || root == null) return;

        var scanner = _scanner = new DevScanner();
        ScanBtn.IsEnabled = DeleteBtn.IsEnabled = false;
        CancelBtn.IsVisible = true;
        ItemList.IsVisible = false;
        EmptyText.Text = L.T("در حال جست‌وجو…");
        EmptyText.IsVisible = true;
        _timer.Start();

        List<DevItem> items = null;
        string error = null;
        try { items = await Task.Run(() => scanner.Find(root)); }
        catch (Exception ex) { error = ex.Message; }

        _timer.Stop();
        _scanner = null;
        ScanBtn.IsEnabled = true;
        CancelBtn.IsVisible = false;

        if (items == null)
        {
            StatusText.Text = L.T("جست‌وجو لغو شد.");
            EmptyText.Text = L.T("درایو یا پوشهٔ پروژه‌هایتان را انتخاب کنید و جست‌وجو را شروع کنید.");
            if (error != null) await Dialogs.Warn(L.T("جست‌وجو ناموفق بود:\n") + error);
            return;
        }

        foreach (var i in items)
        {
            int days = i.LastTouched == DateTime.MinValue ? -1 : (int)(DateTime.Now - i.LastTouched).TotalDays;
            i.AgeText = days < 0 ? "" : days < 1 ? L.T("امروز تغییر کرده") : days < 60 ? days + L.T(" روز بدون تغییر") : days / 30 + L.T(" ماه بدون تغییر");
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
        int minDays = int.Parse((string)((ComboBoxItem)AgeBox.SelectedItem)!.Tag!);
        DateTime cutoff = DateTime.Now.AddDays(-minDays);
        _shown = _all.Where(i => minDays == 0 || (i.LastTouched != DateTime.MinValue && i.LastTouched < cutoff)).ToList();
        foreach (var i in _all.Except(_shown)) i.Checked = false;
        ItemList.ItemsSource = _shown;

        StatusText.Text = _shown.Count + L.T(" پوشه · ") + Util.Size(_shown.Sum(i => i.Size)) + (_shown.Count < _all.Count ? "  (" + L.T("از مجموع ") + _all.Count + ")" : "");
        ItemList.IsVisible = _shown.Count > 0;
        EmptyText.IsVisible = _shown.Count == 0;
        EmptyText.Text = _all.Count == 0 ? L.T("پوشهٔ قابل پاک‌سازی‌ای در پروژه‌ها پیدا نشد.") : L.T("هیچ پروژه‌ای این‌قدر قدیمی نیست؛ بازهٔ زمانی را کوتاه‌تر کنید.");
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

    void Open_Click(object sender, RoutedEventArgs e) { if (ItemList.SelectedItem is DevItem i) Util.Open(i.Path); }

    async void Delete_Click(object sender, RoutedEventArgs e)
    {
        var picked = _shown.Where(i => i.Checked).ToList();
        if (picked.Count == 0) return;
        string end = Settings.RecycleDeletes
            ? L.T(") به سطل زباله منتقل شود؟")
            : L.T(") برای همیشه حذف شود؟\n\nاین پوشه‌ها با نصب دوبارهٔ وابستگی‌ها یا build دوباره ساخته می‌شوند، ولی به سطل زباله نمی‌روند.");
        if (!await Dialogs.Ask(picked.Count + L.T(" پوشه (") + Util.Size(picked.Sum(i => i.Size)) + end)) return;

        DeleteBtn.IsEnabled = false;
        long freed = 0; int failed = 0;
        foreach (var i in picked)
        {
            StatusText.Text = L.T("حذف: ") + i.Path;
            if (await Task.Run(() => DevScanner.Delete(i.Path))) { freed += i.Size; _all.Remove(i); OpLog.Add("dev", i.Path, i.Size); }
            else failed++;
        }
        ApplyFilter();
        StatusText.Text = Util.Size(freed) + L.T(" آزاد شد") + (failed > 0 ? " · " + failed + L.T(" پوشه کامل حذف نشد") : "");
    }

    // ---------- Docker ----------

    void Log(string line) => Dispatcher.UIThread.Post(() =>
    {
        LogText.Text += line + "\n";
        LogScroll.ScrollToEnd();
    });

    async Task Docker(params string[] args)
    {
        if (_toolBusy) return;
        _toolBusy = true;
        Log("> docker " + string.Join(" ", args));
        await Task.Run(() => Util.Run("docker", args, Log));
        _toolBusy = false;
    }

    async void DockerDf_Click(object sender, RoutedEventArgs e) => await Docker("system", "df");

    async void DockerPrune_Click(object sender, RoutedEventArgs e)
    {
        if (!await Dialogs.Ask(L.T("همهٔ ایمیج‌های بدون کانتینر، کانتینرهای متوقف‌شده و کش build داکر حذف شوند؟\n\nVolumeها (دیتابیس‌ها و دادهٔ کانتینرها) دست نمی‌خورند. ایمیج‌های حذف‌شده در صورت نیاز دوباره دانلود می‌شوند."))) return;
        OpLog.Add("tool", "docker system prune -a -f", 0);
        await Docker("system", "prune", "-a", "-f");
    }
}
