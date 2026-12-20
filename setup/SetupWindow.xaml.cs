using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;

namespace DiskPilotSetup;

public partial class SetupWindow : Window
{
    bool _done;

    public SetupWindow()
    {
        FlowDirection = Installer.Persian ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        InitializeComponent();

        bool update = File.Exists(Path.Combine(Installer.InstallDir, "DiskPilot.exe"));
        VersionText.Text = Installer.T("نسخهٔ ", "Version ") + Installer.Version;
        IntroText.Text = Installer.T(
            "تحلیل فضای دیسک، پاک‌سازی فایل‌های زائد و افزایش کارایی ویندوز. نصب فقط برای حساب کاربری شما انجام می‌شود و به دسترسی ادمین نیاز ندارد.",
            "Disk space analysis, junk cleanup and Windows performance tools. Installs for your user account only; no administrator rights are needed.");
        PathLabel.Text = Installer.T("محل نصب", "Install location");
        PathText.Text = Installer.InstallDir;
        DesktopCheck.Content = Installer.T("ساخت شورتکات روی دسکتاپ", "Create a desktop shortcut");
        RunCheck.Content = Installer.T("اجرای DiskPilot بعد از نصب", "Start DiskPilot after installing");
        InstallBtn.Content = update ? Installer.T("به‌روزرسانی نسخهٔ نصب‌شده", "Update the installed version") : Installer.T("نصب", "Install");
        CloseBtn.Content = Installer.T("انصراف", "Cancel");
    }

    async void Install_Click(object sender, RoutedEventArgs e)
    {
        if (_done)
        {
            if (RunCheck.IsChecked == true) Installer.Launch();
            Close();
            return;
        }

        InstallBtn.IsEnabled = CloseBtn.IsEnabled = false;
        bool desktop = DesktopCheck.IsChecked == true;
        try { await Task.Run(() => Installer.Install(desktop)); }
        catch (Exception ex)
        {
            StatusText.Foreground = System.Windows.Media.Brushes.Salmon;
            StatusText.Text = Installer.T("نصب انجام نشد: ", "Installation failed: ") + ex.Message;
            StatusText.Visibility = Visibility.Visible;
            InstallBtn.IsEnabled = CloseBtn.IsEnabled = true;
            return;
        }

        _done = true;
        StatusText.Text = Installer.T("DiskPilot نصب شد. از منوی Start هم در دسترس است.", "DiskPilot is installed. You can also find it in the Start menu.");
        StatusText.Visibility = Visibility.Visible;
        DesktopCheck.IsEnabled = false;
        InstallBtn.Content = Installer.T("پایان", "Finish");
        InstallBtn.IsEnabled = true;
        CloseBtn.Visibility = Visibility.Collapsed;
    }

    void Close_Click(object sender, RoutedEventArgs e) => Close();

    void Drag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        Application.Current.Shutdown();
    }
}
