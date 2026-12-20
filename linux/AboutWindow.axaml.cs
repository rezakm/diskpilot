using Avalonia.Controls;
using Avalonia.Interactivity;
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
        LicenseButton.Content = Contact.License;
        ToolTip.SetTip(RepoButton, Contact.RepoUrl);
        ToolTip.SetTip(LicenseButton, Contact.LicenseUrl);
    }

    void Repo_Click(object sender, RoutedEventArgs e) => Util.Open(Contact.RepoUrl);
    void License_Click(object sender, RoutedEventArgs e) => Util.Open(Contact.LicenseUrl);

    async void Feedback_Click(object sender, RoutedEventArgs e)
    {
        if (Contact.SendFeedback()) return;
        if (await Dialogs.Ask(L.T("برنامهٔ ایمیلی روی این سیستم پیدا نشد.\nآدرس سازنده در کلیپ‌بورد کپی شود تا خودتان ایمیل بفرستید؟")))
            await Dialogs.Copy(this, Contact.Address());
    }

    async void Template_Click(object sender, RoutedEventArgs e)
    {
        try { Util.Reveal(L.ExportTemplate()); }
        catch (Exception ex) { await Dialogs.Warn(L.T("فایل نمونه ساخته نشد:\n") + ex.Message); }
    }

    void Close_Click(object sender, RoutedEventArgs e) => Close();
}
