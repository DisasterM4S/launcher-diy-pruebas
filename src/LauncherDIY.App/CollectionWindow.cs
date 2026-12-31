using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// The name of a collection and the games it has.
internal sealed class CollectionWindow : Window
{
    private readonly TextBox nameBox = new() { Padding = new Thickness(9, 7, 9, 7), MaxLength = 40 };
    private readonly TextBlock warning = Text("", 13, "WarningBrush", margin: new Thickness(0, 9, 0, 0));
    private readonly List<(Guid Id, CheckBox Box)> boxes = [];

    // Taken: the names of the others.
    public CollectionWindow(string? name, IReadOnlyList<GameRow> games, IReadOnlySet<Guid> inside, IReadOnlyList<string> taken)
    {
        Title = name is null ? "Nueva colección" : "Editar colección";
        (Width, SizeToContent, ResizeMode, ShowInTaskbar, WindowStartupLocation) = (520, SizeToContent.Height, ResizeMode.NoResize, false, WindowStartupLocation.CenterOwner);
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        SourceInitialized += (_, _) => WindowAppearance.ApplyDarkCaption(this);
        var all = new StackPanel { Margin = new Thickness(23, 18, 23, 20) };
        all.Children.Add(Text("¿Cómo se llama?", 19, "TextBrush", FontWeights.SemiBold, new Thickness(0, 0, 0, 9)));
        nameBox.Text = name ?? "";
        AutomationProperties.SetName(nameBox, "Nombre de la colección");
        foreach (var (property, brush) in new[] { (BackgroundProperty, "SurfaceBrush"), (ForegroundProperty, "TextBrush"), (BorderBrushProperty, "LineBrush"), (TextBox.CaretBrushProperty, "TextBrush") }) nameBox.SetResourceReference(property, brush);
        all.Children.Add(nameBox);
        var ideas = new[] { "Nuzlockes", "Pendientes", "Con amigos", "Terminados" }.Where(idea => !taken.Contains(idea, StringComparer.CurrentCultureIgnoreCase)).ToList();
        if (name is null && ideas.Count > 0)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            foreach (var idea in ideas)
            {
                var use = new Button { Content = idea, Padding = new Thickness(10, 3, 10, 4), MinHeight = 0, FontSize = 13, Margin = new Thickness(0, 0, 6, 0) };
                use.Click += (_, _) => nameBox.Text = idea;
                row.Children.Add(use);
            }
            all.Children.Add(row);
        }
        all.Children.Add(Text("¿Qué juegos tiene?", 15, "TextBrush", FontWeights.SemiBold, new Thickness(0, 17, 0, 6)));
        var list = new StackPanel { Margin = new Thickness(12, 7, 8, 7) };
        foreach (var game in games)
        {
            var words = new TextBlock { Text = game.Name, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(5, 0, 0, 1), ToolTip = game.Name };
            words.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            var console = Text("  ·  " + game.View.Name, 12.5, "MutedBrush");
            var box = new CheckBox { Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { words, console } }, IsChecked = inside.Contains(game.Entry.Id), VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 5, 0, 5) };
            (words.MaxWidth, words.VerticalAlignment, console.VerticalAlignment) = (280, VerticalAlignment.Center, VerticalAlignment.Center);
            AutomationProperties.SetName(box, $"{game.Name}, {game.View.Name}");
            boxes.Add((game.Entry.Id, box));
            list.Children.Add(box);
        }
        var frame = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Child = new ScrollViewer { Content = list, MaxHeight = 290, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false } };
        frame.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
        frame.SetResourceReference(Border.BorderBrushProperty, "LineBrush");
        all.Children.Add(frame);
        warning.Visibility = Visibility.Collapsed;
        AutomationProperties.SetLiveSetting(warning, AutomationLiveSetting.Assertive);
        all.Children.Add(warning);
        var save = new Button { Content = "_Guardar", IsDefault = true, Style = (Style)Application.Current.FindResource("PrimaryButton") };
        save.Click += (_, _) =>
        {
            var problem = Chosen.Length == 0 ? "Ponle un nombre." : taken.Contains(Chosen, StringComparer.CurrentCultureIgnoreCase) ? $"Ya tienes otra que se llama «{Chosen}»." : Games.Count == 0 ? "Elige al menos un juego." : null;
            if (problem is null)
            {
                DialogResult = true;
                return;
            }
            (warning.Text, warning.Visibility) = (problem, Visibility.Visible);
        };
        all.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 17, 0, 0), Children = { new Button { Content = "_Cancelar", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) }, save } });
        Content = all;
        Loaded += (_, _) => { nameBox.Focus(); nameBox.SelectAll(); };
    }

    public string Chosen => LibraryState.CollectionName(nameBox.Text);
    public IReadOnlySet<Guid> Games => boxes.Where(game => game.Box.IsChecked == true).Select(game => game.Id).ToHashSet();
}
