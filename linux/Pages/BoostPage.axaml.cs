using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using DiskPilot.Core;

namespace DiskPilot.Pages;

public partial class BoostPage : UserControl
{
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(3) };
    bool _loaded, _running, _logEmpty = true;

    public BoostPage()
    {
        InitializeComponent();
        _timer.Tick += async (_, _) => { if (IsEffectivelyVisible) await RefreshMemory(); };
        DetachedFromVisualTree += (_, _) => _timer.Stop();
    }

    public async void EnsureLoaded()
    {
        if (_loaded) { await RefreshMemory(); return; }
        _loaded = true;
        _timer.Start();
        ActionList.ItemsSource = Perf.QuickActions();
        await Task.WhenAll(RefreshMemory(), LoadPlans(), LoadStartup(), LoadDisks());
    }

    async Task RefreshMemory()
    {
        Perf.Memory(out long total, out long avail);
        RamText.Text = Util.Size(total - avail) + " / " + Util.Size(total);
        RamBar.Value = total > 0 ? 100.0 * (total - avail) / total : 0;
        ProcList.ItemsSource = await Task.Run(() => Perf.TopProcesses(7));
    }

    async Task LoadPlans()
    {
        var plans = await Task.Run(Perf.PowerProfiles);
        PowerPanel.IsVisible = plans.Count > 0;
        PowerHint.Text = plans.Count > 0
            ? L.T("«بیشترین کارایی» پردازنده را سریع‌تر و «کم‌مصرف» شارژ باتری را طولانی‌تر نگه می‌دارد.")
            : L.T("این سیستم طرح مصرف انرژی ندارد (سرویس power-profiles-daemon پیدا نشد).");
        PlanBox.ItemsSource = plans;
        PlanBox.SelectedItem = plans.FirstOrDefault(p => p.Active) ?? plans.FirstOrDefault();
    }

    async void SetPlan_Click(object sender, RoutedEventArgs e)
    {
        if (PlanBox.SelectedItem is not PowerProfile p) return;
        bool ok = await Task.Run(() => Perf.SetPowerProfile(p.Id));
        Log(ok ? "Active power profile: " + p.Id : "powerprofilesctl could not set " + p.Id);
        await LoadPlans();
    }

    async Task LoadDisks()
    {
        var disks = await Task.Run(DiskHealth.Load);
        DiskList.ItemsSource = disks;
        NoDisks.IsVisible = disks.Count == 0;
    }

    async Task LoadStartup()
    {
        var list = await Task.Run(Startup.Load);
        StartupList.ItemsSource = list;
        NoStartup.IsVisible = list.Count == 0;
    }

    async void Startup_Click(object sender, RoutedEventArgs e)
    {
        var box = (ToggleSwitch)sender;
        if (box.DataContext is not StartupEntry entry) return;
        bool want = !entry.Enabled;
        string error = null;
        try { Startup.Set(entry, want); entry.Enabled = want; }
        catch (Exception ex) { error = ex.Message; }
        box.IsChecked = entry.Enabled;
        if (error != null) await Dialogs.Warn(L.T("تغییر اعمال نشد:\n") + error);
    }

    void Log(string line) => Dispatcher.UIThread.Post(() =>
    {
        if (_logEmpty) { LogText.Text = ""; _logEmpty = false; }
        LogText.Text += line + "\n";
        LogScroll.ScrollToEnd();
    });

    async void Action_Click(object sender, RoutedEventArgs e)
    {
        if (((StyledElement)sender).DataContext is not QuickAction a) return;
        if (a.Gui)
        {
            try { Process.Start(new ProcessStartInfo(a.Command[0]) { UseShellExecute = false })?.Dispose(); }
            catch (Exception ex) { await Dialogs.Warn(ex.Message); }
            return;
        }
        if (_running) { await Dialogs.Info(L.T("یک ابزار دیگر در حال اجراست؛ کمی صبر کنید.")); return; }
        if (a.NeedsRoot && !Util.CanElevate) { await Dialogs.Warn(L.T("برنامهٔ pkexec پیدا نشد؛ موارد سیستمی در دسترس نیستند.")); return; }

        _running = true;
        try
        {
            string question = "«" + a.Title + L.T("» اجرا شود؟\n") + a.Desc;
            if (a.Preview != null)
            {
                Log("> " + string.Join(" ", a.Preview));
                var items = await Task.Run(() => Perf.PreviewItems(a));
                if (items.Count == 0) { Log("Nothing to remove."); await Dialogs.Info(L.T("چیزی برای حذف نیست")); return; }
                question += L.T("\n\nاین بسته‌ها حذف می‌شوند:\n") + "\u200E" + string.Join(", ", items.Take(60)) + (items.Count > 60 ? " …" : "") + "\u200E";
            }
            if (!a.ReadOnly && !await Dialogs.Ask(question)) return;

            Log("> " + string.Join(" ", a.Command));
            if (!a.ReadOnly) OpLog.Add("tool", a.Title, 0);
            int lines = 0;
            void Show(string l) { if (!a.ReadOnly || ++lines <= 25) Log(l); }
            int code = await Task.Run(() => a.NeedsRoot ? Util.RunRoot(a.Command, Show) : Util.Run(a.Command[0], a.Command.Skip(1), Show));
            Log(code == 0 ? "Done." : a.NeedsRoot && Util.ElevationRefused(code) ? "Not authorised." : "Finished with exit code " + code);
        }
        catch (Exception ex) { Log("Error: " + ex.Message); }
        finally { _running = false; }
    }
}
