using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using DiskPilot.Core;

namespace DiskPilot.Pages;

public sealed class NodeRow
{
    public DirNode Node;
    public string Path;
    public long DeltaValue;
    public string Icon { get; set; }
    public IBrush IconBrush { get; set; }
    public string Name { get; set; }
    public string Detail { get; set; }
    public double Percent { get; set; }
    public string SizeText { get; set; }
    public string RecentText { get; set; }
    public IBrush RecentBrush { get; set; } = Brushes2.Warn;
}

public sealed class FileRow
{
    public string Path;
    public string Name { get; set; }
    public string Folder { get; set; }
    public string SizeText { get; set; }
    public string DateText { get; set; }
    public IBrush DateBrush { get; set; }
}

public partial class AnalyzePage : UserControl
{
    DirNode _root, _current;
    FastScanner _scanner;
    List<FileHit> _bigFiles = new();
    Dictionary<string, long> _base;
    string _customRoot;
    bool _loaded, _fillingBase;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    readonly Stopwatch _watch = new();
    // right-to-left marks keep "number · number" runs from being reordered inside Persian text
    static string Sep => L.Rtl ? " \u200F·\u200F " : " · ";

    public AnalyzePage()
    {
        InitializeComponent();
        Map.NodeClicked += node => { _current = node; Render(); };
        _timer.Tick += (_, _) => ShowProgress();
    }

