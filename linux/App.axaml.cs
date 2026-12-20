using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using DiskPilot.Core;

namespace DiskPilot;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        AppTheme.Load();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            Dispatcher.UIThread.UnhandledException += (_, e) =>
            {
                e.Handled = true;
                Console.Error.WriteLine(e.Exception);
                _ = Dialogs.Warn(L.T("خطای پیش‌بینی‌نشده:\n") + e.Exception.Message);
            };
            Watch.OpenRequested = page => MainWindow.Reveal(page);
            Watch.QuitRequested = () => { Watch.Stop(); desktop.Shutdown(); };

            var window = new MainWindow();
            Watch.Init();
            // the lifetime shows MainWindow by itself, so it is only set when a window is wanted now
            if (!(Program.StartInTray && Watch.Enabled)) desktop.MainWindow = window;
        }
        base.OnFrameworkInitializationCompleted();
    }

    public static void Quit()
    {
        Watch.Stop();
        (Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }
}
