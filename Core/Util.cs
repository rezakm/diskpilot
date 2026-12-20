using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Principal;
using System.Text;
using System.Windows;

namespace DiskPilot.Core;

/// <summary>Minimal INotifyPropertyChanged base for row/view models.</summary>
public abstract class Obs : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string name = null)
    {
        if (Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }

    protected void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public static class Util
{
    public static string Size(long bytes)
    {
        if (bytes < 0) bytes = 0;
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double v = bytes;
        int i = 0;
        while (v >= 1024 && i < units.Length - 1) { v /= 1024; i++; }
        // LRE…PDF keeps "12.5 GB" in reading order inside right-to-left sentences
        return "‪" + (i == 0 ? $"{v:0} {units[i]}" : $"{v:0.##} {units[i]}") + "‬";
    }

    public static readonly bool IsAdmin = CheckAdmin();

    static bool CheckAdmin()
    {
        try
        {
            using var id = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    public static void RestartAsAdmin()
    {
        try
        {
            var exe = Process.GetCurrentProcess().MainModule.FileName;
            Process.Start(new ProcessStartInfo(exe, "--wait") { UseShellExecute = true, Verb = "runas" });
            Watch.Stop();
            Application.Current.Shutdown();
        }
        catch { /* user declined the UAC prompt */ }
    }

    /// <summary>Runs a console program hidden, streaming each output line to <paramref name="onLine"/>. Returns the exit code.</summary>
    public static int Run(string exe, string args, Action<string> onLine = null, int timeoutMs = -1)
    {
        var psi = new ProcessStartInfo(exe, args)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        try
        {
            int oem = System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage;
            psi.StandardOutputEncoding = Encoding.GetEncoding(oem);
            psi.StandardErrorEncoding = Encoding.GetEncoding(oem);
        }
        catch { }

        using var p = new Process { StartInfo = psi };
        p.OutputDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) onLine?.Invoke(e.Data.TrimEnd()); };
        p.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) onLine?.Invoke(e.Data.TrimEnd()); };
        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        if (timeoutMs > 0)
        {
            if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return -1; }
        }
        p.WaitForExit();
        return p.ExitCode;
    }

    public static string RunCapture(string exe, string args, int timeoutMs = 30000)
    {
        var sb = new StringBuilder();
        try { Run(exe, args, l => { lock (sb) sb.AppendLine(l); }, timeoutMs); } catch { }
        return sb.ToString();
    }

    public static void OpenInExplorer(string path)
    {
        try
        {
            if (File.Exists(path)) Process.Start("explorer.exe", "/select,\"" + path + "\"");
            else if (Directory.Exists(path)) Process.Start("explorer.exe", "\"" + path + "\"");
        }
        catch { }
    }

    public static bool IsReparse(string path)
    {
        try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        catch { return false; }
    }

    static MessageBoxOptions Rtl => L.Rtl ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : MessageBoxOptions.None;

    public static bool Ask(string text, string title = "DiskPilot") =>
        MessageBox.Show(text, title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No, Rtl) == MessageBoxResult.Yes;

    public static void Info(string text, string title = "DiskPilot") =>
        MessageBox.Show(text, title, MessageBoxButton.OK, MessageBoxImage.Information, MessageBoxResult.OK, Rtl);

    public static void Warn(string text, string title = "DiskPilot") =>
        MessageBox.Show(text, title, MessageBoxButton.OK, MessageBoxImage.Warning, MessageBoxResult.OK, Rtl);
}
