using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using DiskPilot.Core;

namespace DiskPilot.Pages;

public partial class MovePage : UserControl
{
    static readonly HashSet<string> Suitable = new() { "ext2", "ext3", "ext4", "btrfs", "xfs", "f2fs", "zfs", "bcachefs", "jfs" };
    readonly ObservableCollection<MoveItem> _items = new();
    bool _loaded, _busy, _logEmpty = true;

    public MovePage()
    {
        InitializeComponent();
        ItemList.ItemsSource = _items;
    }

    public async void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;

        ulong home = Native.DeviceOf(Dirs.Home);
        var drives = DashboardPage.LoadDrives().Where(d => Suitable.Contains(d.FileSystem) && Native.DeviceOf(d.Root) != home).OrderByDescending(d => d.Available).ToList();
        DriveBox.ItemsSource = drives;
        if (drives.Count > 0) DriveBox.SelectedIndex = 0;
        NoDriveText.IsVisible = drives.Count == 0;

        foreach (var it in Relocator.BuildItems()) _items.Add(it);
        await RefreshAll();
    }

    void Drive_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (DriveBox.SelectedItem is DriveCard d) TargetBox.Text = Path.Combine(d.Root, "DiskPilotData");
    }

    async void PickTarget_Click(object sender, RoutedEventArgs e)
    {
        if (await Dialogs.PickFolder(this, L.T("انتخاب پوشه…")) is { } path) TargetBox.Text = path;
    }

    async Task RefreshAll()
    {
        if (_busy) return;
        _busy = true;
        var items = _items.ToList();
        foreach (var i in items) i.Busy = true;
        await Task.Run(() => Parallel.ForEach(items, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
        {
            Relocator.Refresh(i);
            i.Busy = false;
        }));
        _busy = false;

        // existing folders first, biggest on top
        _items.Clear();
        foreach (var i in items.OrderByDescending(i => i.Exists).ThenByDescending(i => i.Size)) _items.Add(i);
    }

    async void Refresh_Click(object sender, RoutedEventArgs e) => await RefreshAll();

    void Log(string line) => Dispatcher.UIThread.Post(() =>
    {
        if (_logEmpty) { LogText.Text = ""; _logEmpty = false; }
        LogText.Text += DateTime.Now.ToString("HH:mm:ss") + "   " + line + "\n";
        LogScroll.ScrollToEnd();
    });

    async void Move_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || ((StyledElement)sender).DataContext is not MoveItem it) return;
        string root = (TargetBox.Text ?? "").Trim();
        if (root.Length < 2 || !root.StartsWith('/')) { await Dialogs.Warn(L.T("مسیر مقصد معتبر نیست.")); return; }
        root = Path.GetFullPath(root);
        if (!await Dialogs.Ask(string.Format(L.T("«{0}» ({1}) از\n{2}\nبه\n{3}\nمنتقل شود؟\n\nقبل از ادامه، برنامه‌هایی که از این پوشه استفاده می‌کنند را ببندید."), it.Title, it.SizeText, it.Source, Path.Combine(root, it.Key)))) return;
        await RunOp(it, () => Relocator.Move(it, root, Log));
    }

    async void Restore_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || ((StyledElement)sender).DataContext is not MoveItem it) return;
        if (!await Dialogs.Ask(string.Format(L.T("«{0}» به مسیر اصلی برگردانده شود؟\n{1}"), it.Title, it.Source))) return;
        await RunOp(it, () => Relocator.Restore(it, Log));
    }

    async Task RunOp(MoveItem it, Action op)
    {
        _busy = true;
        it.Busy = true;
        string error = null;
        try { await Task.Run(op); }
        catch (Exception ex) { error = ex.Message; }
        await Task.Run(() => Relocator.Refresh(it));
        it.Busy = false;
        _busy = false;
        if (error == null) return;
        Log(L.T("خطا: ") + error.Replace("\n", " "));
        await Dialogs.Warn(error);
    }

    async void AddCustom_Click(object sender, RoutedEventArgs e)
    {
        if (await Dialogs.PickFolder(this, L.T("پوشه‌ای که می‌خواهید به درایو دیگر منتقل شود")) is not { } path) return;
        if (Relocator.IsProtected(path)) { await Dialogs.Warn(L.T("انتقال این پوشه امن نیست. فقط پوشه‌های داخل خانهٔ خودتان را می‌توان منتقل کرد، به‌جز پوشه‌های اصلی تنظیمات.")); return; }
        if (_items.Any(i => i.Source == path)) return;
        string key = new(Path.GetFileName(path).Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '_').ToArray());
        var it = new MoveItem { Key = "custom-" + key, Title = Path.GetFileName(path), Desc = L.T("پوشهٔ دلخواه"), Source = path };
        _items.Insert(0, it);
        await Task.Run(() => Relocator.Refresh(it));
    }
}
