using System.Text.Json;
using Avalonia.Media;

namespace DiskPilot.Core;

public sealed class DiskInfo
{
    public string Name { get; set; }
    public string TypeText { get; set; }
    public string HealthText { get; set; }
    public IBrush HealthBrush { get; set; }
    public string TempText { get; set; }
    public string HoursText { get; set; }
    public string LifeText { get; set; }
    public double LifePercent { get; set; }
    public IBrush LifeBrush { get; set; }
}

/// <summary>Plain measurements of one physical disk; null means the disk or the system did not report it.</summary>
public sealed class DiskFacts
{
    public string ObjectPath, Name = "", Kind = "Disk", Bus = "";
    public long Size;
    public bool? Healthy;
    public int? Celsius, LifeLeft;
    public long? Hours;
    public bool Ata, Nvme;
}

/// <summary>
/// Physical disks with their SMART values. They come from UDisks2, the service behind GNOME Disks, which reads them
/// in the background, so no password is needed. Without UDisks2 only model, type and size are shown.
/// </summary>
public static class DiskHealth
{
    const string Service = "org.freedesktop.UDisks2";

    public static List<DiskInfo> Load() => Read().Select(Describe).ToList();

    static List<DiskFacts> Read()
    {
        if (Util.Has("busctl"))
        {
            try
            {
                var disks = Parse(Util.Capture("busctl", "--system", "--json=short", "call", Service, "/org/freedesktop/UDisks2", "org.freedesktop.DBus.ObjectManager", "GetManagedObjects"));
                foreach (var d in disks.Where(d => d.Nvme || d.Ata))
                {
                    string type = d.Nvme ? "org.freedesktop.UDisks2.NVMe.Controller" : "org.freedesktop.UDisks2.Drive.Ata";
                    try { d.LifeLeft = ParseLife(Util.Capture("busctl", "--system", "--json=short", "call", Service, d.ObjectPath, type, "SmartGetAttributes", "a{sv}", "0"), d.Nvme); } catch { }
                }
                if (disks.Count > 0) return disks;
            }
            catch { }
        }
        return FromSysfs();
    }

