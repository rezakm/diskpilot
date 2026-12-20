using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using DiskPilot.Core;
using DiskPilot.Pages;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(DiskPilot.Tests.TestApp))]

namespace DiskPilot.Tests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>Drives the real window without a screen. Set DISKPILOT_SHOTS to a folder to keep pictures of every page.</summary>
public class UiTests : IDisposable
{
    static readonly string[] PageNames = { "home", "chart", "trash", "copy", "code", "apps", "move", "gauge", "settings" };
    static readonly string Shots = Environment.GetEnvironmentVariable("DISKPILOT_SHOTS");
    readonly Sandbox _s = new();
    readonly List<string> _asked = new();

    public UiTests()
    {
        Dialogs.Answer = (text, _) => { _asked.Add(text); return true; };
        SampleFiles();
    }

    public void Dispose()
    {
        Dialogs.Answer = null;
        MainWindow.Instance?.Hide();
        _s.Dispose();
    }

    void SampleFiles()
    {
        _s.File("Videos/holiday.mp4", 60 * 1024, 1, 200);
        _s.File("Videos/copy of holiday.mp4", 60 * 1024, 1, 20);
        _s.File("Documents/پایان‌نامه.pdf", 12 * 1024, 2);
        _s.File("Downloads/image.iso", 80 * 1024, 3, 90);
        _s.File("code/web/package.json", 1, 4, 200);
        _s.File("code/web/node_modules/lib/index.js", 24 * 1024, 5);
        _s.File(".cache/thumbnails/large/a.png", 3 * 1024, 6);
        _s.File(".cache/pip/wheels/a.whl", 9 * 1024, 7);
        _s.File(".cache/mozilla/firefox/x.default/cache2/entries/A", 14 * 1024, 8);
        _s.File(".cache/uv/archive/pkg", 11 * 1024, 9);
    }

