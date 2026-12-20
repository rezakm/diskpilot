using Avalonia.Controls;
using Avalonia.Interactivity;
using DiskPilot.Core;

namespace DiskPilot.Pages;

public partial class SettingsPage : UserControl
{
    bool _ready;
    string _releaseUrl;

    public SettingsPage() { InitializeComponent(); }

    /// <summary>Called every time the page is shown, so the log is always current.</summary>
    public void Refresh()
    {
        _ready = false;
        DarkBtn.IsChecked = !AppTheme.Light;
        LightBtn.IsChecked = AppTheme.Light;
        RecycleSwitch.IsChecked = Settings.RecycleDeletes;
        VersionText.Text = L.T("نسخهٔ نصب‌شده: ") + Contact.Version;
        _ready = true;
        LoadLog();
    }

    static string KindLabel(string kind) => kind switch
    {
        "clean" => L.T("پاک‌سازی"), "auto" => L.T("پاک‌سازی خودکار"), "dupes" => L.T("فایل تکراری"), "dev" => L.T("پوشهٔ پروژه"),
        "move" => L.T("انتقال"), "restore" => L.T("بازگردانی"), "delete" => L.T("حذف فایل"), "uninstall" => L.T("حذف نصب"), "tool" => L.T("ابزار"), _ => kind,
    };

    void LoadLog()
    {
        var entries = OpLog.Read(500);
        foreach (var e in entries) e.KindText = KindLabel(e.Kind);
        LogList.ItemsSource = entries;
        LogList.IsVisible = entries.Count > 0;
        EmptyText.IsVisible = entries.Count == 0;
    }

    void Theme_Changed(object sender, RoutedEventArgs e)
    {
        bool light = sender == LightBtn; // the other button may still count as checked at this moment
        if (!_ready || sender is not RadioButton { IsChecked: true } || light == AppTheme.Light) return;
        AppTheme.Set(light);
        MainWindow.Instance.Rebuild("settings"); // rows already on screen keep their old colours, so start fresh
    }

    void Recycle_Changed(object sender, RoutedEventArgs e) { if (_ready) Settings.RecycleDeletes = RecycleSwitch.IsChecked == true; }

    async void Update_Click(object sender, RoutedEventArgs e)
    {
        if (_releaseUrl != null) { Util.Open(_releaseUrl); return; }

        UpdateBtn.IsEnabled = false;
        UpdateText.Foreground = Brushes2.Sub;
        UpdateText.Text = L.T("در حال بررسی…");
        var info = await Updates.Check();
        UpdateBtn.IsEnabled = true;

        UpdateText.Foreground = info.Failed ? Brushes2.Warn : Brushes2.Good;
        if (info.Failed) UpdateText.Text = L.T("بررسی انجام نشد. اتصال اینترنت را بررسی کنید.");
        else if (info.Newer)
        {
            UpdateText.Text = L.T("نسخهٔ جدید موجود است: ") + info.Latest;
            _releaseUrl = info.Url;
            UpdateBtn.Content = L.T("باز کردن صفحهٔ دانلود");
        }
        else UpdateText.Text = L.T("شما آخرین نسخه را دارید.");
    }

    void OpenLog_Click(object sender, RoutedEventArgs e) { if (File.Exists(OpLog.LogFile)) Util.Open(OpLog.LogFile); }

    async void ClearLog_Click(object sender, RoutedEventArgs e)
    {
        if (!await Dialogs.Ask(L.T("همهٔ سوابق گزارش عملیات پاک شود؟"))) return;
        OpLog.Clear();
        LoadLog();
    }
}
