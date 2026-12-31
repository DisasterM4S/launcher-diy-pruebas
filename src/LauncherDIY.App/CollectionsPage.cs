using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// The groups of games of the player, whatever console they are of.
internal sealed class CollectionsPage : UserControl
{
    public sealed record Collection(string Name, IReadOnlyList<GameRow> Games);

    private readonly Func<IReadOnlyList<Collection>> read;
    private readonly DataTemplate cover;
    private readonly bool readOnly;
    private readonly StackPanel body = new() { Margin = new Thickness(0, 0, 10, 10) };

    public CollectionsPage(Func<IReadOnlyList<Collection>> read, DataTemplate cover, bool readOnly)
    {
        (this.read, this.cover, this.readOnly) = (read, cover, readOnly);
        AutomationProperties.SetName(this, "Colecciones");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        var create = new Button { Content = "+  _Nueva colección", VerticalAlignment = VerticalAlignment.Center, IsEnabled = !readOnly, Style = (Style)Application.Current.FindResource("PrimaryButton") };
        AutomationProperties.SetName(create, "Nueva colección");
        create.Click += (_, _) => EditRequested?.Invoke(null);
        (Content, var back) = Pieces.Page("Colecciones", Color.FromRgb(0x4A, 0x36, 0x5E), body, create);
        back.Click += (_, _) => BackRequested?.Invoke();
        Loaded += (_, _) => back.Focus();
        Refresh();
    }

    public event Action? BackRequested;
    public event Action<GameRow>? GameRequested;
    // Its name, or nothing for a new one.
    public event Action<string?>? EditRequested;
    public event Action<string>? RemoveRequested;

    public void Refresh()
    {
        body.Children.Clear();
        var all = read();
        if (all.Count == 0) body.Children.Add(Empty("Aún no tienes ninguna. Júntalos como quieras: tus Nuzlockes, los pendientes, los que juegas con amigos… Un juego puede estar en varias, y cada una sale también como una fila del modo sofá."));
        foreach (var (name, games) in all)
        {
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom };
            void Add(string words, Action go)
            {
                var button = new Button { Content = words, IsEnabled = !readOnly, Style = (Style)Application.Current.FindResource("QuietButton"), Padding = new Thickness(10, 4, 10, 5), MinHeight = 0 };
                AutomationProperties.SetName(button, $"{words} {name}");
                button.Click += (_, _) => go();
                actions.Children.Add(button);
            }
            Add("Editar", () => EditRequested?.Invoke(name));
            Add("Borrar", () => RemoveRequested?.Invoke(name));
            DockPanel.SetDock(actions, Dock.Right);
            var count = Text(games.Count == 1 ? "1 juego" : $"{games.Count} juegos", 12.5, "MutedBrush", margin: new Thickness(9, 0, 0, 7));
            count.VerticalAlignment = VerticalAlignment.Bottom;
            var title = Heading(name);
            body.Children.Add(new DockPanel { Margin = new Thickness(0, 4, 0, 0), Children = { actions, new StackPanel { Orientation = Orientation.Horizontal, Children = { title, count } } } });
            var covers = new CardsPanel { MinimumCard = 128, MaximumCard = 168, Margin = new Thickness(-2, 0, -4, 6) };
            foreach (var row in games)
            {
                var card = Pieces.Cover(row, cover, game => GameRequested?.Invoke(game));
                // The boxes of each console have their own shape: they stand on the same shelf.
                card.VerticalAlignment = VerticalAlignment.Bottom;
                covers.Children.Add(card);
            }
            body.Children.Add(covers);
        }
    }
}
