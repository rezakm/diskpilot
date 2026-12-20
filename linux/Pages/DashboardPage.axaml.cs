using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using DiskPilot.Core;

namespace DiskPilot.Pages;

public sealed class DriveCard
{
    public string Root { get; set; }
    public string Title { get; set; }
    public string Kind { get; set; }
    public string FileSystem;
    public double Percent { get; set; }
    public string PercentText { get; set; }
    public IBrush BarBrush { get; set; }
    public string FreeText { get; set; }
    public string TotalText { get; set; }
    public long Available;
    public override string ToString() => Title;
}

public partial class DashboardPage : UserControl
{
    bool _ready;

    public DashboardPage() { InitializeComponent(); }

    public static List<DriveCard> LoadDrives() => Mounts.Volumes().Select(v =>
    {
        double used = 100.0 * (v.Total - v.Free) / v.Total;
        return new DriveCard
        {
            Root = v.Root, FileSystem = v.FileSystem, Available = v.Available,
            Title = v.Root + (v.Label.Length > 0 ? "  " + v.Label : ""),
            Kind = (v.Network ? L.T("شبکه") : v.Removable ? L.T("قابل‌حمل") : L.T("دیسک داخلی")) + " · " + v.FileSystem,
            Percent = used, PercentText = used.ToString("0") + "%",
            BarBrush = used >= 90 ? Brushes2.Bad : used >= 75 ? Brushes2.Warn : Brushes2.Good,
            FreeText = L.T("خالی: ") + Util.Size(v.Available), TotalText = L.T("کل: ") + Util.Size(v.Total),
        };
    }).ToList();

    /// <summary>Places offered for a scan: the home folder first, then every drive.</summary>
    public static List<DriveCard> ScanRoots()
    {
        var list = LoadDrives();
        list.Insert(0, new DriveCard { Root = Dirs.Home, Title = L.T("پوشهٔ خانگی") });
        return list;
    }

    public void Refresh()
    {
        var drives = LoadDrives();
        Drives.ItemsSource = drives;
        LoadMonitorSettings();

        if (drives.FirstOrDefault(d => d.Root == "/") is { } sys)
        {
            HeroBar.Value = sys.Percent;
            bool full = sys.Percent >= 90;
            HeroTitle.Text = full ? L.T("درایو سیستم تقریباً پر است") : L.T("درایو سیستم — ") + Util.Size(sys.Available) + L.T(" فضای خالی");
            HeroSub.Text = full
                ? L.T("فقط ") + Util.Size(sys.Available) + L.T(" فضای خالی باقی مانده. یک اسکن بگیرید تا فایل‌های زائد پیدا شوند.")
                : sys.Percent.ToString("0") + L.T("٪ از ") + Util.Size(Mounts.Volumes().First(v => v.Root == "/").Total) + L.T(" استفاده شده است.");
        }

        Perf.Memory(out long total, out long avail);
        RamText.Text = Util.Size(total - avail) + " / " + Util.Size(total);
        RamBar.Value = total > 0 ? 100.0 * (total - avail) / total : 0;
        CpuText.Text = Perf.Processor();
        CpuSub.Text = Environment.ProcessorCount + L.T(" هستهٔ منطقی");
    }

    // ---------- background monitor card ----------

    void LoadMonitorSettings()
    {
        _ready = false;
        MonitorSwitch.IsChecked = Watch.Enabled;
        AutoStartSwitch.IsChecked = Startup.SelfEnabled;
        AutoStartSwitch.IsEnabled = Watch.Enabled;
        string gb = Watch.ThresholdGb.ToString();
        ThresholdBox.SelectedItem = ThresholdBox.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == gb) ?? ThresholdBox.Items[2];
        _ready = true;
    }

    void Monitor_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        bool on = MonitorSwitch.IsChecked == true;
        Watch.Enabled = on;
        if (!on) AutoStartSwitch.IsChecked = false;
        AutoStartSwitch.IsEnabled = on;
    }

    void AutoStart_Changed(object sender, RoutedEventArgs e)
    {
        if (_ready) Startup.SelfEnabled = AutoStartSwitch.IsChecked == true;
    }

    void Threshold_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_ready && ThresholdBox.SelectedItem is ComboBoxItem item) Watch.ThresholdGb = int.Parse((string)item.Tag);
    }

    async void CheckNow_Click(object sender, RoutedEventArgs e)
    {
        CheckBtn.IsEnabled = false;
        MonitorResult.IsVisible = true;
        MonitorResult.Foreground = Brushes2.Sub;
        MonitorResult.Text = L.T("در حال بررسی…");
        var alerts = await Watch.CheckAsync(true);
        MonitorResult.Foreground = alerts.Count == 0 ? Brushes2.Good : Brushes2.Warn;
        MonitorResult.Text = alerts.Count == 0 ? L.T("همه‌چیز مرتب است؛ هشداری وجود ندارد.") : string.Join("\n", alerts.Select(a => "• " + a));
        CheckBtn.IsEnabled = true;
    }

    void Analyze_Click(object sender, RoutedEventArgs e) => MainWindow.Instance.AnalyzeDrive((string)((Button)sender).Tag);
    void AnalyzeSystem_Click(object sender, RoutedEventArgs e) => MainWindow.Instance.AnalyzeDrive("/");
    void Clean_Click(object sender, RoutedEventArgs e) => MainWindow.Instance.GoClean();
    void Move_Click(object sender, RoutedEventArgs e) => MainWindow.Instance.Go("move");
    void Boost_Click(object sender, RoutedEventArgs e) => MainWindow.Instance.Go("gauge");
}