    /// <summary>Reads the JSON that busctl prints for UDisks2's object list.</summary>
    public static List<DiskFacts> Parse(string json)
    {
        var list = new List<DiskFacts>();
        using var doc = JsonDocument.Parse(json);
        foreach (var obj in doc.RootElement.GetProperty("data")[0].EnumerateObject())
        {
            if (!obj.Value.TryGetProperty("org.freedesktop.UDisks2.Drive", out var drive)) continue;
            long size = Long(drive, "Size") ?? 0;
            if (size < 1L << 30 || Bool(drive, "Optical") == true) continue; // empty card readers, DVD drives, tiny virtual disks

            var d = new DiskFacts { ObjectPath = obj.Name, Size = size, Name = (Text(drive, "Vendor") + " " + Text(drive, "Model")).Trim() };
            long rotation = Long(drive, "RotationRate") ?? -1;
            d.Kind = rotation == 0 ? "SSD" : rotation > 0 ? "HDD" : "Disk";
            d.Bus = Text(drive, "ConnectionBus").ToUpperInvariant();

            if (obj.Value.TryGetProperty("org.freedesktop.UDisks2.Drive.Ata", out var ata))
            {
                d.Ata = true;
                if (d.Bus.Length == 0) d.Bus = "SATA";
                if (Bool(ata, "SmartSupported") == true && Bool(ata, "SmartEnabled") == true && Long(ata, "SmartUpdated") > 0)
                {
                    d.Healthy = Bool(ata, "SmartFailing") != true;
                    d.Celsius = Kelvin(Number(ata, "SmartTemperature"));
                    d.Hours = Long(ata, "SmartPowerOnSeconds") / 3600;
                }
            }
            if (obj.Value.TryGetProperty("org.freedesktop.UDisks2.NVMe.Controller", out var nvme))
            {
                d.Nvme = true;
                d.Kind = "SSD";
                d.Bus = "NVMe";
                if (Long(nvme, "SmartUpdated") > 0)
                {
                    d.Healthy = !(nvme.TryGetProperty("SmartCriticalWarning", out var w) && w.GetProperty("data").GetArrayLength() > 0);
                    d.Celsius = Kelvin(Number(nvme, "SmartTemperature"));
                    d.Hours = Long(nvme, "SmartPowerOnHours");
                }
            }
            list.Add(d);
        }
        return list.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Remaining SSD life in percent from the reply to SmartGetAttributes, or null if the disk does not report it.</summary>
    public static int? ParseLife(string json, bool nvme)
    {
        using var doc = JsonDocument.Parse(json);
        var data = doc.RootElement.GetProperty("data")[0];
        if (nvme)
            return Number(data, "percent_used") is { } used ? Math.Clamp(100 - (int)used, 0, 100) : null;

        // ATA: (id, name, flags, value, worst, threshold, pretty, unit, {}); the normalised value counts down from 100
        foreach (var name in new[] { "ssd-life-left", "percent-lifetime-remaining", "media-wearout-indicator", "wear-leveling-count" })
            foreach (var a in data.EnumerateArray())
                if (a[1].GetString() == name && a[3].GetInt32() is > 0 and <= 100 and var v) return v;
        return null;
    }

    static JsonElement? Value(JsonElement e, string name) => e.TryGetProperty(name, out var p) && p.TryGetProperty("data", out var d) ? d : null;
    static string Text(JsonElement e, string name) => Value(e, name) is { ValueKind: JsonValueKind.String } v ? v.GetString() : "";
    static bool? Bool(JsonElement e, string name) => Value(e, name) is { ValueKind: JsonValueKind.True or JsonValueKind.False } v ? v.GetBoolean() : null;
    static double? Number(JsonElement e, string name) => Value(e, name) is { ValueKind: JsonValueKind.Number } v ? v.GetDouble() : null;
    static long? Long(JsonElement e, string name) => Number(e, name) is { } v ? (long)v : null;
    static int? Kelvin(double? k) => k > 0 ? (int)Math.Round(k.Value - 273.15) : null;

    static List<DiskFacts> FromSysfs()
    {
        var list = new List<DiskFacts>();
        try
        {
            foreach (var dir in Directory.GetDirectories("/sys/block"))
            {
                string name = Path.GetFileName(dir);
                if (!Directory.Exists(dir + "/device")) continue; // loop, zram, device-mapper
                string Line(string f) { try { return File.ReadAllText(Path.Combine(dir, f)).Trim(); } catch { return ""; } }
                if (!long.TryParse(Line("size"), out long sectors) || sectors * 512 < 1L << 30 || name.StartsWith("sr", StringComparison.Ordinal)) continue;
                bool nvme = name.StartsWith("nvme", StringComparison.Ordinal);
                list.Add(new DiskFacts { Name = Line("device/model") is { Length: > 0 } m ? m : name, Size = sectors * 512, Kind = Line("queue/rotational") == "0" ? "SSD" : "HDD", Bus = nvme ? "NVMe" : "" });
            }
        }
        catch { }
        return list;
    }

    static DiskInfo Describe(DiskFacts d)
    {
        const string unknown = "—";
        return new DiskInfo
        {
            Name = d.Name.Length > 0 ? d.Name : "Disk",
            TypeText = (d.Kind + " " + d.Bus).Trim() + "  ·  " + Util.Size(d.Size),
            HealthText = d.Healthy == true ? L.T("سالم") : d.Healthy == false ? L.T("هشدار") : L.T("نامشخص"),
            HealthBrush = d.Healthy == true ? Brushes2.Good : d.Healthy == false ? Brushes2.Bad : Brushes2.Sub,
            TempText = d.Celsius is { } c ? "\u200E" + c + " °C\u200E" : unknown,
            HoursText = d.Hours is { } h ? h.ToString("N0") + L.T(" ساعت") : unknown,
            LifeText = d.LifeLeft is { } l ? l + "%" : unknown,
            LifePercent = d.LifeLeft ?? 0,
            LifeBrush = d.LifeLeft is not { } life ? Brushes2.Sub : life >= 50 ? Brushes2.Good : life >= 20 ? Brushes2.Warn : Brushes2.Bad,
        };
    }
}