    public void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        var roots = DashboardPage.ScanRoots();
        DriveBox.ItemsSource = roots;
        DriveBox.SelectedItem = roots.FirstOrDefault(d => d.Root == "/") ?? roots[0];
    }

    public void StartScan(string root)
    {
        EnsureLoaded();
        DriveBox.SelectedItem = ((List<DriveCard>)DriveBox.ItemsSource)!.FirstOrDefault(d => d.Root == root);
        if (DriveBox.SelectedItem == null) _customRoot = root;
        Scan_Click(null, null);
    }

    void Drive_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (DriveBox.SelectedItem != null) _customRoot = null;
    }

    async void PickFolder_Click(object sender, RoutedEventArgs e)
    {
        if (await Dialogs.PickFolder(this, L.T("انتخاب پوشه…")) is not { } path) return;
        DriveBox.SelectedItem = null;
        _customRoot = path;
        StatusText.Text = path;
    }

    async void Scan_Click(object sender, RoutedEventArgs e)
    {
        string target = _customRoot ?? (DriveBox.SelectedItem as DriveCard)?.Root;
        if (!ScanBtn.IsEnabled || target == null) return;

        var scanner = _scanner = new FastScanner { RecentDays = int.Parse((string)((ComboBoxItem)DaysBox.SelectedItem)!.Tag!) };
        ScanBtn.IsEnabled = false;
        CancelBtn.IsVisible = true;
        EmptyText.Text = L.T("در حال اسکن ") + target + " …";
        EmptyText.IsVisible = true;
        FolderList.IsVisible = FileList.IsVisible = Map.IsVisible = false;

        _watch.Restart();
        _timer.Start();
        DirNode root = null;
        string error = null;
        try { root = await Task.Run(() => scanner.Scan(target)); }
        catch (Exception ex) { error = ex.Message; }
        _timer.Stop();
        _watch.Stop();
        _scanner = null;
        CancelBtn.IsVisible = false;

        if (root == null || scanner.Cancel)
        {
            ScanBtn.IsEnabled = true;
            StatusText.Text = L.T("اسکن لغو شد.");
            EmptyText.Text = L.T("یک درایو انتخاب کنید و «شروع اسکن» را بزنید.");
            if (error != null) await Dialogs.Warn(L.T("اسکن ناموفق بود:\n") + error);
            return;
        }

        _root = _current = root;
        _bigFiles = scanner.BigFiles.OrderByDescending(f => f.Size).ToList();

        // earlier scans of this folder become the comparison baselines
        var snaps = Snapshots.List(root.FullPath);
        _fillingBase = true;
        BaseBox.ItemsSource = snaps;
        BaseBox.SelectedIndex = snaps.Count > 0 ? 0 : -1;
        _fillingBase = false;
        LoadBase();
        StatusText.Text = scanner.FilesSeen.ToString("N0") + L.T(" فایل") + Sep + scanner.DirsSeen.ToString("N0") + L.T(" پوشه") + Sep
                        + Util.Size(root.Size) + Sep + _watch.Elapsed.TotalSeconds.ToString("0.0") + L.T(" ثانیه");
        Render();

        // remember this scan for the next comparison; a new scan may start once that is done
        try { await Task.Run(() => Snapshots.Save(root)); } catch { }
        ScanBtn.IsEnabled = true;
    }

    void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (_scanner != null) _scanner.Cancel = true;
    }

    void ShowProgress()
    {
        if (_scanner is { } s)
            StatusText.Text = s.FilesSeen.ToString("N0") + L.T(" فایل") + Sep + Util.Size(s.BytesSeen) + Sep + _watch.Elapsed.TotalSeconds.ToString("0") + L.T(" ثانیه");
    }

    void View_Changed(object sender, RoutedEventArgs e)
    {
        // raised for the button that is switched on and again for the one that goes off; only after the second
        // one does exactly one button of the group count as chosen, so neither may be skipped
        if (_root != null && _scanner == null) Render();
    }

    void LoadBase()
    {
        _base = null;
        if (BaseBox.SelectedItem is SnapInfo snap) try { _base = Snapshots.Load(snap); } catch { }
        SortDelta.IsEnabled = _base != null;
        if (_base == null && SortDelta.IsChecked == true) SortSize.IsChecked = true;
    }

    void Base_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_fillingBase || _root == null) return;
        LoadBase();
        Render();
    }

    static int Depth(DirNode n)
    {
        int d = 0;
        while (n.Parent != null) { d++; n = n.Parent; }
        return d;
    }

    /// <summary>Size change of a folder against the baseline scan; null where the baseline has no detail (too deep).</summary>
    long? Delta(DirNode n, string path, int depth)
    {
        if (_base == null || depth > Snapshots.MaxDepth) return null;
        if (_base.TryGetValue(path, out long old)) return n.Size - old;
        // folders below the snapshot's size cut-off were not recorded: only count them once they are big enough to matter
        return n.Size >= Snapshots.MinSize ? n.Size : 0;
    }

    static string DeltaText(long d) => d == 0 ? "" : (d > 0 ? "+" : "−") + Util.Size(Math.Abs(d));

    /// <summary>The folders that changed most since the baseline, attributed to the deepest folder responsible.</summary>
    List<NodeRow> BuildChanges()
    {
        const long threshold = 50L * 1024 * 1024;
        var rows = new List<NodeRow>();

        long Walk(DirNode n, int depth)
        {
            string path = n.FullPath;
            long d = Delta(n, path, depth) ?? 0;
            if (Math.Abs(d) < threshold && depth > 0) return d;

            long biggestChild = 0;
            if (n.Children != null && depth < Snapshots.MaxDepth)
                foreach (var c in n.Children)
                {
                    long cd = Walk(c, depth + 1);
                    if (Math.Sign(cd) == Math.Sign(d) && Math.Abs(cd) > Math.Abs(biggestChild)) biggestChild = cd;
                }

            // skip a parent whose change is almost entirely explained by one child that is already listed
            if (depth > 0 && Math.Abs(biggestChild) < 0.9 * Math.Abs(d))
                rows.Add(new NodeRow
                {
                    Path = path, Name = path, Icon = d > 0 ? "up" : "down", IconBrush = d > 0 ? Brushes2.Warn : Brushes2.Good,
                    Detail = L.T("قبلاً: ") + Util.Size(n.Size - d) + "  ·  " + L.T("الان: ") + Util.Size(n.Size),
                    SizeText = Util.Size(n.Size), RecentText = DeltaText(d), RecentBrush = d > 0 ? Brushes2.Warn : Brushes2.Good, Percent = Math.Abs(d),
                });
            return d;
        }

        Walk(_root, 0);
        rows = rows.OrderByDescending(r => r.Percent).Take(300).ToList();
        double max = rows.Count > 0 ? Math.Max(1, rows[0].Percent) : 1;
        foreach (var r in rows) r.Percent = 100.0 * r.Percent / max;
        return rows;
    }

    void Render()
    {
        bool folders = ViewFolders.IsChecked == true, changes = ViewChanges.IsChecked == true, map = ViewMap.IsChecked == true;
        bool byRecent = SortRecent.IsChecked == true, byDelta = SortDelta.IsChecked == true && _base != null;
        FolderList.IsVisible = folders || changes;
        FileList.IsVisible = !folders && !changes && !map;
        Map.IsVisible = map;
        CrumbPanel.IsVisible = folders || map;
        EmptyText.IsVisible = false;
        PathText.Text = _current.FullPath + "   (" + Util.Size(_current.Size) + ")";
        UpBtn.IsEnabled = _current.Parent != null;

        if (map) { Map.Root = _current; return; }

        if (changes)
        {
            var rows = _base == null ? new List<NodeRow>() : BuildChanges();
            FolderList.ItemsSource = rows;
            if (rows.Count > 0) return;
            FolderList.IsVisible = false;
            EmptyText.Text = _base == null
                ? L.T("هنوز اسکن قبلی‌ای برای مقایسه وجود ندارد. از اسکن بعدی به بعد، تغییرات اینجا نمایش داده می‌شود.")
                : L.T("نسبت به اسکن انتخاب‌شده تغییر قابل‌توجهی دیده نشد.");
            EmptyText.IsVisible = true;
            return;
        }

        if (folders)
        {
            int childDepth = Depth(_current) + 1;
            var rows = (_current.Children ?? new()).Select(c => new NodeRow
            {
                Node = c, Path = c.FullPath, Name = c.Name, Icon = c.Denied ? "lock" : "folder", IconBrush = c.Denied ? Brushes2.Bad : Brushes2.Accent,
                Detail = (c.Denied ? L.T("دسترسی محدود · ") : "") + c.Files.ToString("N0") + L.T(" فایل"),
                SizeText = Util.Size(c.Size), RecentText = c.Recent > 0 ? "+" + Util.Size(c.Recent) : "",
            }).ToList();
            if (_current.OwnFiles > 0)
                rows.Add(new NodeRow
                {
                    Path = _current.FullPath, Name = L.T("[فایل‌های همین پوشه]"), Icon = "file", IconBrush = Brushes2.Sub, Detail = _current.OwnFiles.ToString("N0") + L.T(" فایل"),
                    SizeText = Util.Size(_current.OwnSize), RecentText = _current.OwnRecent > 0 ? "+" + Util.Size(_current.OwnRecent) : "",
                });

            if (byDelta)
                foreach (var r in rows) // the last column switches from "recent growth" to the change against the baseline scan
                {
                    long? d = r.Node == null ? null : Delta(r.Node, r.Path, childDepth);
                    r.DeltaValue = d ?? 0;
                    r.RecentText = d.HasValue ? DeltaText(d.Value) : "";
                    r.RecentBrush = r.DeltaValue >= 0 ? Brushes2.Warn : Brushes2.Good;
                }

            long Key(NodeRow r) => byDelta ? Math.Abs(r.DeltaValue) : byRecent ? r.Node?.Recent ?? _current.OwnRecent : r.Node?.Size ?? _current.OwnSize;
            rows = rows.OrderByDescending(Key).ToList();
            long max = rows.Count > 0 ? Math.Max(1, Key(rows[0])) : 1;
            foreach (var r in rows) r.Percent = 100.0 * Key(r) / max;
            FolderList.ItemsSource = rows;
            return;
        }

        FileList.ItemsSource = _bigFiles.Where(f => !byRecent || f.Recent).Take(1000).Select(f => new FileRow
        {
            Path = f.Path, Name = System.IO.Path.GetFileName(f.Path), Folder = System.IO.Path.GetDirectoryName(f.Path),
            SizeText = Util.Size(f.Size), DateText = f.Modified.ToString("yyyy-MM-dd"), DateBrush = f.Recent ? Brushes2.Warn : Brushes2.Sub,
        }).ToList();
    }

    void Folder_DoubleTapped(object sender, TappedEventArgs e)
    {
        if (FolderList.SelectedItem is not NodeRow r) return;
        if (r.Node?.Children != null) { _current = r.Node; Render(); }
        else Util.Reveal(r.Path);
    }

    void Up_Click(object sender, RoutedEventArgs e)
    {
        if (_current?.Parent == null) return;
        _current = _current.Parent;
        Render();
    }

    void OpenFolder_Click(object sender, RoutedEventArgs e) { if (FolderList.SelectedItem is NodeRow r) Util.Open(r.Path); }
    void OpenFile_Click(object sender, RoutedEventArgs e) { if (FileList.SelectedItem is FileRow r) Util.Reveal(r.Path); }
    async void CopyFolder_Click(object sender, RoutedEventArgs e) { if (FolderList.SelectedItem is NodeRow r) await Dialogs.Copy(this, r.Path); }
    async void CopyFile_Click(object sender, RoutedEventArgs e) { if (FileList.SelectedItem is FileRow r) await Dialogs.Copy(this, r.Path); }

    async void DeleteFile_Click(object sender, RoutedEventArgs e)
    {
        if (FileList.SelectedItem is not FileRow r) return;
        if (!await Dialogs.Ask(L.T("این فایل به سطل زباله منتقل شود؟\n\n") + r.Path)) return;
        try
        {
            await Task.Run(() => Trash.Put(r.Path));
            OpLog.Add("delete", r.Path, _bigFiles.Where(f => f.Path == r.Path).Select(f => f.Size).FirstOrDefault());
            _bigFiles.RemoveAll(f => f.Path == r.Path);
            Render();
        }
        catch (Exception ex) { await Dialogs.Warn(L.T("حذف نشد:\n") + ex.Message); }
    }
}
