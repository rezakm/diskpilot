using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;

namespace DiskPilot.Core;

/// <summary>
/// Dark / light colour themes. Every themed brush lives in Application.Resources under a fixed key and the
/// XAML refers to it with DynamicResource, so swapping the entries recolours the whole app.
/// </summary>
public static class AppTheme
{
    // key, dark, light (the same palette as the Windows edition)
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
        new[] { "HoverBrush",      "#18FFFFFF", "#12182033" },
        new[] { "SoftBrush",       "#0FFFFFFF", "#0A182033" },
        new[] { "TrackBrush",      "#262F49",   "#E1E6F0" },
        new[] { "DangerTextBrush", "#FFB3C0",   "#B92742" },
    };

    // colours of Fluent's own controls, mapped to ours
    static readonly Dictionary<string, string> Fluent = new()
    {
        ["ComboBoxBackground"] = "CardBrush", ["ComboBoxBackgroundPointerOver"] = "CardBrush", ["ComboBoxBackgroundPressed"] = "CardBrush",
        ["ComboBoxBorderBrush"] = "LineBrush", ["ComboBoxBorderBrushPointerOver"] = "AccentBrush", ["ComboBoxBorderBrushPressed"] = "AccentBrush",
        ["ComboBoxForeground"] = "TextBrush", ["ComboBoxDropDownGlyphForeground"] = "SubBrush",
        ["ComboBoxDropDownBackground"] = "CardHoverBrush", ["ComboBoxDropDownBorderBrush"] = "LineBrush",
        ["TextControlBackground"] = "SoftBrush", ["TextControlBackgroundPointerOver"] = "SoftBrush", ["TextControlBackgroundFocused"] = "SoftBrush",
        ["TextControlBorderBrush"] = "LineBrush", ["TextControlBorderBrushPointerOver"] = "AccentBrush", ["TextControlBorderBrushFocused"] = "AccentBrush",
        ["TextControlForeground"] = "TextBrush", ["TextControlForegroundPointerOver"] = "TextBrush", ["TextControlForegroundFocused"] = "TextBrush",
        ["ToggleSwitchFillOff"] = "TrackBrush", ["ToggleSwitchFillOffPointerOver"] = "TrackBrush", ["ToggleSwitchStrokeOff"] = "LineBrush", ["ToggleSwitchStrokeOffPointerOver"] = "AccentBrush",
        ["ToggleSwitchKnobFillOff"] = "SubBrush", ["ToggleSwitchKnobFillOffPointerOver"] = "SubBrush",
        ["CheckBoxCheckBackgroundStrokeUnchecked"] = "SubBrush", ["CheckBoxCheckBackgroundStrokeUncheckedPointerOver"] = "AccentBrush",
        ["MenuFlyoutPresenterBackground"] = "CardHoverBrush", ["MenuFlyoutPresenterBorderBrush"] = "LineBrush",
        ["ToolTipBackground"] = "CardHoverBrush", ["ToolTipForeground"] = "TextBrush", ["ToolTipBorderBrush"] = "LineBrush",
    };

    public static bool Light { get; private set; }

    /// <summary>Reads the saved choice and applies it. Call once at startup, before any window is created.</summary>
    public static void Load() => Apply(Settings.Get("Theme") == "light");

    public static void Set(bool light)
    {
        Settings.Set("Theme", light ? "light" : "dark");
        Apply(light);
    }

    public static void Apply(bool light)
    {
        Light = light;
        if (Application.Current is not { } app) return;
        app.RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark;
        foreach (var c in Colors) app.Resources[c[0]] = Get(c[0]);
        foreach (var (key, ours) in Fluent) app.Resources[key] = Get(ours);
    }

    /// <summary>A themed brush for code that builds its own colours (safe to use from any thread).</summary>
    public static IBrush Get(string key) => new ImmutableSolidColorBrush(Color.Parse(Colors.First(c => c[0] == key)[Light ? 2 : 1]));
}

/// <summary>Themed status colours used by row / view models.</summary>
public static class Brushes2
{
    public static IBrush Good => AppTheme.Get("GoodBrush");
    public static IBrush Warn => AppTheme.Get("WarnBrush");
    public static IBrush Bad => AppTheme.Get("BadBrush");
    public static IBrush Accent => AppTheme.Get("AccentBrush");
    public static IBrush Sub => AppTheme.Get("SubBrush");
}
