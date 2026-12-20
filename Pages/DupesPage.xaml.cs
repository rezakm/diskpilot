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

public partial class DupesPage : UserControl
{
    List<DupGroup> _groups = new List<DupGroup>();
    DupeFinder _finder;
    string _customRoot;
    bool _loaded;
    readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
    readonly Stopwatch _watch = new Stopwatch();

    public DupesPage()
    {
        InitializeComponent();
        _timer.Tick += (_, __) => ShowProgress();
    }

    public void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        var drives = DashboardPage.LoadDrives();
        DriveBox.ItemsSource = drives;
        DriveBox.SelectedItem = drives.FirstOrDefault(d => d.Root.Equals(DashboardPage.SystemRoot, StringComparison.OrdinalIgnoreCase)) ?? drives.FirstOrDefault();
    }

    void Drive_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (DriveBox.SelectedItem != null) _customRoot = null;
    }

    void PickFolder_Click(object sender, RoutedEventArgs e)
    {
        using var dlg = new System.Windows.Forms.FolderBrowserDialog { Description = L.T("پوشه‌ای که می‌خواهید در آن دنبال فایل تکراری بگردید"), ShowNewFolderButton = false };
        if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        DriveBox.SelectedItem = null;
        _customRoot = dlg.SelectedPath;
        StatusText.Text = _customRoot;
    }

    async void Scan_Click(object sender, RoutedEventArgs e)
    {
        if (_finder != null) return;
        string root = _customRoot ?? (DriveBox.SelectedItem as DriveCard)?.Root;
        if (root == null) return;
        long minSize = long.Parse((string)((ComboBoxItem)MinBox.SelectedItem).Tag) * 1024 * 1024;
        bool skip = SkipSystem.IsChecked == true;

        var finder = _finder = new DupeFinder();
        ScanBtn.IsEnabled = false;
        DeleteBtn.IsEnabled = false;
        CancelBtn.Visibility = Visibility.Visible;
        GroupList.Visibility = Visibility.Collapsed;
        EmptyText.Text = L.T("در حال جست‌وجو…");
        EmptyText.Visibility = Visibility.Visible;
        TotalText.Text = "";
        _watch.Restart();
        _timer.Start();

        List<DupGroup> groups = null;
        try { groups = await Task.Run(() => finder.Find(root, minSize, skip)); }
        catch (Exception ex) { Util.Warn(L.T("جست‌وجو ناموفق بود:\n") + ex.Message); }

        _timer.Stop();
        _watch.Stop();
        _finder = null;
        ScanBtn.IsEnabled = true;
        CancelBtn.Visibility = Visibility.Collapsed;

        if (groups == null)
        {
            StatusText.Text = L.T("جست‌وجو لغو شد.");
            EmptyText.Text = L.T("یک درایو یا پوشه انتخاب کنید و جست‌وجو را شروع کنید.");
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

        long wasted = groups.Sum(g => g.Wasted);
        StatusText.Text = groups.Count + L.T(" گروه تکراری · ") + Util.Size(wasted) + " · " + _watch.Elapsed.TotalSeconds.ToString("0.0") + L.T(" ثانیه");
        if (groups.Count == 0)
        {
            EmptyText.Text = L.T("فایل تکراری‌ای پیدا نشد.");
            return;
        }
        EmptyText.Visibility = Visibility.Collapsed;
        GroupList.Visibility = Visibility.Visible;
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
        var f = _finder;
        if (f == null) return;
        switch (f.Stage)
        {
            case 1: StatusText.Text = L.T("فهرست کردن فایل‌ها: ") + f.FilesSeen.ToString("N0"); break;
            case 2: StatusText.Text = L.T("مقایسهٔ سریع: ") + f.Done.ToString("N0") + " / " + f.Total.ToString("N0"); break;
            case 3: StatusText.Text = L.T("مقایسهٔ کامل محتوا: ") + Util.Size(f.Done) + " / " + Util.Size(f.Total); break;
        }
    }

    void AutoSelect_Click(object sender, RoutedEventArgs e)
    {
        // files are ordered oldest first: keep the original, mark the later copies
        foreach (var g in _groups)
            for (int i = 0; i < g.Files.Count; i++) g.Files[i].Checked = i > 0;
    }

    void SelectNone_Click(object sender, RoutedEventArgs e)
    {
        foreach (var g in _groups)
            foreach (var f in g.Files) f.Checked = false;
    }

    void UpdateTotal()
    {
        long selected = _groups.Sum(g => g.Files.Where(f => f.Checked).Sum(f => f.Size));
        TotalText.Text = selected > 0 ? Util.Size(selected) + L.T(" انتخاب شده") : "";
        DeleteBtn.IsEnabled = selected > 0 && _finder == null;
    }

    void Reveal_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is DupFile f) Util.OpenInExplorer(f.Path);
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

        string msg = picked.Count + L.T(" فایل (") + Util.Size(picked.Sum(f => f.Size)) + L.T(") به سطل بازیافت منتقل شود؟");
        if (rescued > 0) msg += L.T("\n\nدر ") + rescued + L.T(" گروه همهٔ نسخه‌ها انتخاب شده بود؛ قدیمی‌ترین نسخه نگه داشته می‌شود.");
        if (!Util.Ask(msg)) return;

        DeleteBtn.IsEnabled = false;
        int failed = 0;
        long freed = 0;
        await Task.Run(() =>
        {
            foreach (var f in picked)
            {
                try
                {
                    Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(f.Path,
                        Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                        Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                    freed += f.Size;
                    f.Path = null;
                }
                catch { failed++; }
            }
        });

        OpLog.Add("dupes", string.Join(" | ", picked.Where(f => f.Path == null).Select(f => f.Folder + "\\" + f.Name).Take(20)), freed);
        foreach (var g in _groups) g.Files = g.Files.Where(f => f.Path != null).ToList();
        _groups = _groups.Where(g => g.Files.Count > 1).ToList();
        foreach (var g in _groups) Describe(g);
        GroupList.ItemsSource = _groups;
        StatusText.Text = Util.Size(freed) + L.T(" آزاد شد") + (failed > 0 ? " · " + failed + L.T(" فایل حذف نشد") : "");
        UpdateTotal();
    }
}
