using System;
using System.Linq;
using System.Threading;
using System.Windows;
using DiskPilot.Core;

namespace DiskPilot;

public partial class App : Application
{
    Mutex _single;
    EventWaitHandle _showSignal;

    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += (_, args) =>
        {
            Util.Warn(L.T("خطای پیش‌بینی‌نشده:\n") + args.Exception.Message);
            args.Handled = true;
        };
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        // started by the scheduled task: clean the safe categories without showing anything, then exit
        if (e.Args.Contains("--autoclean"))
        {
            Schedule.RunHeadless();
            Shutdown();
            return;
        }

        // One instance only (two tray icons would be confusing). "--wait" is passed when the app restarts itself
        // elevated, so the new process waits for the old one to exit instead of giving up.
        _single = new Mutex(false, "DiskPilot.SingleInstance");
        bool mine;
        try { mine = _single.WaitOne(e.Args.Contains("--wait") ? 6000 : 0); }
        catch (AbandonedMutexException) { mine = true; }
        if (!mine)
        {
            try { EventWaitHandle.OpenExisting("DiskPilot.Show").Set(); } catch { }
            Shutdown();
            return;
        }

        try
        {
            _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "DiskPilot.Show");
            new Thread(() =>
            {
                while (true)
                {
                    _showSignal.WaitOne();
                    Dispatcher.BeginInvoke(new Action(() => DiskPilot.MainWindow.Reveal(null)));
                }
            }) { IsBackground = true }.Start();
        }
        catch { }

        Theme.Load();

        var window = new MainWindow { WindowStartupLocation = WindowStartupLocation.CenterScreen };
        Watch.OpenRequested = page => DiskPilot.MainWindow.Reveal(page);
        Watch.Init();

        // started with Windows: stay in the tray unless monitoring was turned off meanwhile
        if (!(e.Args.Contains("--tray") && Watch.Enabled)) window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Watch.Stop();
        base.OnExit(e);
    }
}
