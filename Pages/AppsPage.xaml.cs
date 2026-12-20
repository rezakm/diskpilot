using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using DiskPilot.Core;

namespace DiskPilot.Pages;

public partial class AppsPage : UserControl
{
    List<AppEntry> _apps = new List<AppEntry>();
    bool _loaded, _busy;

    public AppsPage()
    {
        InitializeComponent();
    }

    public void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        Reload();
    }

    async void Reload()
    {
        if (_busy) return;
        _busy = true;
        StatusText.Text = L.T("در حال خواندن فهرست برنامه‌ها…");
        var apps = await Task.Run(() =>
        {
            var list = Apps.Load();
            Apps.MeasureFolders(list);
            return list.OrderByDescending(a => a.Size).ThenBy(a => a.Name).ToList();
        });
        _apps = apps;
        _busy = false;
        Show();
    }

    void Show()
    {
        string q = SearchBox.Text.Trim();
        var shown = q.Length == 0
            ? _apps
            : _apps.Where(a => a.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                            || (a.Detail ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        AppList.ItemsSource = shown;
        StatusText.Text = shown.Count + L.T(" برنامه · ") + Util.Size(shown.Sum(a => a.Size));
    }

    void Search_Changed(object sender, TextChangedEventArgs e)
    {
        if (_loaded && !_busy) Show();
    }

    void Refresh_Click(object sender, RoutedEventArgs e) => Reload();

    void Uninstall_Click(object sender, RoutedEventArgs e)
    {
        if (!(((FrameworkElement)sender).DataContext is AppEntry app)) return;
        if (!Util.Ask(L.T("برنامهٔ حذفِ این نرم‌افزار اجرا شود؟\n\n") + app.Name)) return;
        try { Apps.Uninstall(app); OpLog.Add("uninstall", app.Name, 0); }
        catch (Exception ex) { Util.Warn(L.T("برنامهٔ حذف اجرا نشد:\n") + ex.Message); }
    }
}
