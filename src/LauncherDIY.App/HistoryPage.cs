using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// The hall of finished runs and the time played in the last week.
internal sealed class HistoryPage : UserControl
{
    private readonly RunHall hall;
    private readonly PlayTime time;
    private readonly StackPanel body = new() { Margin = new Thickness(0, 0, 10, 10) };
    private readonly Button back;

    public HistoryPage(RunHall hall, PlayTime time)
    {
        (this.hall, this.time) = (hall, time);
        AutomationProperties.SetName(this, "Salón y actividad");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        var stats = new Button { Content = "_Estadísticas", Background = Glass(0x33), BorderThickness = new Thickness(0), Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Lo que cuentan todas tus runs juntas: a quién llevas más, quién cae y dónde pierdes." };
        stats.Click += (_, _) => StatisticsRequested?.Invoke();
        var pokedex = new Button { Content = "_Pokédex", Background = Glass(0x33), BorderThickness = new Thickness(0), Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0),
            ToolTip = "Todos los Pokémon que has tenido en tus runs, y con cuáles te va mejor." };
        pokedex.Click += (_, _) => DexRequested?.Invoke();
        (Content, back) = Pieces.Page("Salón y actividad", Color.FromRgb(0x5C, 0x4A, 0x1E), body, stats, pokedex);
        back.Click += (_, _) => BackRequested?.Invoke();
        Loaded += (_, _) => back.Focus();
        Fill();
    }

    public event Action? BackRequested;
    public event Action? StatisticsRequested;
    public event Action? DexRequested;
    // To see again the end of a run that was won.
    public event Action<RunHall.Entry>? FinaleRequested;

    private void Fill()
    {
        body.Children.Clear();
        var sessions = time.Sessions;
        body.Children.Add(Heading("Tu semana"));
        body.Children.Add(sessions.Count == 0 ? Empty("Aún no hay tiempo apuntado. La app cuenta el que pasa con cada juego abierto desde aquí, de cualquier consola.") : Activity(sessions));
        body.Children.Add(Heading("Salón de runs"));
        IReadOnlyList<RunHall.Entry> runs;
        try
        {
            runs = hall.Entries;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            body.Children.Add(Empty(error.Message));
            return;
        }
        if (runs.Count == 0)
        {
            body.Children.Add(Empty("Aquí quedarán tus runs, con su equipo final, sus medallas y sus horas. En X, Y, Rubí Omega y Zafiro Alfa entran solas al ganar la Liga. Las demás, con el botón «Al salón» de «Mi partida»."));
            return;
        }
        var ended = runs.Where(run => run.Final == RunEnd.Terminada).ToList();
        var fastest = ended.Where(run => run.Segundos > 0).MinBy(run => run.Segundos);
        body.Children.Add(Text($"{runs.Count} {(runs.Count == 1 ? "run" : "runs")} · {ended.Count} {(ended.Count == 1 ? "terminada" : "terminadas")}" +
            (fastest is null ? "" : $" · la más rápida, {fastest.Nombre} en {AzaharRun.Duration(fastest.Segundos)}"), 13, "MutedBrush", margin: new Thickness(4, 0, 0, 6)));
        var cards = new CardsPanel { MinimumCard = 300, MaximumCard = 460 };
        foreach (var run in runs) cards.Children.Add(Card(run));
        body.Children.Add(cards);
    }

    private UIElement Activity(IReadOnlyList<PlayTime.Session> sessions)
    {
        var left = Week(sessions, 150);
        var right = new StackPanel();
        right.Children.Add(Text("Lo que más has jugado", 14, "TextBrush", FontWeights.SemiBold, new Thickness(0, 4, 0, 4)));
        var games = sessions.GroupBy(session => session.Juego)
            .Select(game => (Last: game.MaxBy(session => session.Inicio)!, Seconds: game.Sum(session => session.Segundos))).OrderByDescending(game => game.Seconds).Take(5).ToList();
        foreach (var (last, seconds) in games)
        {
            var words = new DockPanel { Margin = new Thickness(0, 5, 0, 3) };
            var amount = Text(AzaharRun.Duration(seconds), 12.5, "MutedBrush");
            DockPanel.SetDock(amount, Dock.Right);
            words.Children.Add(amount);
            var name = Text(last.Nombre, 13, "TextBrush");
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            name.TextWrapping = TextWrapping.NoWrap;
            name.ToolTip = $"{last.Nombre}, {last.Consola}";
            words.Children.Add(name);
            right.Children.Add(words);
            right.Children.Add(Track(seconds, games[0].Seconds));
        }
        var both = new CardsPanel { MinimumCard = 330, MaximumCard = 700, MaximumColumns = 2 };
        both.Children.Add(Panel(left));
        both.Children.Add(Panel(right));
        return both;
    }

