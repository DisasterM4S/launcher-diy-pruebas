using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// "Novedades": what each version brought (AppChangelog), newest first. The versions the player had not seen yet are
// marked, and the window opens by itself the first time a new version starts.
public sealed class ChangelogWindow : Window
{
    private static readonly Brush NewBrush = Frozen("#BFEAA9");
    private static readonly Brush ChangedBrush = Frozen("#9CC8F5");
    private static readonly Brush FixedBrush = Frozen("#F5BC8B");

    public ChangelogWindow(Version current, IReadOnlyCollection<Version> unseen)
    {
        Title = "Novedades de Launcher DIY";
        Width = 640;
        Height = 680;
        MinWidth = 460;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        SourceInitialized += (_, _) => WindowAppearance.ApplyDarkCaption(this);
        Background = Brush("CanvasBrush");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        Language = System.Windows.Markup.XmlLanguage.GetLanguage("es-ES");
        try
        {
            Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/Mascota.ico"));
        }
        catch (Exception error) when (error is System.IO.IOException or UriFormatException or NotSupportedException)
        {
        }

        var list = new StackPanel { Margin = new Thickness(23, 0, 23, 12) };
        foreach (var entry in AppChangelog.Entries)
            list.Children.Add(VersionCard(entry, entry.Version == current, unseen.Contains(entry.Version)));

        var header = new StackPanel { Margin = new Thickness(23, 20, 23, 14) };
        header.Children.Add(new TextBlock
        {
            Text = "Novedades",
            FontSize = 22,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("TextBrush"),
        });
        header.Children.Add(new TextBlock
        {
            Text = unseen.Count > 0
                ? $"Tienes la versión {current.ToString(3)}. Lo marcado es nuevo desde la última vez que abriste Launcher DIY."
                : $"Tienes la versión {current.ToString(3)}. Esto es lo que ha traído cada versión.",
            Foreground = Brush("MutedBrush"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 8),
        });
        var legend = new WrapPanel();
        legend.Children.Add(Pill("Nuevo", NewBrush));
        legend.Children.Add(Pill("Cambiado", ChangedBrush));
        legend.Children.Add(Pill("Arreglado", FixedBrush));
        header.Children.Add(legend);

        var close = new Button
        {
            Content = "_Cerrar",
            IsCancel = true,
            IsDefault = true,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(23, 10, 23, 18),
            Style = (Style)Application.Current.FindResource("PrimaryButton"),
        };
        close.Click += (_, _) => Close();

        var root = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(close, Dock.Bottom);
        root.Children.Add(header);
        root.Children.Add(close);
        root.Children.Add(new ScrollViewer
        {
            Content = list,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        });
        Content = root;
    }

    private static Border VersionCard(AppChangelog.Entry entry, bool current, bool unseen)
    {
        var panel = new StackPanel();
        var title = new TextBlock
        {
            Text = $"Versión {entry.Version.ToString(3)}" + (current ? " · la tuya" : "") + (unseen && !current ? " · nueva para ti" : ""),
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("TextBrush"),
            Margin = new Thickness(0, 0, 0, 6),
        };
        panel.Children.Add(title);
        foreach (var change in entry.Changes)
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            var (label, brush) = change.Kind switch
            {
                AppChangelog.Kind.Nuevo => ("Nuevo", NewBrush),
                AppChangelog.Kind.Cambiado => ("Cambiado", ChangedBrush),
                _ => ("Arreglado", FixedBrush),
            };
            var pill = Pill(label, brush);
            pill.Width = 84;
            pill.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(pill, Dock.Left);
            row.Children.Add(pill);
            row.Children.Add(new TextBlock
            {
                Text = change.Text,
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brush("TextBrush"),
                Margin = new Thickness(4, 1, 0, 0),
            });
            panel.Children.Add(row);
        }
        return new Border
        {
            Child = panel,
            Background = Brush("SurfaceBrush"),
            BorderBrush = unseen ? NewBrush : Brush("LineBrush"),
            BorderThickness = unseen ? new Thickness(3, 1, 1, 1) : new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 11, 14, 11),
            Margin = new Thickness(0, 0, 0, 10),
        };
    }

    private static Border Pill(string text, Brush brush) => new()
    {
        Child = new TextBlock
        {
            Text = text,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("AccentTextBrush"),
            HorizontalAlignment = HorizontalAlignment.Center,
        },
        Background = brush,
        CornerRadius = new CornerRadius(9),
        Padding = new Thickness(8, 1, 8, 2),
        Margin = new Thickness(0, 0, 8, 0),
    };

    private static Brush Brush(string key) => (Brush)Application.Current.FindResource(key);

    private static Brush Frozen(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }
}
