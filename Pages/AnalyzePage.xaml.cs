using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DiskPilot.Core;

namespace DiskPilot.Pages;

public sealed class NodeRow
{
    public DirNode Node;
    public string Path;
    public long DeltaValue;
    public string Icon { get; set; }
    public Brush IconBrush { get; set; }
    public string Name { get; set; }
    public string Detail { get; set; }
    public double Percent { get; set; }
    public string SizeText { get; set; }
    public string RecentText { get; set; }
    public Brush RecentBrush { get; set; } = Brushes2.Warn;
}

public sealed class FileRow
{
    public string Path;
    public string Name { get; set; }
    public string Folder { get; set; }
    public string SizeText { get; set; }
    public string DateText { get; set; }
    public Brush DateBrush { get; set; }
}

public partial class AnalyzePage : UserControl
{
    DirNode _root, _current;
    FastScanner _scanner;
    List<FileHit> _bigFiles = new List<FileHit>();
    readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
    readonly Stopwatch _watch = new Stopwatch();
    bool _ready;
    // right-to-left marks keep "number · number" runs from being reordered inside Persian text
    static string Sep => L.Rtl ? " ‏·‏ " : " · ";

    public AnalyzePage()
    {
        InitializeComponent();
        Map.NodeClicked += node => { _current = node; Render(); };
        _timer.Tick += (_, __) => ShowProgress();
        Loaded += (_, __) =>
        {
            if (DriveBox.ItemsSource != null) return;
            var drives = DashboardPage.LoadDrives();
            DriveBox.ItemsSource = drives;
            DriveBox.SelectedItem = drives.FirstOrDefault(d => d.Root.Equals(DashboardPage.SystemRoot, StringComparison.OrdinalIgnoreCase)) ?? drives.FirstOrDefault();
            _ready = true;
        };
    }

    public void StartScan(string root)
    {
        var drives = DriveBox.ItemsSource as List<DriveCard> ?? DashboardPage.LoadDrives();
        DriveBox.ItemsSource = drives;
        DriveBox.SelectedItem = drives.FirstOrDefault(d => d.Root.Equals(root, StringComparison.OrdinalIgnoreCase));
        _ready = true;
        Scan_Click(null, null);
    }

    async void Scan_Click(object sender, RoutedEventArgs e)
    {
        if (_scanner != null || !(DriveBox.SelectedItem is DriveCard drive)) return;

        int days = int.Parse((string)((ComboBoxItem)DaysBox.SelectedItem).Tag);
        var scanner = _scanner = new FastScanner { RecentDays = days };
        ScanBtn.IsEnabled = false;
        CancelBtn.Visibility = Visibility.Visible;
        EmptyText.Text = L.T("در حال اسکن ") + drive.Root + " …";
        EmptyText.Visibility = Visibility.Visible;
        FolderList.Visibility = FileList.Visibility = Map.Visibility = Visibility.Collapsed;

        _watch.Restart();
        _timer.Start();
        DirNode root = null;
        try { root = await Task.Run(() => scanner.Scan(drive.Root)); }
        catch (Exception ex) { Util.Warn(L.T("اسکن ناموفق بود:\n") + ex.Message); }
        _timer.Stop();
        _watch.Stop();
        _scanner = null;
        ScanBtn.IsEnabled = true;
        CancelBtn.Visibility = Visibility.Collapsed;

        if (root == null || scanner.Cancel)
        {
            StatusText.Text = L.T("اسکن لغو شد.");
            EmptyText.Text = L.T("یک درایو انتخاب کنید و «شروع اسکن» را بزنید.");
            return;
        }

        _root = _current = root;
        _bigFiles = scanner.BigFiles.OrderByDescending(f => f.Size).ToList();

        // earlier scans of this drive become the comparison baselines; then this scan is remembered too
        var snaps = Snapshots.List(drive.Root);
        try { Snapshots.Save(root); } catch { }
        _fillingBase = true;
        BaseBox.ItemsSource = snaps;
        BaseBox.SelectedIndex = snaps.Count > 0 ? 0 : -1;
        _fillingBase = false;
        LoadBase();
        StatusText.Text = scanner.FilesSeen.ToString("N0") + L.T(" فایل") + Sep + scanner.DirsSeen.ToString("N0") + L.T(" پوشه") + Sep
                        + Util.Size(root.Size) + Sep + _watch.Elapsed.TotalSeconds.ToString("0.0") + L.T(" ثانیه");
        EmptyText.Visibility = Visibility.Collapsed;
        Render();
    }

