using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DiskPilot.Core;
using Microsoft.Win32;

namespace DiskPilot.Pages;

public sealed class DriveCard
{
    public string Root { get; set; }
    public string Title { get; set; }
    public string Kind { get; set; }
    public double Percent { get; set; }
    public string PercentText { get; set; }
    public Brush BarBrush { get; set; }
    public string FreeText { get; set; }
    public string TotalText { get; set; }
}

public partial class DashboardPage : UserControl
{
    public DashboardPage()
    {
        InitializeComponent();
    }

    public static List<DriveCard> LoadDrives()
    {
        var list = new List<DriveCard>();
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (!d.IsReady || d.TotalSize <= 0) continue;
                double pct = 100.0 * (d.TotalSize - d.TotalFreeSpace) / d.TotalSize;
                string kind = d.DriveType switch
                {
                    DriveType.Fixed => L.T("دیسک داخلی"),
                    DriveType.Removable => L.T("قابل‌حمل"),
                    DriveType.Network => L.T("شبکه"),
                    DriveType.CDRom => L.T("نوری"),
                    _ => L.T("درایو"),
                };
                list.Add(new DriveCard
                {
                    Root = d.RootDirectory.FullName,
                    Title = d.Name.TrimEnd('\\') + (string.IsNullOrEmpty(d.VolumeLabel) ? "" : "  " + d.VolumeLabel),
                    Kind = kind + " · " + d.DriveFormat,
                    Percent = pct,
                    PercentText = pct.ToString("0") + "%",
                    BarBrush = pct >= 90 ? Brushes2.Bad : pct >= 75 ? Brushes2.Warn : Brushes2.Good,
                    FreeText = L.T("خالی: ") + Util.Size(d.TotalFreeSpace),
                    TotalText = L.T("کل: ") + Util.Size(d.TotalSize),
                });
            }
            catch { }
        }
        return list;
    }

    public static string SystemRoot => Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";

    public void Refresh()
    {
        Drives.ItemsSource = LoadDrives();
        LoadMonitorSettings();

        try
        {
            var sys = new DriveInfo(SystemRoot);
            double pct = 100.0 * (sys.TotalSize - sys.TotalFreeSpace) / sys.TotalSize;
            HeroBar.Value = pct;
            string name = sys.Name.TrimEnd('\\', ':');
            if (pct >= 90)
            {
                HeroTitle.Text = L.T("درایو ") + name + L.T(" تقریباً پر است");
                HeroSub.Text = L.T("فقط ") + Util.Size(sys.TotalFreeSpace) + L.T(" فضای خالی باقی مانده. یک اسکن بگیرید تا فایل‌های زائد پیدا شوند.");
            }
            else
            {
                HeroTitle.Text = L.T("درایو ") + name + " — " + Util.Size(sys.TotalFreeSpace) + L.T(" فضای خالی");
                HeroSub.Text = pct.ToString("0") + L.T("٪ از ") + Util.Size(sys.TotalSize) + L.T(" استفاده شده است.");
            }
        }
        catch { }

        Perf.Memory(out long total, out long avail);
        RamText.Text = Util.Size(total - avail) + " / " + Util.Size(total);
        RamBar.Value = total > 0 ? 100.0 * (total - avail) / total : 0;

        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            CpuText.Text = Convert.ToString(k?.GetValue("ProcessorNameString"))?.Trim();
        }
        catch { }
        CpuSub.Text = Environment.ProcessorCount + L.T(" هستهٔ منطقی");
    }

    // ---------- background monitor card ----------

    bool _monitorUiReady;

    void LoadMonitorSettings()
    {
        _monitorUiReady = false;
        MonitorSwitch.IsChecked = Watch.Enabled;
        AutoStartSwitch.IsChecked = Watch.AutoStart;
        AutoStartSwitch.IsEnabled = Watch.Enabled;
        int gb = Watch.ThresholdGb;
        foreach (ComboBoxItem item in ThresholdBox.Items)
            if ((string)item.Tag == gb.ToString()) ThresholdBox.SelectedItem = item;
        if (ThresholdBox.SelectedItem == null) ThresholdBox.SelectedIndex = 2;
        _monitorUiReady = true;
    }

    void Monitor_Click(object sender, RoutedEventArgs e)
    {
        if (!_monitorUiReady) return;
        bool on = MonitorSwitch.IsChecked == true;
        Watch.Enabled = on;
        if (!on) { Watch.AutoStart = false; AutoStartSwitch.IsChecked = false; }
        AutoStartSwitch.IsEnabled = on;
    }

    void AutoStart_Click(object sender, RoutedEventArgs e)
    {
        if (_monitorUiReady) Watch.AutoStart = AutoStartSwitch.IsChecked == true;
    }

    void Threshold_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_monitorUiReady && ThresholdBox.SelectedItem is ComboBoxItem item) Watch.ThresholdGb = int.Parse((string)item.Tag);
    }

    async void CheckNow_Click(object sender, RoutedEventArgs e)
    {
        CheckBtn.IsEnabled = false;
        MonitorResult.Visibility = Visibility.Visible;
        MonitorResult.Foreground = Brushes2.Sub;
        MonitorResult.Text = L.T("در حال بررسی…");
        var alerts = await Watch.CheckAsync(true);
        if (alerts.Count == 0)
        {
            MonitorResult.Foreground = Brushes2.Good;
            MonitorResult.Text = L.T("همه‌چیز مرتب است؛ هشداری وجود ندارد.");
        }
        else
        {
            MonitorResult.Foreground = Brushes2.Warn;
            MonitorResult.Text = string.Join("\n", alerts.Select(a => "• " + a));
        }
        CheckBtn.IsEnabled = true;
    }

    void Analyze_Click(object sender, RoutedEventArgs e) => MainWindow.Instance.AnalyzeDrive((string)((Button)sender).Tag);
    void AnalyzeSystem_Click(object sender, RoutedEventArgs e) => MainWindow.Instance.AnalyzeDrive(SystemRoot);
    void Clean_Click(object sender, RoutedEventArgs e) => MainWindow.Instance.GoClean(true);
    void Move_Click(object sender, RoutedEventArgs e) => MainWindow.Instance.GoMove();
    void Boost_Click(object sender, RoutedEventArgs e) => MainWindow.Instance.GoBoost();
}
