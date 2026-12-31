using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// The questions and notices of the app, with its own look: also with the keyboard and the controller.
internal sealed class Dialog : Window
{
    private Dialog(Window? owner, string title, string question, string? detail, string yes, string? no, bool careful)
    {
        Title = title;
        (Width, SizeToContent, MaxHeight, ResizeMode, ShowInTaskbar) = (480, SizeToContent.Height, 620, ResizeMode.NoResize, owner is null);
        // A window that is not on the screen cannot own another.
        if (owner is { IsLoaded: true }) Owner = owner;
        WindowStartupLocation = Owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        SourceInitialized += (_, _) => WindowAppearance.ApplyDarkCaption(this);

        var words = Text(question, 18, "TextBrush", FontWeights.SemiBold);
        AutomationProperties.SetHeadingLevel(words, AutomationHeadingLevel.Level1);
        var accept = new Button { Content = yes, MinWidth = 96, IsDefault = !careful, IsCancel = no is null, Style = (Style)FindResource("PrimaryButton") };
        accept.Click += (_, _) => DialogResult = true;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        if (no is not null) buttons.Children.Add(new Button { Content = no, MinWidth = 96, IsCancel = true, IsDefault = careful, Margin = new Thickness(0, 0, 8, 0) });
        buttons.Children.Add(accept);

        var page = new DockPanel { Margin = new Thickness(23, 20, 23, 20) };
        DockPanel.SetDock(words, Dock.Top);
        DockPanel.SetDock(buttons, Dock.Bottom);
        page.Children.Add(words);
        page.Children.Add(buttons);
        if (detail is { Length: > 0 })
            page.Children.Add(new ScrollViewer { Content = Text(detail, 13.5, "MutedBrush"), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 9, 0, 0), Focusable = false });
        Content = page;
        Loaded += (_, _) => (careful ? (Button)buttons.Children[0] : accept).Focus();
    }

    // Careful: Enter does not accept, because what follows cannot be undone from here.
    public static bool Yes(DependencyObject? from, string title, string question, string? detail = null, string yes = "_Sí", string no = "_Cancelar", bool careful = false) =>
        new Dialog(OwnerOf(from), title, question, detail, yes, no, careful).ShowDialog() == true;

    public static void Tell(DependencyObject? from, string title, string words, string? detail = null) =>
        new Dialog(OwnerOf(from), title, words, detail, "_Entendido", null, false).ShowDialog();

    private static Window? OwnerOf(DependencyObject? from) => from as Window ?? (from is null ? null : GetWindow(from));
}
