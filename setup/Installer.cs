using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using Microsoft.Win32;

namespace DiskPilotSetup;

/// <summary>
/// Per-user installation (no administrator rights needed): files go to %LOCALAPPDATA%\Programs\DiskPilot,
/// shortcuts to the Start menu and optionally the desktop, and an entry to Windows' "Installed apps" list.
/// </summary>
public static class Installer
{
    const string AppName = "DiskPilot";
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\DiskPilot";
    const string TaskName = "DiskPilot Auto Cleanup";

    public static string InstallDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName);

    static string StartMenuLink =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk");

    static string DesktopLink =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk");

    public static string Version
    {
        get { var v = Assembly.GetExecutingAssembly().GetName().Version; return v.Major + "." + v.Minor + "." + v.Build; }
    }

    /// <summary>Persian for users with a Persian keyboard or Windows language, English otherwise.</summary>
    public static readonly bool Persian = DetectPersian();

    static bool DetectPersian()
    {
        try
        {
            if (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fa") return true;
            using var k = Registry.CurrentUser.OpenSubKey(@"Keyboard Layout\Preload");
            if (k != null)
                foreach (var name in k.GetValueNames())
                    if ((k.GetValue(name) as string ?? "").EndsWith("0429", StringComparison.OrdinalIgnoreCase)) return true;
        }
        catch { }
        return false;
    }

    public static string T(string fa, string en) => Persian ? fa : en;

    static string Self => Process.GetCurrentProcess().MainModule.FileName;

    // ================= install =================

    public static void Install(bool desktopShortcut)
    {
        StopRunningApp();
        Directory.CreateDirectory(InstallDir);
        string exe = Path.Combine(InstallDir, AppName + ".exe");

        using (var src = Assembly.GetExecutingAssembly().GetManifestResourceStream("DiskPilot.exe"))
        {
            if (src == null) throw new InvalidOperationException("The installer is damaged: the application file is missing.");
            using var dst = new FileStream(exe, FileMode.Create, FileAccess.Write);
            src.CopyTo(dst);
        }

        string uninstaller = Path.Combine(InstallDir, "Uninstall.exe");
        if (!string.Equals(Self, uninstaller, StringComparison.OrdinalIgnoreCase)) File.Copy(Self, uninstaller, true);

        MakeShortcut(StartMenuLink, exe);
        if (desktopShortcut) MakeShortcut(DesktopLink, exe);
        else TryDelete(DesktopLink);

        using var k = Registry.CurrentUser.CreateSubKey(UninstallKey);
        k.SetValue("DisplayName", AppName);
        k.SetValue("DisplayVersion", Version);
        k.SetValue("Publisher", "Reza Kane");
        k.SetValue("DisplayIcon", exe);
        k.SetValue("InstallLocation", InstallDir);
        k.SetValue("UninstallString", "\"" + uninstaller + "\" /uninstall");
        k.SetValue("EstimatedSize", (int)((new FileInfo(exe).Length + new FileInfo(uninstaller).Length) / 1024), RegistryValueKind.DWord);
        k.SetValue("NoModify", 1, RegistryValueKind.DWord);
        k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
    }

    public static void Launch()
    {
        try { Process.Start(new ProcessStartInfo(Path.Combine(InstallDir, AppName + ".exe")) { UseShellExecute = true }); } catch { }
    }

    static void MakeShortcut(string link, string target)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        dynamic s = shell.CreateShortcut(link);
        s.TargetPath = target;
        s.WorkingDirectory = Path.GetDirectoryName(target);
        s.IconLocation = target + ",0";
        s.Description = AppName;
        s.Save();
    }

    /// <summary>Closes the installed copy if it is running (window or tray), so its file can be replaced or removed.</summary>
    static void StopRunningApp()
    {
        string installed = Path.Combine(InstallDir, AppName + ".exe");
        foreach (var p in Process.GetProcessesByName(AppName))
        {
            try
            {
                if (string.Equals(p.MainModule.FileName, installed, StringComparison.OrdinalIgnoreCase))
                {
                    p.Kill();
                    p.WaitForExit(5000);
                }
            }
            catch { /* another user's or an elevated copy: the file copy below reports it if it is in the way */ }
            finally { p.Dispose(); }
        }
    }

    // ================= uninstall =================

    public static void StartUninstall()
    {
        var answer = MessageBox.Show(
            T("DiskPilot از این کامپیوتر حذف شود؟", "Remove DiskPilot from this computer?"),
            "DiskPilot", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No, RtlOptions);
        if (answer != MessageBoxResult.Yes) return;

        string temp = Path.Combine(Path.GetTempPath(), "DiskPilot-Uninstall.exe");
        File.Copy(Self, temp, true);
        Process.Start(new ProcessStartInfo(temp, "/uninstall-run \"" + Path.GetDirectoryName(Self) + "\"") { UseShellExecute = false });
    }

    public static void Uninstall(string dir)
    {
        // only ever delete a folder that really is a DiskPilot installation
        if (!File.Exists(Path.Combine(dir, AppName + ".exe")) || !File.Exists(Path.Combine(dir, "Uninstall.exe"))) return;

        Thread.Sleep(800); // let the copy that started us exit
        StopRunningApp();
        foreach (var p in Process.GetProcessesByName(AppName))
        {
            try { if (p.MainModule.FileName.StartsWith(dir, StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(5000); } } catch { }
        }

        TryDelete(StartMenuLink);
        TryDelete(DesktopLink);
        try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); } catch { }

        // things the app itself may have registered: start-with-Windows and the scheduled cleanup
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
            run?.DeleteValue(AppName, false);
        }
        catch { }
        try
        {
            using var p = Process.Start(new ProcessStartInfo("schtasks.exe", "/Delete /F /TN \"" + TaskName + "\"")
                { UseShellExecute = false, CreateNoWindow = true });
            p?.WaitForExit(15000);
        }
        catch { }

        for (int i = 0; i < 10 && Directory.Exists(dir); i++)
        {
            try { Directory.Delete(dir, true); } catch { Thread.Sleep(500); }
        }

        var keep = MessageBox.Show(
            T("DiskPilot حذف شد.\n\nتنظیمات، گزارش عملیات و سوابق اسکن هم پاک شوند؟",
              "DiskPilot was removed.\n\nAlso delete its settings, operation log and scan history?"),
            "DiskPilot", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No, RtlOptions);
        if (keep == MessageBoxResult.Yes)
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\DiskPilot", false); } catch { }
            try { Directory.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName), true); } catch { }
        }

        // this copy runs from %TEMP%; remove it too, a moment after it has exited
        try
        {
            Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1 >nul & del /q \"" + Self + "\"")
                { UseShellExecute = false, CreateNoWindow = true });
        }
        catch { }
    }

    static MessageBoxOptions RtlOptions => Persian ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : MessageBoxOptions.None;

    static void TryDelete(string file)
    {
        try { if (File.Exists(file)) File.Delete(file); } catch { }
    }
}
