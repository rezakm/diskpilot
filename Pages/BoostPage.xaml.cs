using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DiskPilot.Core;

namespace DiskPilot.Pages;

public partial class BoostPage : UserControl
{
    readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
    bool _loaded, _running;

    public BoostPage()
    {
        InitializeComponent();
        _timer.Tick += (_, __) => { if (IsVisible) RefreshMemory(); };
    }

    public void EnsureLoaded()
    {
        RefreshMemory();
        if (_loaded) return;
        _loaded = true;
        _timer.Start();
        ActionList.ItemsSource = Perf.QuickActions();
        LoadPlans();
        LoadStartup();
        LoadDisks();
    }

    async void RefreshMemory()
    {
        Perf.Memory(out long total, out long avail);
        RamText.Text = Util.Size(total - avail) + " / " + Util.Size(total);
        RamBar.Value = total > 0 ? 100.0 * (total - avail) / total : 0;
        ProcList.ItemsSource = await Task.Run(() => Perf.TopProcesses(7));
    }

    async void Trim_Click(object sender, RoutedEventArgs e)
    {
        TrimBtn.IsEnabled = false;
        TrimText.Text = L.T("در حال آزادسازی…");
        long freed = await Task.Run(Perf.TrimMemory);
        TrimText.Text = Util.Size(freed) + L.T(" آزاد شد");
        TrimBtn.IsEnabled = true;
        RefreshMemory();
    }

    async void LoadPlans()
    {
        var plans = await Task.Run(Perf.PowerPlans);
        PlanBox.ItemsSource = plans;
        PlanBox.SelectedItem = plans.FirstOrDefault(p => p.Active) ?? plans.FirstOrDefault();
    }

    async void SetPlan_Click(object sender, RoutedEventArgs e)
    {
        if (!(PlanBox.SelectedItem is PowerPlan p)) return;
        await Task.Run(() => Perf.SetPowerPlan(p.Guid));
        Log("Active power plan: " + p.Name);
        LoadPlans();
    }

    async void Ultimate_Click(object sender, RoutedEventArgs e)
    {
        string output = await Task.Run(Perf.AddUltimatePlan);
        Log(output.Trim());
        LoadPlans();
    }

    async void LoadDisks() => DiskList.ItemsSource = await Task.Run(DiskHealth.Load);

    async void LoadStartup() => StartupList.ItemsSource = await Task.Run(Perf.LoadStartup);

    void Startup_Click(object sender, RoutedEventArgs e)
    {
        var box = (CheckBox)sender;
        if (!(box.DataContext is StartupEntry entry)) return;
        bool want = !entry.Enabled;
        try
        {
            Perf.SetStartup(entry, want);
            entry.Enabled = want;
        }
        catch (Exception ex) { Util.Warn(L.T("تغییر اعمال نشد:\n") + ex.Message); }
        box.IsChecked = entry.Enabled;
    }

    void Log(string line) => Dispatcher.BeginInvoke(new Action(() =>
    {
        if (LogText.Text.StartsWith("Output will")) LogText.Text = "";
        LogText.Text += line + "\n";
        LogScroll.ScrollToEnd();
    }));

    async void Action_Click(object sender, RoutedEventArgs e)
    {
        if (!(((FrameworkElement)sender).DataContext is QuickAction a)) return;
        if (a.Blocked) { Util.Warn(L.T("این ابزار به دسترسی ادمین نیاز دارد. از دکمهٔ «اجرا با دسترسی ادمین» در نوار کناری استفاده کنید.")); return; }
        if (a.Gui)
        {
            try { Process.Start(new ProcessStartInfo(a.Exe, a.Args) { UseShellExecute = true }); }
            catch (Exception ex) { Util.Warn(ex.Message); }
            return;
        }
        if (_running) { Util.Info(L.T("یک ابزار دیگر در حال اجراست؛ کمی صبر کنید.")); return; }
        if (!Util.Ask("«" + a.Title + L.T("» اجرا شود؟\n") + a.Desc)) return;

        _running = true;
        Log("> " + a.Exe + " " + a.Args);
        OpLog.Add("tool", a.Title, 0);
        try
        {
            int code = await Task.Run(() => Util.Run(a.Exe, a.Args, Log));
            Log(code == 0 ? "Done." : "Finished with exit code " + code);
        }
        catch (Exception ex) { Log("Error: " + ex.Message); }
        _running = false;
    }
}