    void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (_scanner != null) _scanner.Cancel = true;
    }

    void ShowProgress()
    {
        var s = _scanner;
        if (s == null) return;
        StatusText.Text = s.FilesSeen.ToString("N0") + L.T(" فایل") + Sep + Util.Size(s.BytesSeen) + Sep + _watch.Elapsed.TotalSeconds.ToString("0") + L.T(" ثانیه");
    }

    void View_Changed(object sender, RoutedEventArgs e)
    {
        if (_ready && _root != null) Render();
    }

    Dictionary<string, long> _base;
    bool _fillingBase;

    void LoadBase()
    {
        _base = null;
        if (BaseBox.SelectedItem is SnapInfo snap)
        {
            try { _base = Snapshots.Load(snap); } catch { }
        }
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
            {
                long old = n.Size - d;
                rows.Add(new NodeRow
                {
                    Node = null, Path = path, Name = path,
                    Icon = d > 0 ? "" : "", IconBrush = d > 0 ? Brushes2.Warn : Brushes2.Good,
                    Detail = L.T("قبلاً: ") + Util.Size(old) + "  ←  " + L.T("الان: ") + Util.Size(n.Size),
                    SizeText = Util.Size(n.Size),
                    RecentText = DeltaText(d), RecentBrush = d > 0 ? Brushes2.Warn : Brushes2.Good,
                    Percent = Math.Abs(d),
                });
            }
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
        bool folders = ViewFolders.IsChecked == true;
        bool changes = ViewChanges.IsChecked == true;
        bool byRecent = SortRecent.IsChecked == true;
        bool byDelta = SortDelta.IsChecked == true && _base != null;
        bool map = ViewMap.IsChecked == true;
        FolderList.Visibility = folders || changes ? Visibility.Visible : Visibility.Collapsed;
        FileList.Visibility = folders || changes || map ? Visibility.Collapsed : Visibility.Visible;
        Map.Visibility = map ? Visibility.Visible : Visibility.Collapsed;
        CrumbPanel.Visibility = folders || map ? Visibility.Visible : Visibility.Hidden;
        EmptyText.Visibility = Visibility.Collapsed;

        if (map)
        {
            Map.Root = _current;
            PathText.Text = _current.FullPath + "   (" + Util.Size(_current.Size) + ")";
            UpBtn.IsEnabled = _current.Parent != null;
            return;
        }

        if (changes)
        {
            var rows = _base == null ? new List<NodeRow>() : BuildChanges();
            FolderList.ItemsSource = rows;
            if (rows.Count == 0)
            {
                FolderList.Visibility = Visibility.Collapsed;
                EmptyText.Text = _base == null
                    ? L.T("هنوز اسکن قبلی‌ای برای مقایسه وجود ندارد. از اسکن بعدی به بعد، تغییرات اینجا نمایش داده می‌شود.")
                    : L.T("نسبت به اسکن انتخاب‌شده تغییر قابل‌توجهی دیده نشد.");
                EmptyText.Visibility = Visibility.Visible;
            }
            return;
        }

        if (folders)
        {
            int childDepth = Depth(_current) + 1;
            var rows = new List<NodeRow>();
            var kids = _current.Children ?? new List<DirNode>();
            foreach (var c in kids)
            {
                rows.Add(new NodeRow
                {
                    Node = c, Path = c.FullPath, Name = c.Name,
                    Icon = c.Denied ? "" : "",
                    IconBrush = c.Denied ? Brushes2.Bad : Brushes2.Accent,
                    Detail = (c.Denied ? L.T("دسترسی محدود · ") : "") + c.Files.ToString("N0") + L.T(" فایل"),
                    SizeText = Util.Size(c.Size),
                    RecentText = c.Recent > 0 ? "+" + Util.Size(c.Recent) : "",
                });
            }
            if (_current.OwnFiles > 0)
            {
                rows.Add(new NodeRow
                {
                    Node = null, Path = _current.FullPath, Name = L.T("[فایل‌های همین پوشه]"),
                    Icon = "", IconBrush = Brushes2.Sub,
                    Detail = _current.OwnFiles.ToString("N0") + L.T(" فایل"),
                    SizeText = Util.Size(_current.OwnSize),
                    RecentText = _current.OwnRecent > 0 ? "+" + Util.Size(_current.OwnRecent) : "",
                });
            }

            if (byDelta)
            {
                // the last column switches from "recent growth" to the change against the baseline scan
                foreach (var r in rows)
                {
                    long? d = r.Node == null ? null : Delta(r.Node, r.Path, childDepth);
                    r.DeltaValue = d ?? 0;
                    r.RecentText = d.HasValue ? DeltaText(d.Value) : "";
                    r.RecentBrush = r.DeltaValue >= 0 ? Brushes2.Warn : Brushes2.Good;
                }
            }

            long Key(NodeRow r) => byDelta ? Math.Abs(r.DeltaValue)
                                 : byRecent ? (r.Node?.Recent ?? _current.OwnRecent) : (r.Node?.Size ?? _current.OwnSize);
            rows = rows.OrderByDescending(Key).ToList();
            long max = rows.Count > 0 ? Math.Max(1, Key(rows[0])) : 1;
            foreach (var r in rows) r.Percent = 100.0 * Key(r) / max;

            FolderList.ItemsSource = rows;
            PathText.Text = _current.FullPath + "   (" + Util.Size(_current.Size) + ")";
            UpBtn.IsEnabled = _current.Parent != null;
        }
        else
        {
            IEnumerable<FileHit> src = _bigFiles;
            if (byRecent) src = src.Where(f => f.Recent);
            FileList.ItemsSource = src.Take(1000).Select(f => new FileRow
            {
                Path = f.Path,
                Name = System.IO.Path.GetFileName(f.Path),
                Folder = System.IO.Path.GetDirectoryName(f.Path),
                SizeText = Util.Size(f.Size),
                DateText = f.Modified == DateTime.MinValue ? "" : f.Modified.ToString("yyyy-MM-dd"),
                DateBrush = f.Recent ? Brushes2.Warn : Brushes2.Sub,
            }).ToList();
        }
    }

    void Folder_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FolderList.SelectedItem is NodeRow r && r.Node != null && r.Node.Children != null)
        {
            _current = r.Node;
            Render();
        }
        else if (FolderList.SelectedItem is NodeRow leaf) Util.OpenInExplorer(leaf.Path);
    }

    void Up_Click(object sender, RoutedEventArgs e)
    {
        if (_current?.Parent == null) return;
        _current = _current.Parent;
        Render();
    }

    void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (FolderList.SelectedItem is NodeRow r) Util.OpenInExplorer(r.Path);
    }

    void CopyFolder_Click(object sender, RoutedEventArgs e)
    {
        if (FolderList.SelectedItem is NodeRow r) Clipboard.SetText(r.Path);
    }

    void OpenFile_Click(object sender, RoutedEventArgs e)
    {
        if (FileList.SelectedItem is FileRow r) Util.OpenInExplorer(r.Path);
    }

    void CopyFile_Click(object sender, RoutedEventArgs e)
    {
        if (FileList.SelectedItem is FileRow r) Clipboard.SetText(r.Path);
    }

    void DeleteFile_Click(object sender, RoutedEventArgs e)
    {
        if (!(FileList.SelectedItem is FileRow r)) return;
        if (!Util.Ask(L.T("این فایل به سطل بازیافت منتقل شود؟\n\n") + r.Path)) return;
        try
        {
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(r.Path,
                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            OpLog.Add("delete", r.Path, _bigFiles.Where(f => f.Path == r.Path).Select(f => f.Size).FirstOrDefault());
            _bigFiles.RemoveAll(f => f.Path == r.Path);
            Render();
        }
        catch (Exception ex) { Util.Warn(L.T("حذف نشد:\n") + ex.Message); }
    }
}
