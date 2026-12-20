using System;
using System.Windows;
using System.Windows.Controls;
using DiskPilot.Core;

namespace DiskPilot;

public partial class MainWindow : Window
{
    public static MainWindow Instance { get; private set; }

    public MainWindow()
    {
        Instance = this;
        FlowDirection = L.Flow;
        InitializeComponent();

        LangBox.ItemsSource = L.Languages;
        LangBox.SelectedItem = L.Current;
        _langReady = true;

        if (Util.IsAdmin)
        {
            AdminText.Text = L.T("دسترسی ادمین فعال است");
            AdminIcon.Foreground = Brushes2.Good;
            AdminHint.Text = L.T("همهٔ امکانات در دسترس است.");
            AdminBtn.Visibility = Visibility.Collapsed;
        }
        else
        {
            AdminText.Text = L.T("حالت کاربر عادی");
            AdminIcon.Foreground = Brushes2.Warn;
            AdminHint.Text = L.T("برای پاک‌سازی فایل‌های سیستمی و برخی ابزارها دسترسی ادمین لازم است.");
        }

        StateChanged += (_, __) =>
            // a maximised chrome-less window overhangs the screen by the resize border
            RootBorder.Padding = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);

        Loaded += (_, __) =>
        {
            if (StartPage == "settings") NavSettings.IsChecked = true;
            else NavHome.IsChecked = true;
        };
    }

    void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (PageHome == null) return;
        PageHome.Visibility = sender == NavHome ? Visibility.Visible : Visibility.Collapsed;
        PageAnalyze.Visibility = sender == NavAnalyze ? Visibility.Visible : Visibility.Collapsed;
        PageClean.Visibility = sender == NavClean ? Visibility.Visible : Visibility.Collapsed;
        PageMove.Visibility = sender == NavMove ? Visibility.Visible : Visibility.Collapsed;
        PageBoost.Visibility = sender == NavBoost ? Visibility.Visible : Visibility.Collapsed;
        PageDupes.Visibility = sender == NavDupes ? Visibility.Visible : Visibility.Collapsed;
        PageDev.Visibility = sender == NavDev ? Visibility.Visible : Visibility.Collapsed;
        PageApps.Visibility = sender == NavApps ? Visibility.Visible : Visibility.Collapsed;
        PageSettings.Visibility = sender == NavSettings ? Visibility.Visible : Visibility.Collapsed;

        if (sender == NavHome) PageHome.Refresh();
        else if (sender == NavDupes) PageDupes.EnsureLoaded();
        else if (sender == NavDev) PageDev.EnsureLoaded();
        else if (sender == NavApps) PageApps.EnsureLoaded();
        else if (sender == NavSettings) PageSettings.Refresh();
        else if (sender == NavMove) PageMove.EnsureLoaded();
        else if (sender == NavBoost) PageBoost.EnsureLoaded();
    }

    /// <summary>Jump to the analyzer and start scanning a drive (used by the dashboard cards).</summary>
    public void AnalyzeDrive(string root)
    {
        NavAnalyze.IsChecked = true;
        PageAnalyze.StartScan(root);
    }

    public void GoClean(bool scan)
    {
        NavClean.IsChecked = true;
        if (scan) PageClean.StartScan();
    }

    public void GoMove() => NavMove.IsChecked = true;
    public void GoBoost() => NavBoost.IsChecked = true;

    bool _langReady;

    /// <summary>Switching language rebuilds the window, so every text and the layout direction are re-created.</summary>
    void Lang_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_langReady || !(LangBox.SelectedItem is Lang lang) || lang == L.Current) return;
        L.Set(lang);
        Rebuild(null);
    }

    /// <summary>Page to open first after the window was rebuilt (null = dashboard).</summary>
    public string StartPage;

    /// <summary>Recreates the window so a new language or theme applies to every text and colour.</summary>
    public void Rebuild(string startPage)
    {
        var next = new MainWindow { Left = Left, Top = Top, Width = Width, Height = Height, WindowState = WindowState, StartPage = startPage };
        Application.Current.MainWindow = next;
        next.Show();
        _replacing = true;
        Close();
    }

    bool _replacing;

    /// <summary>With background monitoring on, closing the window only hides it; the tray icon keeps the app alive.</summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_replacing) return;
        if (Watch.Enabled)
        {
            e.Cancel = true;
            Hide();
            Watch.TellHidden();
        }
        else Application.Current.Shutdown();
    }

    /// <summary>Bring the window back from the tray, optionally on a specific page.</summary>
    public static void Reveal(string page)
    {
        var w = Instance;
        if (w == null) return;
        w.Show();
        if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
        w.Activate();
        if (page == "clean") w.GoClean(true);
    }

    void About_Click(object sender, RoutedEventArgs e) => new AboutWindow { Owner = this }.ShowDialog();
    void Admin_Click(object sender, RoutedEventArgs e) => Util.RestartAsAdmin();
    void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    void Max_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void Close_Click(object sender, RoutedEventArgs e) => Close();
}
