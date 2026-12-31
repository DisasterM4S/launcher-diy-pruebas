using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// The Pokédex of the player: what they have had in all their runs, and with whom it went best.
internal sealed class DexPage : UserControl
{
    private const double SideWidth = 268;
    private readonly StackPanel body = new() { Margin = new Thickness(0, 0, 10, 10) };
    private readonly Border side = new() { Width = SideWidth, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
    private readonly CardsPanel cells = new() { MinimumCard = 88, MaximumCard = 118, Margin = new Thickness(0, 4, 0, 0) };
    private readonly TextBox search = new() { BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0, 7, 0, 7), MinWidth = 150 };
    private readonly CheckBox missing = new() { Content = "Solo los que me faltan", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 6, 0, 2), Style = (Style)Application.Current.FindResource("Switch") };
    private PersonalDex.Book book = null!;
    private readonly List<Button> chips = [];
    // The first button shows them all; the rest, one region each.
    private static readonly IReadOnlyList<(string Region, int First, int Last)> Groups = [("Todas", 1, PersonalDex.LastOfAll), .. PersonalDex.Regions];
    private int region;
    private int filling;
    private int chosen;

    public DexPage(Func<PersonalDex.Book> read)
    {
        AutomationProperties.SetName(this, "Tu Pokédex");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        (var page, var back) = Pieces.Page("Tu Pokédex", Color.FromRgb(0x6A, 0x26, 0x32), body);
        DockPanel.SetDock(side, Dock.Right);
        page.Children.Insert(1, side);
        Content = page;
        back.Click += (_, _) => BackRequested?.Invoke();
        body.Children.Add(Text("Leyendo tus partidas…", 13.5, "MutedBrush", margin: new Thickness(4)));
        search.SetResourceReference(ForegroundProperty, "TextBrush");
        search.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "TextBrush");
        AutomationProperties.SetName(search, "Buscar Pokémon por nombre o número");
        search.TextChanged += (_, _) => FillCells();
        missing.Click += (_, _) => FillCells();
        // In a narrow window the numbers of the one chosen leave their place to the Pokédex.
        SizeChanged += (_, e) => side.Width = e.NewSize.Width < 860 ? 200 : SideWidth;
        Loaded += async (_, _) =>
        {
            if (book is not null) return;
            back.Focus();
            try
            {
                var all = await Task.Run(read);
                body.Children.Clear();
                Fill(all);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                body.Children.Clear();
                body.Children.Add(Empty(error.Message));
            }
        };
    }

    public event Action? BackRequested;

    private void Fill(PersonalDex.Book all)
    {
        book = all;
        if (book.Had.Count == 0)
        {
            body.Children.Add(Empty("Aún no hay ningún Pokémon. En cuanto guardes en un juego abierto desde aquí, se apuntan solos los que tengas, y se quedan aunque empieces otra partida o borres el randomizado."));
            return;
        }
        var total = Text($"{book.Had.Count} de {PersonalDex.LastOfAll}", 27, "TextBrush", FontWeights.SemiBold);
        var shiny = book.Had.Values.Count(mon => mon.Shiny);
        var count = Text($"Pokémon distintos en {Times(book.Runs, "run", "runs")}" + (shiny == 0 ? "" : $" · {Times(shiny, "variocolor", "variocolores")}"), 13, "MutedBrush", margin: new Thickness(0, 0, 0, 9));
        body.Children.Add(Panel(new StackPanel { Children = { total, count, Track(book.Had.Count, PersonalDex.LastOfAll) } }));

        if (book.Best.Count > 0)
        {
            body.Children.Add(Heading("Con los que mejor te va"));
            body.Children.Add(Text("Cuentan juntos con sus evoluciones. Primero, los que han ganado Ligas contigo; después, los que siguen vivos en más runs.", 12.5, "MutedBrush", margin: new Thickness(4, 0, 0, 4)));
            var best = new CardsPanel { MinimumCard = 218, MaximumCard = 380, MaximumColumns = 3 };
            foreach (var kin in book.Best.Take(6)) best.Children.Add(Best(kin));
            body.Children.Add(best);
        }

        body.Children.Add(Heading("Todos"));
        var tools = new WrapPanel { Margin = new Thickness(4, 0, 0, 2) };
        for (var i = 0; i < Groups.Count; i++)
        {
            var (at, (name, first, last)) = (i, Groups[i]);
            var button = new Button { Content = Text($"{name}  {book.Had.Keys.Count(species => species >= first && species <= last)}/{last - first + 1}", 13, "TextBrush", FontWeights.SemiBold), Tag = at, Padding = new Thickness(12, 6, 12, 7), MinHeight = 0, Margin = new Thickness(0, 0, 6, 6) };
            AutomationProperties.SetName(button, $"{name}: {book.Had.Keys.Count(species => species >= first && species <= last)} de {last - first + 1}");
            button.Click += (_, _) => { region = at; search.Text = ""; FillCells(); };
            tools.Children.Add(button);
            chips.Add(button);
        }
        body.Children.Add(tools);
        var glass = Text("🔍", 13, "MutedBrush", margin: new Thickness(0, 0, 7, 0));
        (glass.FontFamily, glass.VerticalAlignment) = (new FontFamily("Segoe UI Emoji, Segoe UI Symbol"), VerticalAlignment.Center);
        var box = new Border { CornerRadius = new CornerRadius(10), Background = Glass(0x1C), Padding = new Thickness(11, 0, 11, 0), Width = 230, HorizontalAlignment = HorizontalAlignment.Left, Child = new DockPanel { Children = { glass, search } } };
        missing.Width = 230;
        missing.Margin = new Thickness(18, 0, 0, 0);
        body.Children.Add(new WrapPanel { Margin = new Thickness(4, 2, 0, 4), Children = { box, missing } });
        body.Children.Add(cells);
        // Where most of them are.
        region = Enumerable.Range(1, PersonalDex.Regions.Count).MaxBy(at => book.Had.Keys.Count(species => species >= Groups[at].First && species <= Groups[at].Last));
        Choose(book.Best.Count > 0 ? book.Best[0].Species : book.Had.Keys.Min());
        FillCells();
    }

    private async void FillCells()
    {
        if (book is null) return;
        var typed = SearchPalette.Fold(search.Text.Trim());
        var (_, first, last) = Groups[region];
        var shown = Enumerable.Range(1, PersonalDex.LastOfAll).Where(species => typed.Length == 0 ? species >= first && species <= last
            : int.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? species == number : SearchPalette.Fold(NameOf(species)).Contains(typed, StringComparison.Ordinal))
            .Where(species => missing.IsChecked != true || !book.Had.ContainsKey(species)).ToList();
        foreach (var chip in chips)
        {
            var on = typed.Length == 0 && (int)chip.Tag == region;
            chip.SetResourceReference(BackgroundProperty, on ? "MintBrush" : "SurfaceBrush");
            ((TextBlock)chip.Content).SetResourceReference(TextBlock.ForegroundProperty, on ? "AccentTextBrush" : "TextBrush");
        }
        cells.Children.Clear();
        // All of them at once would stop the window: the ones in sight go first, and the rest little by little, until something else is asked for.
        var turn = ++filling;
        for (var i = 0; i < shown.Count; i++)
        {
            if (i >= 90 && i % 30 == 0) await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            if (turn != filling) return;
            cells.Children.Add(Cell(shown[i]));
        }
        if (shown.Count > 0) return;
        // One card of the panel would be too narrow for it.
        cells.Children.Add(Text(typed.Length > 0 ? "Ninguno." : "No te falta ninguno.", 13.5, "MutedBrush", margin: new Thickness(4, 8, 0, 0)));
    }

    private Button Cell(int species)
    {
        var mon = book.Had.GetValueOrDefault(species);
        var name = Line(NameOf(species), 11.5, mon is null ? "MutedBrush" : "TextBrush");
        name.TextAlignment = TextAlignment.Center;
        var all = new Grid { Children = { new StackPanel { Children = { Picture(species, 58, mon is not null), name } } } };
        if (mon is { Shiny: true }) all.Children.Add(new TextBlock { Text = "★", FontSize = 13, Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xD6, 0x6B)) });
        var cell = new Button { Style = (Style)Application.Current.FindResource("QuietButton"), Padding = new Thickness(4, 2, 4, 5), HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = all, ToolTip = $"N.º {species:000} · {NameOf(species)}" };
        AutomationProperties.SetName(cell, $"{NameOf(species)}, {(mon is null ? "te falta" : "lo has tenido")}");
        cell.SizeChanged += (_, e) => all.Width = Math.Max(0, e.NewSize.Width - 10);
        cell.Click += (_, _) => Choose(species);
        // With the keyboard or the controller, what is under the focus is already told.
        cell.GotKeyboardFocus += (_, _) => Choose(species);
        return cell;
    }

    // The ones that are missing are only a shadow.
    private static FrameworkElement Picture(int species, double size, bool had)
    {
        if (EvolutionPage.Sprite(species) is not { } sprite) return new Border { Width = size, Height = size };
        if (!had) return new System.Windows.Shapes.Rectangle { Width = size, Height = size, Fill = Glass(0x2B), OpacityMask = new ImageBrush(sprite) { Stretch = Stretch.Uniform } };
        var picture = new Image { Source = sprite, Width = size, Height = size };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        return picture;
    }

    private Button Best(PersonalDex.Kin kin)
    {
        var name = Line(NameOf(kin.Species), 15, "TextBrush", FontWeights.SemiBold);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), Children = { name } };
        if (kin.Won > 0) words.Children.Add(Text($"🏆 {Times(kin.Won, "Liga ganada", "Ligas ganadas")}", 12.5, "MintBrush", FontWeights.SemiBold));
        var alive = kin.InTeam == 1 ? "En 1 run, y no cayó" : kin.Alive == kin.InTeam ? $"En {kin.InTeam} runs, sin caer en ninguna" : $"En {kin.InTeam} runs, vivo en {kin.Alive}";
        words.Children.Add(Text(alive, 12.5, "MutedBrush"));
        if (kin.Level > 0) words.Children.Add(Text($"Hasta el nivel {kin.Level}", 12.5, "MutedBrush"));
        var line = new DockPanel { Children = { Picture(kin.Species, 66, true), words } };
        var card = new Button { Style = (Style)Application.Current.FindResource("QuietButton"), Padding = new Thickness(10, 8, 10, 9), Margin = new Thickness(4), HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = line };
        card.SetResourceReference(BackgroundProperty, "SurfaceBrush");
        AutomationProperties.SetName(card, $"{NameOf(kin.Species)}. {(kin.Won > 0 ? Times(kin.Won, "Liga ganada", "Ligas ganadas") + ". " : "")}{alive}");
        card.SizeChanged += (_, e) => line.Width = Math.Max(0, e.NewSize.Width - 22);
        card.Click += (_, _) => Choose(kin.Species);
        card.GotKeyboardFocus += (_, _) => Choose(kin.Species);
        return card;
    }

    private void Choose(int species)
    {
        if (species == chosen) return;
        chosen = species;
        var mon = book.Had.GetValueOrDefault(species);
        var all = new StackPanel();
        var picture = Picture(species, 118, mon is not null);
        picture.HorizontalAlignment = HorizontalAlignment.Center;
        all.Children.Add(picture);
        all.Children.Add(Text(NameOf(species), 20, "TextBrush", FontWeights.SemiBold, align: TextAlignment.Center));
        all.Children.Add(Text($"N.º {species:000}" + (mon is { Shiny: true } ? " · ★ variocolor" : ""), 12.5, "MutedBrush", margin: new Thickness(0, 0, 0, 10), align: TextAlignment.Center));
        if (mon is null) all.Children.Add(Text("Todavía no lo has tenido en ninguna run." + (species > PersonalDex.Last ? " De momento solo se leen partidas de juegos hasta Alola." : ""), 13, "MutedBrush", align: TextAlignment.Center));
        else
        {
            void Fact(string label, string value)
            {
                var shown = Text(value, 13.5, "TextBrush", FontWeights.SemiBold, new Thickness(8, 0, 0, 0));
                DockPanel.SetDock(shown, Dock.Right);
                all.Children.Add(new DockPanel { Margin = new Thickness(0, 3, 0, 3), Children = { shown, Text(label, 13, "MutedBrush") } });
            }
            Fact("Lo has tenido en", Times(mon.Runs.Count, "run", "runs"));
            Fact("En tu equipo", mon.InTeam == 0 ? "Nunca" : Times(mon.InTeam, "run", "runs"));
            if (mon.Won > 0) Fact("Ligas ganadas", mon.Won.ToString(Spanish));
            if (mon.InTeam > 0) Fact("Ha caído", mon.Deaths == 0 ? "Nunca" : Times(mon.Deaths, "vez", "veces"));
            if (mon.Level > 0) Fact("Nivel más alto", mon.Level.ToString(Spanish));
            all.Children.Add(Text("Dónde", 13, "TextBrush", FontWeights.SemiBold, new Thickness(0, 10, 0, 2)));
            foreach (var run in mon.Runs.Take(6))
            {
                var line = Line(run, 12.5, "MutedBrush");
                line.Margin = new Thickness(0, 1, 0, 1);
                all.Children.Add(line);
            }
            if (mon.Runs.Count > 6) all.Children.Add(Text($"y {mon.Runs.Count - 6} más", 12.5, "MutedBrush"));
        }
        side.Child = Panel(all);
        side.Visibility = Visibility.Visible;
    }

    private static string NameOf(int species) => PKHeX.Core.SpeciesName.GetSpeciesName((ushort)species, (int)PKHeX.Core.LanguageID.Spanish);

    private static string Times(int count, string one, string many) => $"{count} {(count == 1 ? one : many)}";
}
