using Avalonia;
using DiskPilot.Core;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("linux")]

namespace DiskPilot;

public static class Program
{
    public static bool StartInTray { get; private set; }
    public static SingleInstance Instance { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--version")) { Console.WriteLine("DiskPilot " + Contact.Version); return 0; }
        if (args.Contains("--help") || args.Contains("-h"))
        {
            Console.WriteLine("DiskPilot " + Contact.Version + "\n\n  --tray       start hidden when background monitoring is on\n  --autoclean  clean the safe items without a window, then exit\n  --version    show the version");
            return 0;
        }
        // started by the systemd timer: clean the safe categories without a window, then exit
        if (args.Contains("--autoclean"))
        {
            try { Schedule.RunHeadless(); return 0; }
            catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
        }

        StartInTray = args.Contains("--tray");
        Instance = new SingleInstance();
        if (!Instance.Claim(() => Avalonia.Threading.Dispatcher.UIThread.Post(() => MainWindow.Reveal(null)))) return 0;
        try { return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, Avalonia.Controls.ShutdownMode.OnExplicitShutdown); }
        finally { Instance.Dispose(); }
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect()
        .With(new X11PlatformOptions { WmClass = "diskpilot" }).LogToTrace();
}