    static async Task Until(Func<bool> done, int seconds = 90)
    {
        var end = DateTime.UtcNow.AddSeconds(seconds);
        while (!done())
        {
            Assert.True(DateTime.UtcNow < end, "timed out");
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20);
        }
        Dispatcher.UIThread.RunJobs();
    }

    static void Click(Button b)
    {
        Assert.True(b.IsEffectivelyEnabled, "button is disabled: " + b.Content);
        b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    static void Shot(Window w, string name)
    {
        Dispatcher.UIThread.RunJobs();
        using var frame = w.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (string.IsNullOrEmpty(Shots)) return;
        Directory.CreateDirectory(Shots);
        frame.Save(Path.Combine(Shots, name + ".png"));
    }

    MainWindow Open(string lang, bool light = false, int width = 1220)
    {
        L.Set(L.Languages.Single(l => l.Code == lang), false);
        AppTheme.Apply(light);
        var w = new MainWindow { Width = width, Height = 780 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        return w;
    }

    static async Task Settle(MainWindow w, string page)
    {
        w.Go(page);
        if (page == "apps") await Until(() => w.PageApps.AppList.ItemsSource != null);
        if (page == "move") await Until(() => w.PageMove.ItemList.ItemCount > 0 && w.PageMove.ItemList.Items.Cast<MoveItem>().All(i => !i.Busy));
        if (page == "gauge") await Until(() => w.PageBoost.DiskList.ItemsSource != null && w.PageBoost.StartupList.ItemsSource != null && w.PageBoost.PowerHint.Text?.Length > 0);
        if (page == "trash") await Until(() => w.PageClean.ScheduleBox.SelectedItem != null);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaTheory]
    [InlineData("en", false)]
    [InlineData("fa", false)]
    [InlineData("es", true)]
    [InlineData("tr", true)]
    public async Task Every_page_opens_and_nothing_is_cut_off(string lang, bool light)
    {
        var w = Open(lang, light, 1000); // the smallest allowed width is where long translations break
        Assert.Equal(lang == "fa", w.FlowDirection == Avalonia.Media.FlowDirection.RightToLeft);
        foreach (var page in PageNames)
        {
            await Settle(w, page);
            Shot(w, $"{lang}-{page}");
            foreach (var b in w.GetVisualDescendants().OfType<Control>().Where(c => c is Button or RadioButton or CheckBox && c.IsEffectivelyVisible && c.Bounds.Width > 0))
                foreach (var t in b.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)))
                    Assert.True(t.TextLayout.WidthIncludingTrailingWhitespace <= t.Bounds.Width + 1.5, $"{lang}/{page}: text is cut off: {t.Text}");
            // toolbars and headings must not run over the edge of the window
            foreach (var c in w.GetVisualDescendants().OfType<Control>().Where(c => c is Button or ComboBox or TextBox or RadioButton && c.IsEffectivelyVisible && c.Bounds.Width > 0))
                if (c.TranslatePoint(default, w) is { } p && c.TranslatePoint(new Point(c.Bounds.Width, 0), w) is { } q)
                    Assert.True(Math.Min(p.X, q.X) >= -1 && Math.Max(p.X, q.X) <= w.ClientSize.Width + 1, $"{lang}/{page}: outside the window: {c.Name} {(c as ContentControl)?.Content}");
        }
        w.Hide();
    }

    [AvaloniaFact]
    public async Task Analyzing_a_folder_fills_every_view()
    {
        var w = Open("en");
        w.AnalyzeDrive(_s.Home);
        var p = w.PageAnalyze;
        await Until(() => p.FolderList.IsVisible);
        var rows = p.FolderList.Items.Cast<NodeRow>().ToList();
        Assert.Equal("Videos", rows[0].Name);
        Assert.Equal(100, rows[0].Percent);
        Shot(w, "analyze-folders");

        p.ViewFiles.IsChecked = true;
        Assert.Contains(p.FileList.Items.Cast<FileRow>(), f => f.Name == "image.iso");
        Shot(w, "analyze-files");
        Assert.False(p.FolderList.IsVisible);
        p.ViewFolders.IsChecked = true;
        Assert.True(p.FolderList.IsVisible && !p.FileList.IsVisible);
        p.ViewMap.IsChecked = true;
        Assert.True(p.Map.IsVisible && !p.FolderList.IsVisible);
        Shot(w, "analyze-map");

        // a second scan is compared with the first
        _s.File("Videos/new.mkv", 70 * 1024, 11);
        Click(p.ScanBtn);
        await Until(() => p.ScanBtn.IsEnabled);
        p.ViewChanges.IsChecked = true;
        var change = Assert.Single(p.FolderList.Items.Cast<NodeRow>());
        Assert.EndsWith("/Videos", change.Name);
        Assert.Contains("70 MB", change.RecentText);
        Shot(w, "analyze-changes");
    }

    [AvaloniaFact]
    public async Task Cleaning_removes_only_what_is_ticked()
    {
        var w = Open("en");
        await Settle(w, "trash");
        var p = w.PageClean;
        Click(p.ScanBtn);
        await Until(() => p.ScanBtn.IsEnabled);
        Shot(w, "clean-scanned");

        // the rules for /tmp and system files look at the real computer, so they stay unticked here
        var rules = p.RuleList.Items.Cast<JunkRule>().ToList();
        foreach (var r in rules) r.Checked = r.Paths.Any(x => x.Template is "$CACHE/thumbnails" or "$CACHE/pip");
        Click(p.CleanBtn);
        await Until(() => p.ScanBtn.IsEnabled);
        Assert.Contains("12 MB", _asked[0]);
        Assert.Contains("pip", _asked[0]);
        Assert.Contains("12 MB", p.StatusText.Text);
        Assert.False(_s.Exists(".cache/thumbnails/large") || _s.Exists(".cache/pip/wheels"));
        Assert.True(_s.Exists(".cache/uv/archive/pkg") && _s.Exists("Documents/پایان‌نامه.pdf"));
        Assert.Equal(2, OpLog.Read(10).Count);

        await Settle(w, "settings");
        Assert.Equal(2, w.PageSettings.LogList.ItemCount);
        Shot(w, "settings-log");
    }

    [AvaloniaFact]
    public async Task Duplicates_keep_one_copy_even_when_all_are_ticked()
    {
        var w = Open("en");
        await Settle(w, "copy");
        var p = w.PageDupes;
        Click(p.ScanBtn);
        await Until(() => p.ScanBtn.IsEnabled);
        var g = Assert.Single(p.GroupList.Items.Cast<DupGroup>());
        Shot(w, "dupes");
        foreach (var f in g.Files) f.Checked = true;
        Click(p.DeleteBtn);
        await Until(() => p.StatusText.Text!.Contains("trash"));
        Assert.Single(Directory.GetFiles(_s.Home + "/Videos"));
        Assert.Single(Directory.GetFiles(Dirs.Data + "/Trash/files"));
    }

    [AvaloniaFact]
    public async Task Project_folders_can_be_deleted()
    {
        var w = Open("en");
        await Settle(w, "code");
        var p = w.PageDev;
        p.AgeBox.SelectedIndex = 0;
        Click(p.ScanBtn);
        await Until(() => p.ScanBtn.IsEnabled);
        var item = Assert.Single(p.ItemList.Items.Cast<DevItem>());
        Shot(w, "projects");
        item.Checked = true;
        Click(p.DeleteBtn);
        await Until(() => !_s.Exists("code/web/node_modules") && p.StatusText.Text!.Contains("24 MB"));
        Assert.True(_s.Exists("code/web/package.json"));
    }

    [AvaloniaFact]
    public async Task A_cache_moves_to_another_drive_and_back()
    {
        var w = Open("en");
        await Settle(w, "move");
        var p = w.PageMove;
        p.TargetBox.Text = _s.OtherDrive;
        var uv = p.ItemList.Items.Cast<MoveItem>().Single(i => i.Key == "uv-cache");
        Button Row(string text) => p.ItemList.GetVisualDescendants().OfType<Button>().Single(b => b.DataContext == uv && (string)b.Content == text);

        Click(Row("Move"));
        await Until(() => uv.Moved && !uv.Busy);
        Assert.True(Util.IsLink(Dirs.Cache + "/uv") && _s.Exists(".cache/uv/archive/pkg"));
        Dispatcher.UIThread.RunJobs();
        Shot(w, "move-done");
        Click(Row("Restore"));
        await Until(() => !uv.Moved && !uv.Busy);
        Assert.False(Util.IsLink(Dirs.Cache + "/uv"));
        Assert.True(_s.Exists(".cache/uv/archive/pkg"));
        Assert.Equal(2, _asked.Count);
    }

    [AvaloniaFact]
    public void Language_and_theme_changes_rebuild_the_window()
    {
        var w = Open("en");
        w.LangBox.SelectedItem = L.Languages.Single(l => l.Code == "fa");
        Dispatcher.UIThread.RunJobs();
        Assert.NotSame(w, MainWindow.Instance);
        Assert.Equal(Avalonia.Media.FlowDirection.RightToLeft, MainWindow.Instance.FlowDirection);
        Assert.Equal("fa", Settings.Get("Lang"));

        MainWindow.Instance.Go("settings");
        MainWindow.Instance.PageSettings.LightBtn.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(AppTheme.Light);
        Assert.True(MainWindow.Instance.PageSettings.IsVisible);
        Shot(MainWindow.Instance, "fa-settings-light");
        MainWindow.Instance.PageSettings.DarkBtn.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.False(AppTheme.Light);
    }

    [AvaloniaTheory]
    [InlineData("en")]
    [InlineData("fa")]
    [InlineData("es")]
    [InlineData("tr")]
    public void About_window_fits(string lang)
    {
        L.Set(L.Languages.Single(l => l.Code == lang), false);
        AppTheme.Apply(false);
        var w = new AboutWindow();
        w.Show();
        Shot(w, lang + "-about");
        w.Close();
    }
}
