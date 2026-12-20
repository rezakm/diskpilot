using System;
using System.Collections.Generic;
using System.Management;
using System.Windows.Media;

namespace DiskPilot.Core;

public sealed class DiskInfo
{
    public string Name { get; set; }
    public string TypeText { get; set; }
    public string HealthText { get; set; }
    public Brush HealthBrush { get; set; }
    public string TempText { get; set; }
    public string HoursText { get; set; }
    public string LifeText { get; set; }
    public double LifePercent { get; set; }
    public Brush LifeBrush { get; set; }
}

/// <summary>Physical disks with their SMART-style reliability counters, read through the Windows Storage WMI provider.</summary>
public static class DiskHealth
{
    const string Scope = @"\\.\root\Microsoft\Windows\Storage";

    sealed class Counter { public int? Temp; public long? Hours; public int? Wear; }

    public static List<DiskInfo> Load()
    {
        var list = new List<DiskInfo>();

        // reliability counters are only readable by administrators
        bool denied = !Util.IsAdmin;

        try
        {
            using var q = new ManagementObjectSearcher(Scope, "SELECT * FROM MSFT_PhysicalDisk");
            foreach (ManagementObject o in q.Get())
            {
                int media = Convert.ToInt32(o["MediaType"] ?? 0), bus = Convert.ToInt32(o["BusType"] ?? 0), health = Convert.ToInt32(o["HealthStatus"] ?? 5);
                long size = Convert.ToInt64(o["Size"] ?? 0);
                if (size < (1L << 30)) continue; // tiny virtual disks (mounted images) are not real hardware

                string kind = media == 4 ? "SSD" : media == 3 ? "HDD" : "Disk";
                string busName = bus == 17 ? "NVMe" : bus == 11 ? "SATA" : bus == 7 ? "USB" : bus == 10 ? "SAS" : "";
                // The counters hang off each disk as an associated object; listing the counter class on its own returns nothing.
                Counter c = null;
                if (!denied)
                {
                    try
                    {
                        foreach (ManagementObject r in o.GetRelated("MSFT_StorageReliabilityCounter"))
                        {
                            c = new Counter
                            {
                                Temp = r["Temperature"] == null ? (int?)null : Convert.ToInt32(r["Temperature"]),
                                Hours = r["PowerOnHours"] == null ? (long?)null : Convert.ToInt64(r["PowerOnHours"]),
                                Wear = r["Wear"] == null ? (int?)null : Convert.ToInt32(r["Wear"]),
                            };
                            break;
                        }
                    }
                    catch { }
                }
                string unknown = denied ? L.T("نیاز به ادمین") : "—";

                var d = new DiskInfo
                {
                    Name = Convert.ToString(o["FriendlyName"])?.Trim(),
                    TypeText = (kind + " " + busName).Trim() + "  ·  " + Util.Size(size),
                    HealthText = health == 0 ? L.T("سالم") : health == 1 ? L.T("هشدار") : health == 2 ? L.T("ناسالم") : L.T("نامشخص"),
                    HealthBrush = health == 0 ? Brushes2.Good : health == 1 ? Brushes2.Warn : health == 2 ? Brushes2.Bad : Brushes2.Sub,
                    TempText = c?.Temp > 0 ? c.Temp + " °C" : unknown,
                    HoursText = c?.Hours != null ? c.Hours.Value.ToString("N0") + L.T(" ساعت") : unknown,
                    LifeText = unknown,
                    LifeBrush = Brushes2.Sub,
                };
                if (c?.Wear != null && media == 4)
                {
                    int life = Math.Max(0, 100 - c.Wear.Value);
                    d.LifeText = life + "%";
                    d.LifePercent = life;
                    d.LifeBrush = life >= 50 ? Brushes2.Good : life >= 20 ? Brushes2.Warn : Brushes2.Bad;
                }
                list.Add(d);
            }
        }
        catch { }
        return list;
    }
}
