using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using DiskPilot.Core;

namespace DiskPilot.Pages;

public partial class SettingsPage : UserControl
{
    bool _ready;
    string _releaseUrl;

    public SettingsPage()
    {
        InitializeComponent();
    }

    /// <summary>Called every time the page is shown, so the log is always current.</summary>
    public void Refresh()
    {
        _ready = false;
        DarkBtn.IsChecked = !Theme.Light;
        LightBtn.IsChecked = Theme.Light;
        RecycleSwitch.IsChecked = Settings.RecycleDeletes;
        VersionText.Text = L.T("نسخهٔ نصب‌شده: ") + Contact.Version;
        _ready = true;
        LoadLog();
    }

    static string KindLabel(string kind)
    {
        switch (kind)
        {
            case "clean": return L.T("پاک‌سازی");
            case "auto": return L.T("پاک‌سازی خودکار");
            case "dupes": return L.T("فایل تکراری");
            case "dev": return L.T("پوشهٔ پروژه");
            case "move": return L.T("انتقال");
            case "restore": return L.T("بازگردانی");
            case "delete": return L.T("حذف فایل");
            case "uninstall": return L.T("حذف نصب");
            case "tool": return L.T("ابزار");
            default: return kind;
        }
    }

    void LoadLog()
    {
        var entries = OpLog.Read(500);
        foreach (var e in entries) e.KindText = KindLabel(e.Kind);
        LogList.ItemsSource = entries;
        LogList.Visibility = entries.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Visibility = entries.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    void Theme_Click(object sender, RoutedEventArgs e)
    {
        bool light = LightBtn.IsChecked == true;
        if (!_ready || light == Theme.Light) return;
        Theme.Set(light);
        MainWindow.Instance.Rebuild("settings"); // rows already on screen keep their old colours, so start fresh
    }

    void Recycle_Changed(object sender, RoutedEventArgs e)
    {
        if (_ready) Settings.RecycleDeletes = RecycleSwitch.IsChecked == true;
    }

    async void Update_Click(object sender, RoutedEventArgs e)
    {
        if (_releaseUrl != null)
        {
            try { Process.Start(new ProcessStartInfo(_releaseUrl) { UseShellExecute = true }); } catch { }
            return;
        }

        UpdateBtn.IsEnabled = false;
        UpdateText.Foreground = Brushes2.Sub;
        UpdateText.Text = L.T("در حال بررسی…");
        var info = await Task.Run(Updates.Check);
        UpdateBtn.IsEnabled = true;

        if (!info.Configured)
            UpdateText.Text = L.T("بررسی نسخه هنوز پیکربندی نشده است؛ برنامه هنوز صفحهٔ انتشار ندارد.");
        else if (info.Failed)
        {
            UpdateText.Foreground = Brushes2.Warn;
            UpdateText.Text = L.T("بررسی انجام نشد. اتصال اینترنت را بررسی کنید.");
        }
        else if (info.Newer)
        {
            UpdateText.Foreground = Brushes2.Good;
            UpdateText.Text = L.T("نسخهٔ جدید موجود است: ") + info.Latest;
            if (!string.IsNullOrEmpty(info.Url))
            {
                _releaseUrl = info.Url;
                UpdateBtn.Content = L.T("باز کردن صفحهٔ دانلود");
            }
        }
        else
        {
            UpdateText.Foreground = Brushes2.Good;
            UpdateText.Text = L.T("شما آخرین نسخه را دارید.");
        }
    }

    void OpenLog_Click(object sender, RoutedEventArgs e)
    {
        if (File.Exists(OpLog.LogFile)) Util.OpenInExplorer(OpLog.LogFile);
    }

    void ClearLog_Click(object sender, RoutedEventArgs e)
    {
        if (!Util.Ask(L.T("همهٔ سوابق گزارش عملیات پاک شود؟"))) return;
        OpLog.Clear();
        LoadLog();
    }
}
