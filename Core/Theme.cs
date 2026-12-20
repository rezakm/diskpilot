using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace DiskPilot.Core;

/// <summary>
/// Dark / light colour themes. Every themed brush lives in Application.Resources under a fixed key and the
/// XAML refers to it with DynamicResource, so swapping the entries recolours the whole app.
/// </summary>
public static class Theme
{
    const string RegKey = @"Software\DiskPilot";

    // key, dark, light
    static readonly string[][] Colors =
    {
        new[] { "BgBrush",         "#0E1320",   "#F2F4F9" },
        new[] { "PanelBrush",      "#131929",   "#FFFFFF" },
        new[] { "CardBrush",       "#1A2235",   "#FFFFFF" },
        new[] { "CardHoverBrush",  "#222C45",   "#EDF0F7" },
        new[] { "LineBrush",       "#2A3552",   "#D9DFEC" },
        new[] { "TextBrush",       "#E8ECF6",   "#182033" },
        new[] { "SubBrush",        "#8D97B5",   "#5C6883" },
        new[] { "AccentBrush",     "#6D8BFF",   "#4660E6" },
        new[] { "GoodBrush",       "#3DD68C",   "#17935A" },
        new[] { "WarnBrush",       "#FFB547",   "#B86E00" },
        new[] { "BadBrush",        "#FF5C7A",   "#D2334F" },
        new[] { "HoverBrush",      "#18FFFFFF", "#12182033" },   // hover / badge overlay
        new[] { "SoftBrush",       "#0FFFFFFF", "#0A182033" },   // input and inset backgrounds
        new[] { "TrackBrush",      "#262F49",   "#E1E6F0" },     // progress / switch track
        new[] { "ThumbBrush",      "#3A4668",   "#BFC7D8" },     // scroll bar thumb
        new[] { "PopBrush",        "#222C45",   "#FFFFFF" },     // tooltips and menus
        new[] { "DangerTextBrush", "#FFB3C0",   "#B92742" },
    };

    static readonly Dictionary<string, Brush> Current = new Dictionary<string, Brush>();

    public static bool Light { get; private set; }

    /// <summary>Reads the saved choice and applies it. Call once at startup, before any window is created.</summary>
    public static void Load()
    {
        try { using var k = Registry.CurrentUser.OpenSubKey(RegKey); Light = (k?.GetValue("Theme") as string) == "light"; }
        catch { Light = false; }
        Apply();
    }

    public static void Set(bool light)
    {
        Light = light;
        try { using var k = Registry.CurrentUser.CreateSubKey(RegKey); k.SetValue("Theme", light ? "light" : "dark"); } catch { }
        Apply();
    }

    static void Apply()
    {
        var conv = new BrushConverter();
        foreach (var c in Colors)
        {
            var b = (Brush)conv.ConvertFromString(c[Light ? 2 : 1]);
            b.Freeze();
            lock (Current) Current[c[0]] = b;
            if (Application.Current != null) Application.Current.Resources[c[0]] = b;
        }
    }

    /// <summary>A themed brush for code that builds its own colours (safe to call from any thread).</summary>
    public static Brush Get(string key)
    {
        lock (Current)
        {
            if (Current.Count == 0) Apply();
            return Current[key];
        }
    }
}

/// <summary>Themed status colours used by row / view models.</summary>
public static class Brushes2
{
    public static Brush Good => Theme.Get("GoodBrush");
    public static Brush Warn => Theme.Get("WarnBrush");
    public static Brush Bad => Theme.Get("BadBrush");
    public static Brush Accent => Theme.Get("AccentBrush");
    public static Brush Sub => Theme.Get("SubBrush");
}
