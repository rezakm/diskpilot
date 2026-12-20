using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using DiskPilot.Core;

namespace DiskPilot;

public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        FlowDirection = L.Flow;
        InitializeComponent();
        VersionText.Text = L.T("نسخهٔ ") + Contact.Version;
        AuthorText.Text = Contact.Author;
        RepoButton.ToolTip = Contact.RepoUrl;
        LicenseText.Text = Contact.License;
        LicenseLink.ToolTip = Contact.LicenseUrl;
    }

    void Repo_Click(object sender, RoutedEventArgs e) => Open(Contact.RepoUrl);
    void License_Click(object sender, RoutedEventArgs e) => Open(Contact.LicenseUrl);

    static void Open(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { /* no browser is registered */ }
    }

    void Feedback_Click(object sender, RoutedEventArgs e)
    {
        if (Contact.SendFeedback()) return;
        if (Util.Ask(L.T("برنامهٔ ایمیلی روی این سیستم پیدا نشد.\nآدرس سازنده در کلیپ‌بورد کپی شود تا خودتان ایمیل بفرستید؟")))
            Contact.CopyAddress();
    }

    void Template_Click(object sender, RoutedEventArgs e)
    {
        try { Util.OpenInExplorer(L.ExportTemplate()); }
        catch (System.Exception ex) { Util.Warn(L.T("فایل نمونه ساخته نشد:\n") + ex.Message); }
    }

    void Close_Click(object sender, RoutedEventArgs e) => Close();

    void Drag_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
    }
}
