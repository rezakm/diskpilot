using System;
using System.Linq;
using System.Windows;

namespace DiskPilotSetup;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, a) =>
        {
            MessageBox.Show(a.Exception.Message, "DiskPilot Setup", MessageBoxButton.OK, MessageBoxImage.Error);
            a.Handled = true;
        };

        // Uninstall.exe in the install folder is this same program.
        //   /uninstall            asks, then restarts itself from %TEMP% (a program cannot delete its own folder)
        //   /uninstall-run <dir>  does the actual removal
        if (e.Args.Length >= 2 && e.Args[0] == "/uninstall-run")
        {
            Installer.Uninstall(e.Args[1]);
            Shutdown();
            return;
        }
        if (e.Args.Contains("/uninstall"))
        {
            Installer.StartUninstall();
            Shutdown();
            return;
        }
        // unattended install for scripts:  DiskPilot-Setup.exe /silent
        if (e.Args.Contains("/silent"))
        {
            try { Installer.Install(desktopShortcut: true); } catch { Environment.ExitCode = 1; }
            Shutdown();
            return;
        }
        new SetupWindow().Show();
    }
}
