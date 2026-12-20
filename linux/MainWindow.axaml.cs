using Avalonia.Controls;
using Avalonia.Interactivity;
using DiskPilot.Core;

namespace DiskPilot;

public partial class MainWindow : Window
{
    public static MainWindow Instance { get; private set; }
    readonly bool _ready;
    bool _replacing;

    public MainWindow() : this(null) { }

    public MainWindow(string startPage)
    {
        Instance = this;
        FlowDirection = L.Flow;
        InitializeComponent();

        LangBox.ItemsSource = L.Languages;
        LangBox.SelectedItem = L.Current;
        AdminIcon.Brush = Util.CanElevate ? Brushes2.Good : Brushes2.Warn;
        AdminText.Text = Util.IsRoot ? L.T("دسترسی ادمین فعال است") : L.T("حالت کاربر عادی");
        AdminHint.Text = Util.IsRoot ? L.T("همهٔ امکانات در دسترس است.")
            : Util.CanElevate ? L.T("برای فایل‌های سیستمی، خود سیستم هنگام نیاز رمزتان را می‌پرسد.")
            : L.T("برنامهٔ pkexec پیدا نشد؛ موارد سیستمی در دسترس نیستند.");
        _ready = true;
        (startPage == "settings" ? NavSettings : NavHome).IsChecked = true;
    }

    void Nav_Changed(object sender, RoutedEventArgs e)
    {
        if (!_ready || sender is not RadioButton { IsChecked: true }) return;
        PageHome.IsVisible = sender == NavHome;
        PageAnalyze.IsVisible = sender == NavAnalyze;
        PageClean.IsVisible = sender == NavClean;
        PageDupes.IsVisible = sender == NavDupes;
        PageDev.IsVisible = sender == NavDev;
        PageApps.IsVisible = sender == NavApps;
        PageMove.IsVisible = sender == NavMove;
        PageBoost.IsVisible = sender == NavBoost;
        PageSettings.IsVisible = sender == NavSettings;

        if (sender == NavHome) PageHome.Refresh();
        else if (sender == NavAnalyze) PageAnalyze.EnsureLoaded();
        else if (sender == NavClean) PageClean.EnsureLoaded();
        else if (sender == NavDupes) PageDupes.EnsureLoaded();
        else if (sender == NavDev) PageDev.EnsureLoaded();
        else if (sender == NavApps) PageApps.EnsureLoaded();
        else if (sender == NavMove) PageMove.EnsureLoaded();
        else if (sender == NavBoost) PageBoost.EnsureLoaded();
        else if (sender == NavSettings) PageSettings.Refresh();
    }

    /// <summary>Opens a page by the name used in its navigation button ("home", "chart", "trash" …).</summary>
    public void Go(string page)
    {
        foreach (var b in new[] { NavHome, NavAnalyze, NavClean, NavDupes, NavDev, NavApps, NavMove, NavBoost, NavSettings })
            if ((string)b.Tag == page) b.IsChecked = true;
    }

    /// <summary>Jumps to the analyzer and starts scanning a drive (used by the dashboard cards).</summary>
    public void AnalyzeDrive(string root)
    {
        Go("chart");
        PageAnalyze.StartScan(root);
    }

    public void GoClean()
    {
        Go("trash");
        PageClean.StartScan();
    }

    /// <summary>Switching language rebuilds the window, so every text and the layout direction are re-created.</summary>
    void Lang_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || LangBox.SelectedItem is not Lang lang || lang == L.Current) return;
        L.Set(lang);
        Rebuild(null);
    }

    /// <summary>Recreates the window so a new language or theme applies to every text and colour.</summary>
    public void Rebuild(string startPage)
    {
        var next = new MainWindow(startPage) { WindowStartupLocation = WindowStartupLocation.Manual, Position = Position, Width = Width, Height = Height, WindowState = WindowState };
        next.Show();
        _replacing = true;
        Close();
    }

    /// <summary>With background monitoring on, closing the window only hides it; the monitor keeps the app alive.</summary>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_replacing || e.CloseReason is WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown) return;
        if (Watch.Enabled)
        {
            e.Cancel = true;
            Hide();
            Watch.TellHidden();
        }
        else App.Quit();
    }

    /// <summary>Brings the window back, optionally on the cleanup page.</summary>
    public static void Reveal(string page)
    {
        if (Instance is not { } w) return;
        w.Show();
        if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
        w.Activate();
        if (page == "clean") w.GoClean();
    }

    async void About_Click(object sender, RoutedEventArgs e) => await new AboutWindow().ShowDialog(this);
}
