using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// What all the runs tell together.
internal sealed class StatsPage : UserControl
{
    private const int Most = 8;
    private readonly StackPanel body = new() { Margin = new Thickness(0, 0, 10, 10) };

    public StatsPage(Func<RunStatistics> read)
    {
        AutomationProperties.SetName(this, "Estadísticas de tus runs");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        (Content, var back) = Pieces.Page("Estadísticas de tus runs", Color.FromRgb(0x1F, 0x4A, 0x52), body);
        back.Click += (_, _) => BackRequested?.Invoke();
        body.Children.Add(Text("Leyendo tus partidas…", 13.5, "MutedBrush", margin: new Thickness(4)));
        Loaded += async (_, _) =>
        {
            back.Focus();
            try
            {
                var all = await Task.Run(read);
                body.Children.Clear();
                Fill(all);
            }
            catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException)
            {
                body.Children.Clear();
                body.Children.Add(Empty(error.Message));
            }
        };
    }

    public event Action? BackRequested;

    private void Fill(RunStatistics all)
    {
        if (all.Runs == 0)
        {
            body.Children.Add(Empty("Aún no hay ninguna run. Cuentan las del salón y las que tienes empezadas en la biblioteca: en cuanto guardes en un juego de Pokémon, aquí verás la primera."));
            return;
        }
        var facts = new CardsPanel { MinimumCard = 165, MaximumCard = 300 };
        void Fact(string label, string value, string note = "")
        {
            var words = new StackPanel();
            words.Children.Add(Text(label, 12.5, "MutedBrush"));
            words.Children.Add(Text(value, 23, "MintBrush", FontWeights.SemiBold));
            if (note.Length > 0) words.Children.Add(Text(note, 12, "MutedBrush", margin: new Thickness(0, 2, 0, 0)));
            facts.Children.Add(Panel(words));
        }
        var kinds = new[] { (all.Going, "en curso", "en curso"), (all.Won, "terminada", "terminadas"), (all.Lost, "perdida", "perdidas"), (all.Abandoned, "abandonada", "abandonadas") };
        Fact("Runs", all.Runs.ToString(Spanish), string.Join(", ", kinds.Where(kind => kind.Item1 > 0).Select(kind => $"{kind.Item1} {(kind.Item1 == 1 ? kind.Item2 : kind.Item3)}")));
        if (all.WonShare is { } share) Fact("Victorias", $"{share * 100:0} %", "De las terminadas y perdidas");
        if (all.Seconds >= 60) Fact("Tiempo en tus runs", AzaharRun.Duration(all.Seconds));
        if (all.AverageWon is { } average) Fact("Lo que tardas en ganar", AzaharRun.Duration(average), "De media");
        if (all.Fastest is { } fastest && all.Won > 1) Fact("La más rápida", AzaharRun.Duration(fastest.Segundos), fastest.Nombre);
        Fact("Caídos", all.Deaths.ToString(Spanish), all.Deaths == 0 ? "Ni uno" : $"{((double)all.Deaths / all.Runs).ToString("0.#", Spanish)} por run");
        body.Children.Add(facts);

        var charts = new CardsPanel { MinimumCard = 360, MaximumCard = 760, MaximumColumns = 2 };
        charts.Children.Add(Chart("Los que más llevas", "Runs en las que su línea evolutiva está en tu equipo.", Rows(all.Used.Take(Most).Select(kin =>
            (EvolutionPage.Sprite(kin.Species), kin.Name, kin.Count, Times(kin.Count, "run", "runs"))).ToList())));
        charts.Children.Add(Chart("Los que más se te mueren", "Con el nivel al que suelen caer.", all.Fallen.Count == 0
            ? Text(all.Deaths == 0 ? "Nadie ha caído todavía." : "De las runs antiguas del salón solo se sabe cuántos cayeron, no quiénes.", 13, "MutedBrush")
            : Rows(all.Fallen.Take(Most).Select(kin => (EvolutionPage.Sprite(kin.Species), kin.Name, kin.Count, Times(kin.Count, "vez", "veces") + (kin.Level > 0 ? $" · Nv. {kin.Level}" : ""))).ToList())));
        if (all.LostAt.Count > 0)
            charts.Children.Add(Chart("Dónde pierdes", "Medallas que tenías al perder cada run.", Bars(all.LostAt.Select((count, badges) =>
                new Bar(badges.ToString(Spanish), count, count.ToString(Spanish), $"Con {Times(badges, "medalla", "medallas")}: {Times(count, "run perdida", "runs perdidas")}")).ToList(), 170, (Brush)FindResource("WarningBrush"))));
        if (all.Places.Count > 0)
            charts.Children.Add(Chart("Las zonas más peligrosas", "Caídos en cada sitio, en los juegos que lo apuntan.", Rows(all.Places.Take(Most).Select(place => ((ImageSource?)null, place.Name, place.Count, Times(place.Count, "caído", "caídos"))).ToList())));
        if (all.Killers.Count > 0)
            charts.Children.Add(Chart("Tus verdugos", "Quién acabó con tus runs.", Rows(all.Killers.Take(Most).Select(killer => ((ImageSource?)null, killer.Name, killer.Count, Times(killer.Count, "run", "runs"))).ToList())));
        charts.Children.Add(Chart("Tus juegos", "Runs de cada uno.", Rows(all.Games.Take(Most).Select(game => ((ImageSource?)null, game.Name, game.Runs,
            Times(game.Runs, "run", "runs") + (game.Won > 0 ? $" · {Times(game.Won, "ganada", "ganadas")}" : ""))).ToList())));
        body.Children.Add(charts);
    }

    private static string Times(int count, string one, string many) => $"{count} {(count == 1 ? one : many)}";

    private static Border Chart(string title, string note, UIElement content)
    {
        var all = new StackPanel();
        var heading = Heading(title, 16);
        heading.Margin = new Thickness(0, 0, 0, 1);
        all.Children.Add(heading);
        all.Children.Add(Text(note, 12.5, "MutedBrush", margin: new Thickness(0, 0, 0, 6)));
        all.Children.Add(content);
        return Panel(all);
    }

    private static StackPanel Rows(IReadOnlyList<(ImageSource? Sprite, string Name, int Count, string Shown)> rows)
    {
        var all = new StackPanel();
        foreach (var (sprite, name, count, shown) in rows)
        {
            var words = new DockPanel { Margin = new Thickness(0, 5, 0, 3) };
            var amount = Text(shown, 12.5, "MutedBrush", margin: new Thickness(8, 0, 0, 0));
            DockPanel.SetDock(amount, Dock.Right);
            words.Children.Add(amount);
            words.Children.Add(Line(name, 13, "TextBrush", FontWeights.SemiBold));
            var middle = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            middle.Children.Add(words);
            middle.Children.Add(Track(count, rows[0].Count));
            var row = new DockPanel();
            if (sprite is not null)
            {
                var picture = new Image { Source = sprite, Width = 42, Height = 42, Margin = new Thickness(-4, 0, 8, 0) };
                RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
                row.Children.Add(picture);
            }
            row.Children.Add(middle);
            all.Children.Add(row);
        }
        return all;
    }
}
