using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// «¿Dónde sale?»: where each Pokémon of a game is found, or what there is in each place, as they are in this very game.
internal sealed class WherePage : UserControl
{
    private const double SideWidth = 330;
    private readonly StackPanel body = new() { Margin = new Thickness(0, 0, 10, 10) };
    private readonly Border side = new() { Width = SideWidth, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
    private readonly CardsPanel cells = new() { Margin = new Thickness(0, 4, 0, 0) };
    private readonly WrapPanel regions = new() { Margin = new Thickness(4, 0, 0, 2) };
    private readonly TextBox search = new() { BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0, 7, 0, 7), MinWidth = 150 };
    private readonly List<Button> chips = [];
    private readonly List<Button> views = [];
    private readonly string game;
    private readonly int? first;
    private WildAtlas atlas = null!;
    private HashSet<int> found = [];
    private bool byPlace;
    private int region;
    private object? chosen;

    // First: the species to begin with.
    public WherePage(string game, Func<Task<WildAtlas?>> read, int? first = null)
    {
        (this.game, this.first) = (game, first);
        AutomationProperties.SetName(this, "¿Dónde sale?");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        (var page, var back) = Pieces.Page("¿Dónde sale?", Color.FromRgb(0x1F, 0x4E, 0x46), body);
        DockPanel.SetDock(side, Dock.Right);
        page.Children.Insert(1, side);
        Content = page;
        back.Click += (_, _) => BackRequested?.Invoke();
        body.Children.Add(Text($"Leyendo los Pokémon salvajes de «{game}»…", 13.5, "MutedBrush", margin: new Thickness(4)));
        search.SetResourceReference(ForegroundProperty, "TextBrush");
        search.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "TextBrush");
        search.TextChanged += (_, _) => FillCells();
        SizeChanged += (_, e) => side.Width = e.NewSize.Width < 860 ? 250 : SideWidth;
        Loaded += async (_, _) =>
        {
            if (atlas is not null) return;
            back.Focus();
            var all = await read();
            body.Children.Clear();
            if (all is null) body.Children.Add(Empty("No se han podido leer los Pokémon salvajes de este juego."));
            else Fill(all);
        };
    }

    public event Action? BackRequested;
    public event Action<int>? SheetRequested;

    private void Fill(WildAtlas all)
    {
        atlas = all;
        found = atlas.Species.ToHashSet();
        body.Children.Add(Text(game, 20, "TextBrush", FontWeights.SemiBold, new Thickness(4, 0, 0, 0)));
        body.Children.Add(Text($"{found.Count} Pokémon se consiguen directamente. Sale del propio juego: si es un randomizado, son los suyos.", 13, "MutedBrush", margin: new Thickness(4, 0, 0, 8)));
        var modes = new WrapPanel { Margin = new Thickness(4, 0, 0, 4) };
        foreach (var (words, places) in new[] { ("Por Pokémon", false), ("Por zona", true) })
        {
            var view = Chip(words, places);
            view.Click += (_, _) =>
            {
                byPlace = places;
                search.Text = "";
                FillCells();
                if (places && chosen is not string && atlas.Places.FirstOrDefault() is { } first) ChoosePlace(first);
                if (!places && chosen is not int && found.Count > 0) ChooseSpecies(found.Min());
            };
            modes.Children.Add(view);
            views.Add(view);
        }
        var glass = Text("🔍", 13, "MutedBrush", margin: new Thickness(0, 0, 7, 0));
        (glass.FontFamily, glass.VerticalAlignment) = (new FontFamily("Segoe UI Emoji, Segoe UI Symbol"), VerticalAlignment.Center);
        modes.Children.Add(new Border { CornerRadius = new CornerRadius(10), Background = Glass(0x1C), Padding = new Thickness(11, 0, 11, 0), Margin = new Thickness(6, 0, 0, 4), Width = 230, Child = new DockPanel { Children = { glass, search } } });
        body.Children.Add(modes);
        for (var i = 0; i < PersonalDex.Regions.Count; i++)
        {
            var (at, (name, first, last)) = (i, PersonalDex.Regions[i]);
            var count = found.Count(species => species >= first && species <= last);
            if (count == 0) continue;
            var chip = Chip($"{name}  {count}", at);
            AutomationProperties.SetName(chip, $"{name}: {count} Pokémon");
            chip.Click += (_, _) => { region = at; search.Text = ""; FillCells(); };
            regions.Children.Add(chip);
            chips.Add(chip);
        }
        if (chips.Count > 0) region = (int)chips[0].Tag;
        body.Children.Add(regions);
        body.Children.Add(cells);
        if (first is { } wanted && PersonalDex.Regions.ToList().FindIndex(one => wanted >= one.First && wanted <= one.Last) is >= 0 and var home && chips.Any(chip => (int)chip.Tag == home)) region = home;
        FillCells();
        if (first is { } asked) ChooseSpecies(asked);
        else if (found.Count > 0) ChooseSpecies(found.Min());
        views[0].Focus();
    }

    private static Button Chip(string words, object tag)
    {
        var chip = new Button { Content = Text(words, 13, "TextBrush", FontWeights.SemiBold), Tag = tag, Padding = new Thickness(12, 6, 12, 7), MinHeight = 0, Margin = new Thickness(0, 0, 6, 6), Style = (Style)Application.Current.FindResource("QuietButton") };
        AutomationProperties.SetName(chip, words);
        return chip;
    }

    private static void Light(Button chip, bool on)
    {
        chip.SetResourceReference(BackgroundProperty, on ? "MintBrush" : "SurfaceBrush");
        ((TextBlock)chip.Content).SetResourceReference(TextBlock.ForegroundProperty, on ? "AccentTextBrush" : "TextBrush");
    }

    private void FillCells()
    {
        if (atlas is null) return;
        AutomationProperties.SetName(search, byPlace ? "Buscar zona" : "Buscar Pokémon por nombre o número");
        var typed = SearchPalette.Fold(search.Text.Trim());
        foreach (var view in views) Light(view, (bool)view.Tag == byPlace);
        foreach (var chip in chips) Light(chip, typed.Length == 0 && (int)chip.Tag == region);
        regions.Visibility = byPlace ? Visibility.Collapsed : Visibility.Visible;
        (cells.MinimumCard, cells.MaximumCard) = byPlace ? (170, 300) : (88, 118);
        cells.Children.Clear();
        if (byPlace)
            foreach (var place in atlas.Places.Where(place => SearchPalette.Fold(place).Contains(typed, StringComparison.Ordinal))) cells.Children.Add(PlaceCell(place));
        else
        {
            var (_, first, last) = PersonalDex.Regions[region];
            // Writing a name looks among all of them: one that is not found may come from evolving another.
            var shown = typed.Length == 0 ? found.Where(species => species >= first && species <= last).Order()
                : Enumerable.Range(1, PersonalDex.Last).Where(species => int.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? species == number : SearchPalette.Fold(NameOf(species)).Contains(typed, StringComparison.Ordinal));
            foreach (var species in shown) cells.Children.Add(Cell(species, () => ChooseSpecies(species), found.Contains(species)));
        }
        if (cells.Children.Count == 0) cells.Children.Add(Text("Ninguno.", 13.5, "MutedBrush", margin: new Thickness(4, 8, 0, 0)));
    }

    private static Button Cell(int species, Action press, bool here = true)
    {
        var name = Line(NameOf(species), 11.5, here ? "TextBrush" : "MutedBrush");
        name.TextAlignment = TextAlignment.Center;
        var all = new StackPanel { Children = { Picture(species, 58, here ? 1 : 0.4), name } };
        var cell = new Button { Style = (Style)Application.Current.FindResource("QuietButton"), Padding = new Thickness(4, 2, 4, 5), HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = all, Margin = new Thickness(3) };
        AutomationProperties.SetName(cell, NameOf(species) + (here ? "" : ", no se encuentra directamente"));
        cell.SizeChanged += (_, e) => all.Width = Math.Max(0, e.NewSize.Width - 10);
        cell.Click += (_, _) => press();
        cell.GotKeyboardFocus += (_, _) => press();
        return cell;
    }

    private Button PlaceCell(string place)
    {
        var kinds = atlas.Spots.Where(spot => spot.Place == place).Select(spot => spot.Species).Distinct().Count();
        var words = new StackPanel { Children = { Line(place, 13.5, "TextBrush", FontWeights.SemiBold), Text($"{kinds} Pokémon", 12, "MutedBrush") } };
        var cell = new Button { Style = (Style)Application.Current.FindResource("QuietButton"), Padding = new Thickness(12, 7, 12, 8), HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = words, Margin = new Thickness(3) };
        cell.SetResourceReference(BackgroundProperty, "SurfaceBrush");
        AutomationProperties.SetName(cell, $"{place}, {kinds} Pokémon");
        cell.SizeChanged += (_, e) => words.Width = Math.Max(0, e.NewSize.Width - 26);
        cell.Click += (_, _) => ChoosePlace(place);
        cell.GotKeyboardFocus += (_, _) => ChoosePlace(place);
        return cell;
    }

    private static FrameworkElement Picture(int species, double size, double opacity = 1)
    {
        if (EvolutionPage.Sprite(species) is not { } sprite) return new Border { Width = size, Height = size };
        var picture = new Image { Source = sprite, Width = size, Height = size, Opacity = opacity };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        return picture;
    }

    private void Show(object what, StackPanel all)
    {
        chosen = what;
        side.Child = Panel(new ScrollViewer { Content = all, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Margin = new Thickness(0, 0, -8, 0), Padding = new Thickness(0, 0, 8, 0) });
        side.Visibility = Visibility.Visible;
    }

    private void ChooseSpecies(int species)
    {
        if (Equals(chosen, species)) return;
        var picture = Picture(species, 104);
        var all = new StackPanel { Children = { picture, Text(NameOf(species), 20, "TextBrush", FontWeights.SemiBold, align: TextAlignment.Center), Text($"N.º {species:000}", 12.5, "MutedBrush", margin: new Thickness(0, 0, 0, 6), align: TextAlignment.Center) } };
        var sheet = Chip("Ver su ficha", species);
        sheet.HorizontalAlignment = HorizontalAlignment.Center;
        sheet.SetResourceReference(BackgroundProperty, "HoverBrush");
        AutomationProperties.SetName(sheet, $"Ver la ficha de {NameOf(species)}");
        sheet.Click += (_, _) => SheetRequested?.Invoke(species);
        all.Children.Add(sheet);
        foreach (var place in atlas.Spots.Where(spot => spot.Species == species).GroupBy(spot => spot.Place))
        {
            all.Children.Add(Text(place.Key, 14, "TextBrush", FontWeights.SemiBold, new Thickness(0, 7, 0, 0)));
            foreach (var spot in place) all.Children.Add(Text(Detail(spot, true), 12.5, "MutedBrush"));
        }
        void Other(string title, string words)
        {
            all.Children.Add(Text(title, 14, "TextBrush", FontWeights.SemiBold, new Thickness(0, 7, 0, 0)));
            all.Children.Add(Text(words, 12.5, "MutedBrush"));
        }
        if (atlas.Starters.Contains(species)) Other("Inicial", "Es uno de los que puedes elegir.");
        // The game does not tell where these are.
        if (atlas.Unique.Where(one => one.Species == species && one.Level > 0).Select(one => one.Level).Distinct().Order().ToList() is { Count: > 0 } levels)
            Other("Único, de regalo o fijo", $"Nv. {string.Join(", ", levels)}. El juego no indica en qué zona.");
        else if (atlas.Unique.Any(one => one.Species == species)) Other("Único, de regalo o fijo", "El juego no indica en qué zona.");
        foreach (var trade in atlas.Trades.Where(trade => trade.Given == species))
            Other("Intercambio con un personaje", trade.Wanted > 0 ? $"Te lo da a cambio de {NameOf(trade.Wanted)}." : "Te lo da a cambio de cualquiera.");
        if (!found.Contains(species))
        {
            var from = atlas.ComesFrom(species);
            all.Children.Add(Text(from.Count == 0 ? "No aparece en este juego." : "No sale directamente. Evoluciona de:", 13, "MutedBrush", margin: new Thickness(0, 6, 0, 4), align: TextAlignment.Center));
            foreach (var one in from)
            {
                var button = Chip(NameOf(one), one);
                button.HorizontalAlignment = HorizontalAlignment.Center;
                button.Click += (_, _) => ChooseSpecies(one);
                all.Children.Add(button);
            }
        }
        Show(species, all);
    }

    private void ChoosePlace(string place)
    {
        if (Equals(chosen, place)) return;
        var all = new StackPanel { Children = { Text(place, 20, "TextBrush", FontWeights.SemiBold, margin: new Thickness(0, 0, 0, 2)) } };
        foreach (var way in atlas.Spots.Where(spot => spot.Place == place).GroupBy(spot => spot.How))
        {
            all.Children.Add(Text(way.Key, 13.5, "MintBrush", FontWeights.SemiBold, new Thickness(0, 8, 0, 2)));
            foreach (var spot in way)
            {
                var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), Children = { Line(NameOf(spot.Species), 13.5, "TextBrush", FontWeights.SemiBold), Text(Detail(spot, false), 12, "MutedBrush") } };
                all.Children.Add(new DockPanel { Children = { Picture(spot.Species, 42), words } });
            }
        }
        Show(place, all);
    }

    private static string Detail(WildAtlas.Spot spot, bool how) => string.Join(" · ", new[] { how ? spot.How : "", spot.Levels, spot.When.Length > 0 ? "solo " + (spot.When == "día" ? "de día" : spot.When == "noche" ? "de noche" : spot.When == "mañana" ? "por la mañana" : spot.When) : "" }.Where(part => part.Length > 0));

    private static string NameOf(int species) => PKHeX.Core.SpeciesName.GetSpeciesName((ushort)species, (int)PKHeX.Core.LanguageID.Spanish);
}
