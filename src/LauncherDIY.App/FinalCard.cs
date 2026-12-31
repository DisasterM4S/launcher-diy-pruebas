using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// The image that tells a whole run: badge by badge, who won it and who fell on the way, and the team at the end.
internal static class FinalCard
{
    private static readonly CultureInfo Spanish = new("es-ES");

    public static BitmapSource Draw(AzaharRun run, RunView view, RunHall.Entry? ended)
    {
        var page = new UserControl { Width = 1200, FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"), FontSize = 14, UseLayoutRounding = true, DataContext = view,
            Resources = RunCard.Pieces() };
        TextOptions.SetTextRenderingMode(page, TextRenderingMode.Grayscale);
        view.Paint(page.Resources);
        var body = new StackPanel { Margin = new Thickness(28, 26, 28, 20) };
        page.Content = new Grid { Children = { body } };
        ((Grid)page.Content).SetResourceReference(Panel.BackgroundProperty, "RunPageBrush");

        body.Children.Add(Header(view, ended));
        body.Children.Add(Cards(page, view.Facts, "FactTile", "TilePanel"));

        var stages = run.Milestones;
        // Who fell before each badge. Without the moment of both it is not known, and they go together at the end.
        var placed = new HashSet<AzaharRun.Death>(ReferenceEqualityComparer.Instance);
        if (stages.Count > 0)
        {
            body.Children.Add(Heading("El recorrido"));
            double before = 0;
            for (int i = 0; i < stages.Count; i++)
            {
                var fallen = stages[i].Seconds is { } reached ? run.Deaths.Where(death => death.At is { } at && at <= reached && at > before).ToList() : [];
                if (before == 0 && stages[i].Seconds is { } first) fallen = run.Deaths.Where(death => death.At <= first).ToList();
                foreach (var death in fallen) placed.Add(death);
                before = stages[i].Seconds ?? before;
                body.Children.Add(Stage(page, stages[i], view.Milestones[i], fallen, i == 0, i == stages.Count - 1));
            }
        }
        if (view.Team.Count > 0)
        {
            body.Children.Add(Heading(ended?.Final == RunEnd.Terminada ? "El equipo campeón" : "El equipo final"));
            body.Children.Add(Cards(page, view.Team, "TeamCard", "TeamPanel"));
        }
        var rest = view.Graves.Where((_, index) => !placed.Contains(run.Deaths[index])).ToList();
        if (rest.Count > 0)
        {
            body.Children.Add(Heading(placed.Count > 0 ? $"También cayeron ({rest.Count})" : $"En su memoria ({rest.Count})"));
            body.Children.Add(Cards(page, rest, "NoteCard", "PlacePanel"));
        }
        if (view.Challenges.Count > 0)
        {
            body.Children.Add(Heading("Los retos"));
            var rules = new WrapPanel { Margin = new Thickness(4, 0, 0, 0) };
            foreach (var rule in view.Challenges)
                rules.Children.Add(new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 5, 12, 6), Margin = new Thickness(0, 0, 8, 8), Background = new SolidColorBrush(Color.FromArgb(0x22, 255, 255, 255)),
                    Child = Words((rule.Broken ? "✕  " : "✓  ") + rule.Title, 14, rule.Broken ? "WarningBrush" : "TextBrush", FontWeights.SemiBold) });
            body.Children.Add(rules);
        }
        body.Children.Add(new TextBlock { Text = "Hecho con Launcher DIY", FontSize = 12, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 6, 0), Foreground = (Brush)Application.Current.FindResource("MutedBrush") });
        return RunCard.Render(page);
    }

    private static Border Header(RunView view, RunHall.Entry? ended)
    {
        var art = new Image { Height = 190, Margin = new Thickness(0, -22, 16, -22), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        view.ShowArt(art);
        var words = new StackPanel { Margin = new Thickness(0, 0, 330, 0), VerticalAlignment = VerticalAlignment.Center };
        var (state, tone) = ended?.Final switch
        {
            RunEnd.Terminada => ("Terminada", "#F5CF5A"), RunEnd.Perdida => ("Perdida", "#FF9B94"), RunEnd.Abandonada => ("Abandonada", "#C5CADB"), _ => ("En curso", "#BFEAA9"),
        };
        words.Children.Add(new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 4, 12, 5), HorizontalAlignment = HorizontalAlignment.Left, Background = (Brush)new BrushConverter().ConvertFromString(tone)!,
            Child = Words(ended is null ? state : $"{state} · {ended.Fecha.ToString("d 'de' MMMM 'de' yyyy", Spanish)}", 14, "AccentTextBrush", FontWeights.SemiBold) });
        words.Children.Add(new TextBlock { Text = view.Name, FontSize = 36, FontWeight = FontWeights.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
        if (view.Name != view.Game)
        {
            var game = Words(view.Game, 17, "TextBrush", FontWeights.SemiBold);
            game.SetResourceReference(TextBlock.ForegroundProperty, "RunAccentBrush");
            words.Children.Add(game);
        }
        if (ended?.Verdugo is { } killer) words.Children.Add(Words($"Eliminado por {killer}", 15, "WarningBrush", FontWeights.SemiBold));
        var card = new Border { CornerRadius = new CornerRadius(16), Padding = new Thickness(26, 22, 26, 22), Margin = new Thickness(4, 0, 4, 12), ClipToBounds = true, Child = new Grid { Children = { art, words } } };
        card.SetResourceReference(Border.BackgroundProperty, "RunHeaderBrush");
        return card;
    }

    // A stop of the way: its number on the line, when, the team, and under it who fell to get there.
    private static Grid Stage(FrameworkElement page, AzaharRun.Milestone stage, RunView.MilestoneCard card, List<AzaharRun.Death> fallen, bool first, bool last)
    {
        var row = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(64) }, new ColumnDefinition() } };
        var line = new Rectangle { Width = 3, HorizontalAlignment = HorizontalAlignment.Center, Opacity = 0.45, Margin = new Thickness(0, first ? 40 : 0, 0, 0) };
        line.SetResourceReference(Shape.FillProperty, "RunAccentBrush");
        if (last) (line.VerticalAlignment, line.Height) = (VerticalAlignment.Top, 40);
        var mark = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(20), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 24, 0, 0),
            Child = new TextBlock { Text = stage.Title.StartsWith("Liga", StringComparison.Ordinal) ? "★" : stage.Title.Split('.')[0], FontSize = 18, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)Application.Current.FindResource("AccentTextBrush") } };
        mark.SetResourceReference(Border.BackgroundProperty, "RunAccentBrush");
        row.Children.Add(line);
        row.Children.Add(mark);
        var content = new StackPanel();
        var when = new StackPanel { Width = 150, VerticalAlignment = VerticalAlignment.Center };
        var title = Words(card.Title, 16, "TextBrush", FontWeights.Bold);
        title.SetResourceReference(TextBlock.ForegroundProperty, "RunAccentBrush");
        when.Children.Add(title);
        when.Children.Add(Words(card.Date, 12.5, "MutedBrush"));
        if (stage.Seconds is > 0 and { } seconds) when.Children.Add(Words($"A las {AzaharRun.Duration(seconds)}", 12.5, "MutedBrush"));
        var team = new DockPanel();
        DockPanel.SetDock(when, Dock.Left);
        team.Children.Add(when);
        team.Children.Add(Cards(page, card.Team, "SmallMember", "WrapRow"));
        content.Children.Add(team);
        if (fallen.Count > 0)
            content.Children.Add(Words($"Por el camino {(fallen.Count == 1 ? "cayó" : "cayeron")} {string.Join(", ", fallen.Select(death => death.Pokemon.Level > 0 ? $"{death.Pokemon.Name} (Nv. {death.Pokemon.Level})" : death.Pokemon.Name))}.", 13, "MutedBrush"));
        var card2 = new Border { Padding = new Thickness(14, 8, 14, 9), Child = content };
        card2.SetResourceReference(FrameworkElement.StyleProperty, "RunCardBorder");
        Grid.SetColumn(card2, 1);
        row.Children.Add(card2);
        return row;
    }

    private static ItemsControl Cards(FrameworkElement page, System.Collections.IEnumerable items, string template, string panel) => new()
        { ItemsSource = items, ItemTemplate = (DataTemplate)page.Resources[template], ItemsPanel = (ItemsPanelTemplate)page.Resources[panel], Focusable = false };

    private static TextBlock Heading(string text) => Words(text, 19, "TextBrush", FontWeights.SemiBold, new Thickness(4, 18, 0, 8));

    private static TextBlock Words(string text, double size, string brush, FontWeight? weight = null, Thickness margin = default) => new()
        { Text = text, FontSize = size, FontWeight = weight ?? FontWeights.Normal, Margin = margin, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.FindResource(brush) };
}
