using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using DiskPilot.Core;

namespace DiskPilot.Pages;

public partial class DupesPage : UserControl
{
    List<DupGroup> _groups = new();
    DupeFinder _finder;
    string _customRoot;
    bool _loaded;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    readonly Stopwatch _watch = new();

    public DupesPage()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => ShowProgress();
    }

    public void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        DriveBox.ItemsSource = DashboardPage.ScanRoots();
        DriveBox.SelectedIndex = 0;
    }

    void Drive_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (DriveBox.SelectedItem != null) _customRoot = null;
    }

    async void PickFolder_Click(object sender, RoutedEventArgs e)
    {
        if (await Dialogs.PickFolder(this, L.T("پوشه‌ای که می‌خواهید در آن دنبال فایل تکراری بگردید")) is { } path) UseFolder(path);
    }

    internal void UseFolder(string path)
    {
        DriveBox.SelectedItem = null;
        _customRoot = path;
        StatusText.Text = path;
    }

    async void Scan_Click(object sender, RoutedEventArgs e)
    {
        string root = _customRoot ?? (DriveBox.SelectedItem as DriveCard)?.Root;
        if (_finder != null || root == null) return;
        long minSize = long.Parse((string)((ComboBoxItem)MinBox.SelectedItem)!.Tag!) * 1024 * 1024;
        bool skip = SkipSystem.IsChecked == true;

        var finder = _finder = new DupeFinder();
        ScanBtn.IsEnabled = DeleteBtn.IsEnabled = false;
        CancelBtn.IsVisible = true;
        GroupList.IsVisible = false;
        EmptyText.Text = L.T("در حال جست‌وجو…");
        EmptyText.IsVisible = true;
        TotalText.Text = "";
        _watch.Restart();
        _timer.Start();

        List<DupGroup> groups = null;
        string error = null;
        try { groups = await Task.Run(() => finder.Find(root, minSize, skip)); }
        catch (Exception ex) { error = ex.Message; }

        _timer.Stop();
        _watch.Stop();
        _finder = null;
        ScanBtn.IsEnabled = true;
        CancelBtn.IsVisible = false;

        if (groups == null)
        {
            StatusText.Text = L.T("جست‌وجو لغو شد.");
            EmptyText.Text = L.T("یک درایو یا پوشه انتخاب کنید و جست‌وجو را شروع کنید.");
            if (error != null) await Dialogs.Warn(L.T("جست‌وجو ناموفق بود:\n") + error);
            return;
        }

        foreach (var g in groups)
        {
            Describe(g);
            foreach (var f in g.Files)
                f.PropertyChanged += (_, a) => { if (a.PropertyName == nameof(DupFile.Checked)) UpdateTotal(); };
        }
        _groups = groups;
        GroupList.ItemsSource = groups;
        StatusText.Text = groups.Count + L.T(" گروه تکراری · ") + Util.Size(groups.Sum(g => g.Wasted)) + " · " + _watch.Elapsed.TotalSeconds.ToString("0.0") + L.T(" ثانیه");
        if (groups.Count == 0) EmptyText.Text = L.T("فایل تکراری‌ای پیدا نشد.");
        EmptyText.IsVisible = groups.Count == 0;
        GroupList.IsVisible = groups.Count > 0;
        UpdateTotal();
    }

    static void Describe(DupGroup g)
    {
        g.Title = g.Files.Count + L.T(" فایل یکسان × ") + Util.Size(g.Size);
        g.WastedText = L.T("قابل آزادسازی: ") + Util.Size(g.Wasted);
    }

    void Cancel_Click(object sender, RoutedEventArgs e) => _finder?.Stop();

    void ShowProgress()
    {
        if (_finder is not { } f) return;
        StatusText.Text = f.Stage switch
        {
            2 => L.T("مقایسهٔ سریع: ") + f.Done.ToString("N0") + " / " + f.Total.ToString("N0"),
            3 => L.T("مقایسهٔ کامل محتوا: ") + Util.Size(f.Done) + " / " + Util.Size(f.Total),
            _ => L.T("فهرست کردن فایل‌ها: ") + f.FilesSeen.ToString("N0"),
        };
    }

    void AutoSelect_Click(object sender, RoutedEventArgs e)
    {
        // files are ordered oldest first: keep the original, mark the later copies
        foreach (var g in _groups)
            for (int i = 0; i < g.Files.Count; i++) g.Files[i].Checked = i > 0;
    }

    void SelectNone_Click(object sender, RoutedEventArgs e)
    {
        foreach (var f in _groups.SelectMany(g => g.Files)) f.Checked = false;
    }

    void UpdateTotal()
    {
        long selected = _groups.Sum(g => g.Files.Where(f => f.Checked).Sum(f => f.Size));
        TotalText.Text = selected > 0 ? Util.Size(selected) + L.T(" انتخاب شده") : "";
        DeleteBtn.IsEnabled = selected > 0 && _finder == null;
    }

    void Reveal_Click(object sender, RoutedEventArgs e)
    {
        if (((StyledElement)sender).DataContext is DupFile f) Util.Reveal(f.Path);
    }

    async void Delete_Click(object sender, RoutedEventArgs e)
    {
        // never remove every copy: if a whole group is ticked, the oldest file is kept
        int rescued = 0;
        foreach (var g in _groups.Where(g => g.Files.All(f => f.Checked)))
        {
            g.Files[0].Checked = false;
            rescued++;
        }
        var picked = _groups.SelectMany(g => g.Files).Where(f => f.Checked).ToList();
        if (picked.Count == 0) return;

        string msg = picked.Count + L.T(" فایل (") + Util.Size(picked.Sum(f => f.Size)) + L.T(") به سطل زباله منتقل شود؟");
        if (rescued > 0) msg += L.T("\n\nدر ") + rescued + L.T(" گروه همهٔ نسخه‌ها انتخاب شده بود؛ قدیمی‌ترین نسخه نگه داشته می‌شود.");
        if (!await Dialogs.Ask(msg)) return;

        DeleteBtn.IsEnabled = false;
        var (moved, failed) = await Task.Run(() => MoveToTrash(_groups));
        long freed = moved.Sum(f => f.Size);
        OpLog.Add("dupes", string.Join(" | ", moved.Select(f => f.Path).Take(20)), freed);
        foreach (var g in _groups) g.Files = g.Files.Except(moved).ToList();
        _groups = _groups.Where(g => g.Files.Count > 1).ToList();
        foreach (var g in _groups) Describe(g);
        GroupList.ItemsSource = _groups;
        StatusText.Text = Util.Size(freed) + L.T(" به سطل زباله رفت") + (failed > 0 ? " · " + failed + L.T(" فایل حذف نشد") : "");
        UpdateTotal();
    }

    /// <summary>
    /// Trashes the ticked copies. Files may have changed since they were compared, so a copy only goes
    /// when it and at least one copy that stays are still exactly as they were.
    /// </summary>
    internal static (List<DupFile> Moved, int Failed) MoveToTrash(List<DupGroup> groups)
    {
        var moved = new List<DupFile>();
        int failed = 0;
        foreach (var g in groups)
        {
            var picked = g.Files.Where(f => f.Checked).ToList();
            if (picked.Count == 0) continue;
            if (!g.Files.Any(f => !f.Checked && f.Unchanged())) { failed += picked.Count; continue; }
            foreach (var f in picked)
            {
                if (!f.Unchanged()) { failed++; continue; }
                try { Trash.Put(f.Path); moved.Add(f); } catch { failed++; }
            }
        }
        return (moved, failed);
    }
}
