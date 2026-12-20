using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace DiskPilot.Core;

public sealed class AppEntry : Obs
{
    public string Name { get; set; }
    public string Detail { get; set; }      // publisher · version · install date
    public string Location;
    public string UninstallCmd;
    public DateTime Installed;

    long _size;
    public long Size { get => _size; set { if (Set(ref _size, value)) Raise(nameof(SizeText)); } }
    public string SizeText => Size > 0 ? Util.Size(Size) : "—";
}

/// <summary>Classic desktop programs from the Windows "uninstall" registry keys, with their real size on disk.</summary>
public static class Apps
{
    const string Key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    public static List<AppEntry> Load()
    {
        var list = new List<AppEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Read(RegistryHive hive, RegistryView view)
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var k = root.OpenSubKey(Key);
                if (k == null) return;
                foreach (var sub in k.GetSubKeyNames())
                {
                    try
                    {
                        using var a = k.OpenSubKey(sub);
                        string name = a?.GetValue("DisplayName") as string;
                        string uninstall = (a?.GetValue("QuietUninstallString") ?? a?.GetValue("UninstallString")) as string;
                        uninstall = a?.GetValue("UninstallString") as string ?? uninstall;
                        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(uninstall)) continue;
                        if (Convert.ToInt32(a.GetValue("SystemComponent") ?? 0) == 1) continue;       // hidden Windows parts
                        if (a.GetValue("ParentKeyName") != null) continue;                             // patches of another entry
                        string version = a.GetValue("DisplayVersion") as string ?? "";
                        if (!seen.Add(name + "|" + version)) continue;

                        // MSI entries register "/I" (modify); removal needs "/X"
                        if (uninstall.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) >= 0)
                            uninstall = uninstall.Replace("/I{", "/X{").Replace("/i{", "/X{");

                        var e = new AppEntry { Name = name.Trim(), UninstallCmd = uninstall, Location = (a.GetValue("InstallLocation") as string ?? "").Trim('"', ' ') };
                        if (a.GetValue("EstimatedSize") is int kb && kb > 0) e.Size = kb * 1024L;
                        DateTime.TryParseExact(a.GetValue("InstallDate") as string ?? "", "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out e.Installed);

                        var parts = new List<string>();
                        string publisher = a.GetValue("Publisher") as string;
                        if (!string.IsNullOrWhiteSpace(publisher)) parts.Add(publisher.Trim());
                        if (version.Length > 0) parts.Add(version);
                        if (e.Installed > DateTime.MinValue) parts.Add(e.Installed.ToString("yyyy-MM-dd"));
                        e.Detail = string.Join("  ·  ", parts);
                        list.Add(e);
                    }
                    catch { }
                }
            }
            catch { }
        }

        Read(RegistryHive.LocalMachine, RegistryView.Registry64);
        Read(RegistryHive.LocalMachine, RegistryView.Registry32);
        Read(RegistryHive.CurrentUser, RegistryView.Registry64);
        return list;
    }

    /// <summary>The registry size is often missing or wrong; measure the install folder where one is known.</summary>
    public static void MeasureFolders(List<AppEntry> apps)
    {
        Parallel.ForEach(apps, new ParallelOptions { MaxDegreeOfParallelism = 4 }, a =>
        {
            try
            {
                string p = a.Location?.TrimEnd('\\');
                // never treat a drive root or a shared parent like "C:\Program Files" as one program's folder
                if (string.IsNullOrEmpty(p) || p.Count(c => c == '\\') < 2 || !Directory.Exists(p)) return;
                FastScanner.Measure(p, 0, out long bytes, out _);
                if (bytes > a.Size) a.Size = bytes;
            }
            catch { }
        });
    }

    /// <summary>Starts the program's own uninstaller; it shows its own confirmation and progress.</summary>
    public static void Uninstall(AppEntry app)
    {
        Process.Start(new ProcessStartInfo("cmd.exe", "/c \"" + app.UninstallCmd + "\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        });
    }
}
