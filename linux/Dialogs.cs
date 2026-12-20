using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using DiskPilot.Core;

namespace DiskPilot;

/// <summary>Message boxes and the folder chooser.</summary>
public static class Dialogs
{
    /// <summary>Lets automated tests answer instead of a person: receives the text and whether it is a question.</summary>
    internal static Func<string, bool, bool> Answer;

    public static Task<bool> Ask(string text) => Show(text, true, "info", Brushes2.Accent);
    public static Task Info(string text) => Show(text, false, "info", Brushes2.Accent);
    public static Task Warn(string text) => Show(text, false, "warn", Brushes2.Warn);

    static async Task<bool> Show(string text, bool question, string icon, IBrush color)
    {
        if (Answer != null) return Answer(text, question);

        bool result = false;
        var w = new Window
        {
            Title = "DiskPilot", Width = 460, SizeToContent = SizeToContent.Height, CanResize = false, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, FlowDirection = L.Flow, Background = AppTheme.Get("PanelBrush"),
        };
        Button Make(string caption, bool value, string style)
        {
            var b = new Button { Content = caption, MinWidth = 96, IsCancel = !value || !question };
            b.Classes.Add("btn");
            if (style != null) b.Classes.Add(style);
            b.Click += (_, _) => { result = value; w.Close(); };
            return b;
        }
        // "No" comes first and has the focus, so a stray Enter never deletes anything
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        if (question)
        {
            buttons.Children.Add(Make(L.T("خیر"), false, null));
            buttons.Children.Add(Make(L.T("بله"), true, "primary"));
        }
        else buttons.Children.Add(Make(L.T("باشه"), true, "primary"));

        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        var mark = new Icon { Kind = icon, Size = 26, Brush = color, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 14, 0) };
        var message = new ScrollViewer { MaxHeight = 420, Content = new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 13.5, LineHeight = 21 } };
        Grid.SetColumn(message, 1);
        body.Children.Add(mark);
        body.Children.Add(message);
        w.Content = new StackPanel { Margin = new Thickness(22, 20), Children = { body, buttons } };
        w.Opened += (_, _) => buttons.Children[0].Focus(NavigationMethod.Tab);

        if (MainWindow.Instance is { IsVisible: true } owner) await w.ShowDialog(owner);
        else
        {
            var closed = new TaskCompletionSource();
            w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            w.Closed += (_, _) => closed.SetResult();
            w.Show();
            await closed.Task;
        }
        return result;
    }

    public static async Task<string> PickFolder(Visual from, string title)
    {
        var storage = TopLevel.GetTopLevel(from)?.StorageProvider;
        if (storage == null) return null;
        var picked = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
        return picked.Count > 0 ? picked[0].TryGetLocalPath()?.TrimEnd('/') is { Length: > 0 } p ? p : "/" : null;
    }

    public static async Task Copy(Visual from, string text)
    {
        if (TopLevel.GetTopLevel(from)?.Clipboard is { } c) await c.SetTextAsync(text);
    }
}