    private Border Card(RunHall.Entry run)
    {
        var look = GameLook.ByTitle(run.Juego);
        var scene = new Grid { Height = 112, ClipToBounds = true };
        if (look is not null)
        {
            scene.Children.Add(new GameStage { Look = look, Radius = new CornerRadius(11, 11, 0, 0) });
            var art = new Image { Source = look.LegendFrame() };
            RenderOptions.SetBitmapScalingMode(art, look.IsPixelArt ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
            scene.Children.Add(new LegendBox { Look = look, Child = art });
        }
        var (word, tone) = run.Final switch { RunEnd.Terminada => ("Terminada", "#F5CF5A"), RunEnd.Perdida => ("Perdida", "#FF9B94"), _ => ("Abandonada", "#C5CADB") };
        scene.Children.Add(new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 3, 10, 4), Margin = new Thickness(9), HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top, Background = (Brush)new BrushConverter().ConvertFromString(tone)!, Child = Text(word, 12, "AccentTextBrush", FontWeights.SemiBold) });
        var remove = new Button { Content = "✕", ToolTip = "Quitar del salón", Padding = new Thickness(8, 3, 8, 4), Margin = new Thickness(9), Background = Glass(0x33), BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
        AutomationProperties.SetName(remove, $"Quitar {run.Nombre} del salón");
        remove.Click += (_, _) => Remove(run);
        scene.Children.Add(remove);

        var words = new StackPanel { Margin = new Thickness(14, 9, 14, 12) };
        words.Children.Add(Text(run.Nombre, 16, "TextBrush", FontWeights.SemiBold));
        words.Children.Add(Text($"{run.Juego} · {run.Fecha.ToString("d 'de' MMMM 'de' yyyy", Spanish)}", 12, "MutedBrush"));
        var facts = new List<string>();
        if (run.Huecos > 0) facts.Add($"{run.Medallas} de {run.Huecos} {ArceusStory.Marks(run.Huecos, run.Juego.Contains("Arceus"))}");
        if (run.Segundos >= 60) facts.Add(AzaharRun.Duration(run.Segundos));
        if (run.Caidos > 0) facts.Add(run.Caidos == 1 ? "1 caído" : $"{run.Caidos} caídos");
        if (facts.Count > 0) words.Children.Add(Text(string.Join(" · ", facts), 13, "TextBrush", margin: new Thickness(0, 6, 0, 0)));
        if (run.Verdugo is { } killer) words.Children.Add(Text($"Te eliminó: {killer}", 13, "WarningBrush", margin: new Thickness(0, 3, 0, 0)));
        var team = new WrapPanel { Margin = new Thickness(-4, 5, 0, 0) };
        foreach (var member in run.Equipo)
        {
            var label = $"{member.Nombre}, nivel {member.Nivel}";
            var sprite = new Image { Source = EvolutionPage.Sprite(member.Especie), Width = 44, Height = 44, ToolTip = label };
            AutomationProperties.SetName(sprite, label);
            team.Children.Add(sprite);
        }
        words.Children.Add(team);
        if (run.Retos is { Count: > 0 } rules)
            words.Children.Add(Text(string.Join("   ", rules.Select(rule => (rule.Cumplido ? "✓ " : "✕ ") + rule.Nombre)), 12.5, "TextBrush", margin: new Thickness(0, 4, 0, 0)));
        if (run.Semilla is { } seed) words.Children.Add(Text($"Semilla {seed}", 11.5, "MutedBrush", margin: new Thickness(0, 3, 0, 0)));
        if (run.Final == RunEnd.Terminada)
        {
            var again = new Button { Content = "▶  Ver el final", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 9, 0, 0) };
            AutomationProperties.SetName(again, $"Ver el final de {run.Nombre}");
            again.Click += (_, _) => FinaleRequested?.Invoke(run);
            words.Children.Add(again);
        }
        var all = new StackPanel();
        all.Children.Add(scene);
        all.Children.Add(words);
        var card = Panel(all);
        card.Padding = new Thickness(0);
        return card;
    }

    private void Remove(RunHall.Entry run)
    {
        if (!Dialog.Yes(this, "Salón de runs", $"¿Quitar «{run.Nombre}» del salón?", "El juego y su partida no se tocan.", "_Quitar", careful: true)) return;
        try
        {
            hall.Remove(run.Clave);
            Fill();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Dialog.Tell(this, "Salón de runs", "No se pudo guardar el cambio", error.Message);
        }
    }
}
