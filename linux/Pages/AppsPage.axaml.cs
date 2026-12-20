using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using DiskPilot.Core;

namespace DiskPilot.Pages;

public partial class AppsPage : UserControl
{
    List<AppEntry> _apps = new();
    bool _loaded, _busy;

    public AppsPage() { InitializeComponent(); }

    public async void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        await Reload();
    }

    async Task Reload()
    {
        if (_busy) return;
        _busy = true;
        StatusText.Text = L.T("در حال خواندن فهرست برنامه‌ها…");
        _apps = await Task.Run(Apps.Load);
        _busy = false;
        ShowApps();
    }

    void ShowApps()
    {
        string q = (SearchBox.Text ?? "").Trim();
        var shown = q.Length == 0 ? _apps : _apps.Where(a => a.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || a.Detail.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        AppList.ItemsSource = shown;
        EmptyText.IsVisible = shown.Count == 0;
        StatusText.Text = shown.Count + L.T(" برنامه · ") + Util.Size(shown.Sum(a => a.Size));
    }

    void Search_Changed(object sender, TextChangedEventArgs e) { if (_loaded && !_busy) ShowApps(); }
    async void Refresh_Click(object sender, RoutedEventArgs e) => await Reload();

    void Log(string line) => Dispatcher.UIThread.Post(() =>
    {
        LogText.Text += line + "\n";
        LogScroll.ScrollToEnd();
    });

    async void Uninstall_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || ((StyledElement)sender).DataContext is not AppEntry app) return;
        _busy = true;
        try
        {
            StatusText.Text = L.T("در حال بررسی…");
            var others = await Task.Run(() => Apps.AlsoRemoved(app));
            var vital = Apps.VitalAmong(others.Append(app.Id));
            if (vital.Count > 0)
            {
                await Dialogs.Warn(L.T("حذف این برنامه بخش‌های حیاتی سیستم را هم حذف می‌کند، پس DiskPilot آن را انجام نمی‌دهد:\n\n") + string.Join(", ", vital));
                return;
            }
            string msg = L.T("این برنامه حذف شود؟\n\n") + app.Name + "\n\u200E" + app.Detail + "\u200E";
            if (others.Count > 0) msg += L.T("\n\nاین بسته‌ها هم همراه آن حذف می‌شوند:\n") + "\u200E" + string.Join(", ", others.Take(40)) + (others.Count > 40 ? " …" : "") + "\u200E";
            if (!await Dialogs.Ask(msg)) return;

            LogCard.IsVisible = true;
            StatusText.Text = L.T("در حال حذف…");
            int code = await Task.Run(() => Apps.Uninstall(app, Log));
            if (code == 0) OpLog.Add("uninstall", app.Name, app.Size);
            else await Dialogs.Warn(Util.ElevationRefused(code) ? L.T("بدون رمز سیستم انجام نشد.") : L.T("برنامه حذف نشد؛ جزئیات در گزارش پایین صفحه است."));
        }
        catch (Exception ex) { await Dialogs.Warn(L.T("برنامه حذف نشد:\n") + ex.Message); }
        finally
        {
            _busy = false;
            await Reload();
        }
    }
}
