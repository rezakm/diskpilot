using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using Avalonia;
using Avalonia.Threading;

namespace DiskPilot.Core;

/// <summary>Minimal INotifyPropertyChanged base for row/view models. Changes made on worker threads reach the UI thread.</summary>
public abstract class Obs : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string name = null)
    {
        if (Equals(field, value)) return false;
        field = value;
        Raise(name);
        return true;
    }

    protected void Raise(string name)
    {
        var handler = PropertyChanged;
        if (handler == null) return;
        if (Application.Current == null || Dispatcher.UIThread.CheckAccess()) handler(this, new PropertyChangedEventArgs(name));
        else Dispatcher.UIThread.Post(() => handler(this, new PropertyChangedEventArgs(name)));
    }
}

/// <summary>Standard per-user folders (XDG base directory specification).</summary>
public static class Dirs
{
    static string Env(string name, string fallback)
    {
        string v = Environment.GetEnvironmentVariable(name);
        return !string.IsNullOrEmpty(v) && v.StartsWith('/') ? v.TrimEnd('/') : Path.Combine(Home, fallback);
    }

    public static string Home => (Environment.GetEnvironmentVariable("HOME") is { Length: > 1 } h ? h : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)).TrimEnd('/');
    public static string Cache => Env("XDG_CACHE_HOME", ".cache");
    public static string Config => Env("XDG_CONFIG_HOME", ".config");
    public static string Data => Env("XDG_DATA_HOME", ".local/share");
    public static string Runtime => Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } r ? r : Path.GetTempPath();

    public static string AppConfig => Path.Combine(Config, "diskpilot");
    public static string AppData => Path.Combine(Data, "diskpilot");
}

public static class Util
{
    public static string Size(long bytes)
    {
        // left-to-right marks keep "12.5 GB" in reading order inside right-to-left sentences
        return "\u200E" + PlainSize(bytes) + "\u200E";
    }

    public static string PlainSize(long bytes)
    {
        if (bytes < 0) bytes = 0;
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double v = bytes;
        int i = 0;
        while (v >= 1024 && i < units.Length - 1) { v /= 1024; i++; }
        return FormattableString.Invariant(i == 0 ? $"{v:0} {units[i]}" : (FormattableString)$"{v:0.##} {units[i]}");
    }

    public static bool IsRoot => Native.Uid == 0;

    /// <summary>The file to start again later: the AppImage itself when running from one, not its temporary mount.</summary>
    public static string ExePath => Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } a && File.Exists(a) ? a : Environment.ProcessPath;

    /// <summary>Full path of a command, or null when it is not installed.</summary>
    public static string Find(string command)
    {
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':').Concat(new[] { "/usr/bin", "/bin", "/usr/sbin", "/sbin" }))
        {
            if (dir.Length == 0) continue;
            string p = Path.Combine(dir, command);
            if (File.Exists(p)) return p;
        }
        return null;
    }

    public static bool Has(string command) => Find(command) != null;

    /// <summary>Runs a program without a shell, streaming each output line. Returns the exit code, or -1 if it did not start or timed out.</summary>
    public static int Run(string exe, IEnumerable<string> args, Action<string> onLine = null, int timeoutMs = -1)
    {
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.Environment["LC_ALL"] = "C.UTF-8"; // the output is parsed, so it must not be translated

        using var p = new Process { StartInfo = psi };
        p.OutputDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) onLine?.Invoke(e.Data.TrimEnd()); };
        p.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) onLine?.Invoke(e.Data.TrimEnd()); };
        try { p.Start(); }
        catch (Win32Exception) { return -1; }
        p.StandardInput.Close();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        if (timeoutMs > 0 && !p.WaitForExit(timeoutMs))
        {
            try { p.Kill(true); } catch { }
            return -1;
        }
        p.WaitForExit();
        return p.ExitCode;
    }

    public static string Capture(string exe, params string[] args)
    {
        var sb = new StringBuilder();
        Run(exe, args, l => { lock (sb) sb.AppendLine(l); }, 30000);
        return sb.ToString();
    }

    // ---------- administrator rights ----------

    /// <summary>True when system files can be handled: pkexec shows the desktop's own password dialog.</summary>
    public static bool CanElevate => IsRoot || Has("pkexec");

    /// <summary>Runs one program as root. The program and its arguments never pass through a shell.</summary>
    public static int RunRoot(IEnumerable<string> command, Action<string> onLine = null)
    {
        var all = command.ToList();
        return IsRoot ? Run(all[0], all.Skip(1), onLine) : Run("pkexec", all, onLine);
    }

    /// <summary>pkexec: 126 = the dialog was dismissed, 127 = not authorised or no password dialog available.</summary>
    public static bool ElevationRefused(int code) => !IsRoot && code is 126 or 127;

    // ---------- desktop ----------

    /// <summary>Opens the file manager with the item selected, or just its folder when that is not supported.</summary>
    public static void Reveal(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) return;
        Task.Run(() =>
        {
            string uri = new Uri(path).AbsoluteUri;
            if (Has("gdbus") && Run("gdbus", new[] { "call", "--session", "--dest", "org.freedesktop.FileManager1", "--object-path", "/org/freedesktop/FileManager1",
                    "--method", "org.freedesktop.FileManager1.ShowItems", "['" + uri.Replace("'", "%27") + "']", "" }, null, 8000) == 0) return;
            Open(Directory.Exists(path) ? path : Path.GetDirectoryName(path));
        });
    }

    /// <summary>Opens a folder, file or web address with the default application.</summary>
    public static bool Open(string target)
    {
        try
        {
            var psi = new ProcessStartInfo("xdg-open") { UseShellExecute = false };
            psi.ArgumentList.Add(target);
            using var p = Process.Start(psi);
            return p != null;
        }
        catch { return false; }
    }

    public static bool IsLink(string path) => Native.Stat(path, out var st) && st.IsLink;
}
