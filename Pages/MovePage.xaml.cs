using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using DiskPilot.Core;

namespace DiskPilot.Pages;

public partial class MovePage : UserControl
{
    readonly ObservableCollection<MoveItem> _items = new ObservableCollection<MoveItem>();
    bool _loaded, _busy, _logEmpty = true;

    public MovePage()
    {
        InitializeComponent();
        ItemList.ItemsSource = _items;
    }

    public void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;

        var drives = DashboardPage.LoadDrives()
            .Where(d =>
            {
                try
                {
                    var di = new DriveInfo(d.Root);
                    return di.DriveType == DriveType.Fixed && di.DriveFormat == "NTFS"
                        && !d.Root.Equals(DashboardPage.SystemRoot, StringComparison.OrdinalIgnoreCase);
                }
                catch { return false; }
            })
            .OrderByDescending(d => new DriveInfo(d.Root).AvailableFreeSpace).ToList();
        DriveBox.ItemsSource = drives;
        if (drives.Count > 0) DriveBox.SelectedIndex = 0;

        foreach (var it in Relocator.BuildItems()) _items.Add(it);
        RefreshAll();
    }

    void Drive_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (DriveBox.SelectedItem is DriveCard d) TargetBox.Text = Path.Combine(d.Root, "DiskPilotData");
    }

    async void RefreshAll()
    {
        var items = _items.ToList();
        _busy = true;
        foreach (var i in items) i.Busy = true;
        await Task.Run(() => Parallel.ForEach(items, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
        {
            Relocator.Refresh(i);
            i.Busy = false;
        }));
        _busy = false;

        // existing folders first, biggest on top
        var sorted = items.OrderByDescending(i => i.Exists).ThenByDescending(i => i.Size).ToList();
        _items.Clear();
        foreach (var i in sorted) _items.Add(i);
    }

    void Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (!_busy) RefreshAll();
    }

    void Log(string line) => Dispatcher.BeginInvoke(new Action(() =>
    {
        if (_logEmpty) { LogText.Text = ""; _logEmpty = false; }
        LogText.Text += DateTime.Now.ToString("HH:mm:ss") + "   " + line + "\n";
        LogScroll.ScrollToEnd();
    }));

    async void Move_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || !(((FrameworkElement)sender).DataContext is MoveItem it)) return;
        string root = TargetBox.Text.Trim();
        if (root.Length < 3 || !Path.IsPathRooted(root)) { Util.Warn(L.T("مسیر مقصد معتبر نیست.")); return; }

        if (!Util.Ask(string.Format(L.T("«{0}» ({1}) از\n{2}\nبه\n{3}\nمنتقل شود؟\n\nقبل از ادامه، برنامه‌هایی که از این پوشه استفاده می‌کنند را ببندید."),
                it.Title, it.SizeText, it.Source, Path.Combine(root, it.Key))))
            return;

        bool setEnv = EnvCheck.IsChecked == true;
        await RunOp(it, () => Relocator.Move(it, root, setEnv, Log));
    }

    async void Restore_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || !(((FrameworkElement)sender).DataContext is MoveItem it)) return;
        if (!Util.Ask(string.Format(L.T("«{0}» به مسیر اصلی برگردانده شود؟\n{1}"), it.Title, it.Source))) return;
        await RunOp(it, () => Relocator.Restore(it, Log));
    }

    async Task RunOp(MoveItem it, Action op)
    {
        _busy = true;
        it.Busy = true;
        try { await Task.Run(op); }
        catch (Exception ex)
        {
            Log(L.T("خطا: ") + ex.Message.Replace("\n", " "));
            Util.Warn(ex.Message);
        }
        await Task.Run(() => Relocator.Refresh(it));
        it.Busy = false;
        _busy = false;
    }

    void AddCustom_Click(object sender, RoutedEventArgs e)
    {
        using var dlg = new System.Windows.Forms.FolderBrowserDialog { Description = L.T("پوشه‌ای که می‌خواهید به درایو دیگر منتقل شود"), ShowNewFolderButton = false };
        if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;

        string path = dlg.SelectedPath.TrimEnd('\\');
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (path.Length <= 3 || path.StartsWith(windows, StringComparison.OrdinalIgnoreCase)
            || path.Equals(profile, StringComparison.OrdinalIgnoreCase)
            || path.Equals(Path.GetDirectoryName(profile), StringComparison.OrdinalIgnoreCase)
            || path.IndexOf(@"\Program Files", StringComparison.OrdinalIgnoreCase) == 2)
        {
            Util.Warn(L.T("انتقال این پوشه امن نیست (پوشهٔ سیستمی یا ریشهٔ پروفایل)."));
            return;
        }
        if (_items.Any(i => i.Source.TrimEnd('\\').Equals(path, StringComparison.OrdinalIgnoreCase))) return;

        string key = new string(Path.GetFileName(path).Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.' ? c : '_').ToArray());
        var it = new MoveItem { Key = "custom-" + key, Title = Path.GetFileName(path), Desc = L.T("پوشهٔ دلخواه"), Source = path };
        _items.Insert(0, it);
        Task.Run(() => Relocator.Refresh(it));
    }
}
