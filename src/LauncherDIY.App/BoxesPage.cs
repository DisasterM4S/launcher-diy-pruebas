using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// «Tus cajas»: every Pokémon of a run in one page, and which of them are of a type, have a nature or good IVs. It also changes their EVs.
internal sealed partial class BoxesPage : UserControl
{
    private const double SideWidth = 340, EditingWidth = 620;
    // How many are drawn before the window answers again: a full PC has more than nine hundred.
    private const int Batch = 60;
    private readonly StackPanel body = new() { Margin = new Thickness(0, 0, 10, 10) };
    private readonly Border side = new() { Width = SideWidth, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
    private readonly StackPanel shown = new() { Margin = new Thickness(0, 2, 0, 0) };
    private readonly TextBox search = new() { BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0, 7, 0, 7), MinWidth = 120 };
    private readonly ComboBox place = Choice("Caja", 184), order = Choice("Orden", 184), nature = Choice("Naturaleza", 214), least = Choice("IV mínimo", 110);
    private readonly WrapPanel kinds = new() { Margin = new Thickness(4, 4, 0, 0) }, values = new() { Margin = new Thickness(4, 4, 0, 0) };
    private readonly TextBlock heading;
    private readonly CheckBox living = new() { Content = "Ocultar los caídos", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0), Style = (Style)Application.Current.FindResource("Switch") };
    private readonly TextBlock count = Text("", 13, "MutedBrush", margin: new Thickness(0, 0, 16, 0));
    private readonly Button clear = SpeciesPage.Small("Quitar los filtros", false);
    private Button? sheet;
    private readonly Dictionary<int, Button> cells = [];
    private readonly Func<IReadOnlyList<PokemonEvs.Change>, SpeciesAtlas?, Task<string?>>? write;
    // The EVs that are not in the save yet, by the place of their Pokémon in All.
    private readonly Dictionary<int, int[]> pending = [];
    // Draws again the EVs of a cell.
    private readonly Dictionary<int, Action> marks = [];
    private readonly Border bar = new() { CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 10, 12, 10), Margin = new Thickness(4, 8, 4, 0), BorderThickness = new Thickness(1), Visibility = Visibility.Collapsed };
    private readonly TextBlock told = Text("", 13.5, "TextBrush");
    private readonly Button keep = new() { Content = "_Guardar en la partida", Style = (Style)Application.Current.FindResource("PrimaryButton") };
    private readonly Button drop = new() { Content = "_Descartar", Margin = new Thickness(8, 0, 8, 0) };
    private Slider? firstSlider;
    private bool editing, writing, reading;
    private readonly List<(Button Chip, int Type)> types = [];
    private readonly List<(Button Chip, int Stat)> stats = [];
    private readonly HashSet<int> chosenTypes = [], chosenStats = [];
    private readonly List<string?> places = [null];
    private readonly List<(int Nature, int? Raises)> natures = [(-1, null)];
    private readonly string game;
    private readonly string? made;
    private readonly Func<Task<PokemonBoxes?>> read;
    private readonly Func<Task<SpeciesAtlas?>>? readAtlas;
    private PokemonBoxes boxes = null!;
    private SpeciesAtlas? atlas;
    private int[] leasts = [];
    private int chosen = -1;
    private int filling;
    private bool started, changingAll;

    // Made: "randomizado" or "juego con parche", null for an original. ReadAtlas: the types, moves and abilities as they are in the ROM, which come later; null when they cannot be read.
    // Write: puts other EVs in the save, and tells what went wrong; null when nothing can be changed here. Editing: opened for that.
    public BoxesPage(string game, string? made, Func<Task<PokemonBoxes?>> read, Func<Task<SpeciesAtlas?>>? readAtlas,
        Func<IReadOnlyList<PokemonEvs.Change>, SpeciesAtlas?, Task<string?>>? write = null, bool editing = false)
    {
        (this.game, this.made, this.read, this.readAtlas, this.write, this.editing) = (game, made, read, readAtlas, write, editing && write is not null);
        var title = this.editing ? "Editar Pokémon de las cajas" : "Tus cajas";
        AutomationProperties.SetName(this, title);
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        (var page, var back) = Pieces.Page(title, Color.FromRgb(0x2B, 0x4C, 0x7E), body);
        heading = ((DockPanel)((Border)page.Children[0]).Child).Children.OfType<TextBlock>().First();
        DockPanel.SetDock(side, Dock.Right);
        page.Children.Insert(1, side);
        BuildBar();
        DockPanel.SetDock(bar, Dock.Bottom);
        page.Children.Insert(1, bar);
        Content = page;
        back.Click += (_, _) =>
        {
            if (writing) return;
            if (pending.Count > 0 && !Dialog.Yes(this, title, "¿Salir sin guardar los cambios?", $"{Waiting()} con EVs que aún no están en tu partida.", "_Salir sin guardar", "_Seguir aquí", careful: true)) return;
            BackRequested?.Invoke();
        };
        body.Children.Add(Text($"Leyendo tu equipo y tus cajas de «{game}»…", 13.5, "MutedBrush", margin: new Thickness(4)));
        SizeChanged += (_, _) => FitSide();
        Loaded += async (_, _) =>
        {
            // Back from the sheet of a species: everything is as it was.
            if (started)
            {
                (cells.GetValueOrDefault(chosen) ?? back).Focus();
                return;
            }
            started = true;
            back.Focus();
            await Start();
        };
    }

    public event Action? BackRequested;
    // The sheet of a species. Without anybody listening, it is not offered.
    public event Action<int>? SheetRequested;

    private void FitSide() => side.Width = editing ? Math.Clamp(ActualWidth * 0.54, 330, EditingWidth) : ActualWidth < 900 ? 262 : SideWidth;

    private static ComboBox Choice(string name, double width)
    {
        var choice = new ComboBox { Width = width, MinHeight = 34, Margin = new Thickness(0, 0, 8, 8), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(choice, name);
        return choice;
    }

    private async Task Start()
    {
        var found = await read();
        body.Children.Clear();
        if (found is null)
        {
            body.Children.Add(Empty("Aquí verás a todos tus Pokémon, los del equipo y los de las cajas, en cuanto guardes la partida dentro del juego."));
            return;
        }
        boxes = found;
        Build();
        // Also of what looks like an original: it may have been changed outside the app, and its ROM has the last word.
        reading = readAtlas is not null;
        atlas = readAtlas is null ? null : await readAtlas();
        reading = false;
        if (atlas is null)
        {
            if (!boxes.KnowsTypes) ShowTypes($"No se han podido leer los tipos de este {made ?? "juego"}.");
            if (editing && !CanEdit(boxes.All[chosen])) side.Child = Sheet(boxes.All[chosen]);
            return;
        }
        var before = boxes;
        boxes = boxes.With(atlas);
        if (!boxes.SameAs(before))
        {
            ShowTypes(null);
            // What was asked may have another answer now.
            Fill();
        }
        var inside = side.IsKeyboardFocusWithin;
        side.Child = Sheet(boxes.All[chosen]);
        if (inside) (editing ? firstSlider : (UIElement?)sheet)?.Focus();
    }

    private void Build()
    {
        body.Children.Add(Text(game, 20, "TextBrush", FontWeights.SemiBold, new Thickness(4, 0, 0, 0)));
        body.Children.Add(Text(boxes.SavedAt is { } saved ? $"Tal como están en tu último guardado, de {MainWindow.When(saved)}." : "Tal como están ahora mismo en la partida.", 13, "MutedBrush", margin: new Thickness(4, 0, 0, 10)));

        search.SetResourceReference(ForegroundProperty, "TextBrush");
        search.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "TextBrush");
        AutomationProperties.SetName(search, "Buscar por nombre, movimiento, habilidad u objeto");
        search.ToolTip = boxes.HasAbilities ? "Por nombre, número, movimiento, habilidad u objeto" : "Por nombre, número o movimiento";
        search.TextChanged += (_, _) => Fill();
        var glass = Text("🔍", 13, "MutedBrush", margin: new Thickness(0, 0, 7, 0));
        (glass.FontFamily, glass.VerticalAlignment) = (new FontFamily("Segoe UI Emoji, Segoe UI Symbol"), VerticalAlignment.Center);

        place.Items.Add("Todas las cajas");
        foreach (var one in boxes.Places)
        {
            place.Items.Add($"{one.Name}  ({one.Count})");
            places.Add(one.Name);
        }
        if (boxes.HasNatures)
        {
            nature.Items.Add("Cualquier naturaleza");
            void Add(string words, int which, int? raises) { nature.Items.Add(words); natures.Add((which, raises)); }
            for (var stat = 1; stat <= 5; stat++) Add($"Que sube {EvolutionPage.StatNames[stat]}", -1, stat);
            Add("Que no cambia nada", -1, 0);
            foreach (var (which, name) in boxes.All.Where(mon => mon.Nature >= 0).Select(mon => mon.Nature).Distinct().Select(which => (which, PokemonBoxes.NatureName(which))).OrderBy(one => one.Item2, StringComparer.Create(Spanish, true)))
                Add(PokemonBoxes.Effect(which) is var (up, down) ? $"{name}  (+{EvolutionPage.StatNames[up]}, −{EvolutionPage.StatNames[down]})" : name, which, null);
        }
        else nature.Visibility = Visibility.Collapsed;
        foreach (var words in new[] { "Ordenar por caja", "Ordenar por nivel", "Ordenar por IVs", "Ordenar por número", "Ordenar por nombre" }) order.Items.Add(words);
        body.Children.Add(new WrapPanel { Margin = new Thickness(4, 0, 0, 0), Children =
        {
            new Border { CornerRadius = new CornerRadius(10), Background = Glass(0x1C), Padding = new Thickness(11, 0, 11, 0), Margin = new Thickness(0, 0, 8, 8), Width = 230, Child = new DockPanel { Children = { glass, search } } },
            place, nature, order,
        } });

        body.Children.Add(kinds);
        ShowTypes(boxes.KnowsTypes ? null : readAtlas is null ? $"No se pueden leer los tipos de este {made ?? "juego"}." : $"Leyendo los tipos de este {made ?? "juego"}…");

        TextBlock Caption(string words) { var caption = Text(words, 13.5, "TextBrush", margin: new Thickness(0, 0, 8, 8)); caption.VerticalAlignment = VerticalAlignment.Center; return caption; }
        leasts = boxes.HighestIv == 31 ? [31, 25, 20, 15] : [15, 12, 10, 7];
        foreach (var value in leasts) least.Items.Add(value == boxes.HighestIv ? $"{value}" : $"{value} o más");
        values.Children.Add(Caption("Con IVs de"));
        values.Children.Add(least);
        values.Children.Add(Caption("en"));
        foreach (var stat in boxes.IvStats)
        {
            var chip = Chip(new StackPanel { Children = { Text(StatName(stat), 13, "TextBrush", FontWeights.SemiBold) } }, StatName(stat));
            chip.Margin = new Thickness(0, 0, 6, 8);
            chip.Click += (_, _) => Toggle(chosenStats, stat);
            values.Children.Add(chip);
            stats.Add((chip, stat));
        }
        body.Children.Add(values);

        foreach (var choice in new[] { place, order, nature, least })
        {
            choice.SelectedIndex = 0;
            choice.SelectionChanged += (_, _) => Fill();
        }
        living.Visibility = boxes.All.Any(mon => mon.Fallen) ? Visibility.Visible : Visibility.Collapsed;
        living.Click += (_, _) => Fill();
        count.VerticalAlignment = VerticalAlignment.Center;
        clear.Margin = new Thickness(0);
        clear.Click += (_, _) => Clear();
        body.Children.Add(new WrapPanel { Margin = new Thickness(4, 2, 0, 0), MinHeight = 30, Children = { count, living, clear } });
        body.Children.Add(shown);
        Trim();
        Fill();
        // Those of the boxes are what one comes to change.
        Choose((editing ? boxes.All.Where(mon => !mon.Egg).OrderBy(mon => mon.Fallen).ThenBy(mon => mon.Box < 0).FirstOrDefault() : null)?.Id ?? boxes.All[0].Id);
        ShowBar();
        Begin();
    }

    // Writing is the quickest, but not with a controller. What has just been put is measured before it can be reached.
    private void Begin() => Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
    {
        if (PadGuide.InUse && cells.Count > 0) (cells.GetValueOrDefault(chosen) ?? cells.Values.First()).Focus();
        else search.Focus();
        PadGuide.Arrive();
    });

    // Before the third generation there is one Special for both.
    private string StatName(int stat) => stat == 3 && boxes.IvStats.Count == 5 ? "Especial" : EvolutionPage.StatNames[stat];

    private static Button Chip(UIElement words, string name)
    {
        var chip = new Button { Content = words, Padding = new Thickness(12, 6, 12, 7), MinHeight = 0, Margin = new Thickness(0, 0, 6, 6), Style = (Style)Application.Current.FindResource("QuietButton") };
        AutomationProperties.SetName(chip, name);
        return chip;
    }

    // Only the types that somebody has. Words: why they are not there.
    private void ShowTypes(string? words)
    {
        kinds.Children.Clear();
        types.Clear();
        if (words is not null)
        {
            kinds.Children.Add(Text(words, 13, "MutedBrush", margin: new Thickness(0, 4, 0, 8)));
            return;
        }
        foreach (var type in boxes.All.SelectMany(mon => mon.Types).Distinct().Order())
        {
            var dot = new Ellipse { Width = 9, Height = 9, Margin = new Thickness(0, 1, 7, 0), VerticalAlignment = VerticalAlignment.Center };
            var chip = Chip(new StackPanel { Orientation = Orientation.Horizontal, Children = { dot, Text(SpeciesPage.TypeName(type), 13, "TextBrush", FontWeights.SemiBold) } }, $"Tipo {SpeciesPage.TypeName(type)}");
            chip.ToolTip = $"{boxes.All.Count(mon => mon.Types.Contains(type))} de este tipo";
            chip.Click += (_, _) => Toggle(chosenTypes, type);
            kinds.Children.Add(chip);
            types.Add((chip, type));
        }
        Light();
    }

    private void Toggle(HashSet<int> set, int value)
    {
        if (!set.Remove(value)) set.Add(value);
        Fill();
    }

    private void Light()
    {
        foreach (var (chip, type) in types)
        {
            var on = chosenTypes.Contains(type);
            var (color, ink) = SpeciesPage.TypeColors(type);
            var words = (StackPanel)chip.Content;
            ((Ellipse)words.Children[0]).Fill = on ? ink : color;
            if (on) chip.Background = color;
            else chip.SetResourceReference(BackgroundProperty, "SurfaceBrush");
            if (on) ((TextBlock)words.Children[1]).Foreground = ink;
            else ((TextBlock)words.Children[1]).SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            AutomationProperties.SetItemStatus(chip, on ? "elegido" : "");
        }
        foreach (var (chip, stat) in stats)
        {
            var on = chosenStats.Contains(stat);
            chip.SetResourceReference(BackgroundProperty, on ? "MintBrush" : "SurfaceBrush");
            ((TextBlock)((StackPanel)chip.Content).Children[0]).SetResourceReference(TextBlock.ForegroundProperty, on ? "AccentTextBrush" : "TextBrush");
            AutomationProperties.SetItemStatus(chip, on ? "elegido" : "");
        }
    }

    private PokemonBoxes.Filter Asked => new()
    {
        Words = search.Text, Place = places[Math.Max(0, place.SelectedIndex)], Types = chosenTypes, Stats = chosenStats, Least = leasts[Math.Max(0, least.SelectedIndex)], Living = living.IsChecked == true,
        Nature = natures[Math.Max(0, nature.SelectedIndex)].Nature, Raises = natures[Math.Max(0, nature.SelectedIndex)].Raises,
    };

    private void Clear()
    {
        changingAll = true;
        search.Text = "";
        place.SelectedIndex = least.SelectedIndex = 0;
        if (boxes.HasNatures) nature.SelectedIndex = 0;
        chosenTypes.Clear();
        chosenStats.Clear();
        living.IsChecked = false;
        changingAll = false;
        Fill();
        // Its button is not there any more.
        Begin();
    }

    private async void Fill()
    {
        if (changingAll) return;
        var turn = ++filling;
        var by = (PokemonBoxes.Order)Math.Max(0, order.SelectedIndex);
        var asked = Asked;
        var found = boxes.Find(asked, by);
        var everybody = boxes.All.Count;
        // An egg has no EVs to change.
        if (editing) (found, everybody) = ([.. found.Where(mon => !mon.Egg)], boxes.All.Count(mon => !mon.Egg));
        Light();
        count.Text = found.Count == everybody ? $"{found.Count} Pokémon" : $"{found.Count} de {everybody} Pokémon";
        clear.Visibility = asked.Words.Trim().Length > 0 || asked.Place is not null || asked.Living || asked.Nature >= 0 || asked.Raises is not null || asked.Types.Count + asked.Stats.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        shown.Children.Clear();
        cells.Clear();
        marks.Clear();
        if (found.Count == 0) shown.Children.Add(Text("Ninguno cumple todo eso.", 13.5, "MutedBrush", margin: new Thickness(4, 8, 0, 0)));
        var drawn = 0;
        // In the order of the boxes, each of them apart.
        foreach (var group in found.GroupBy(mon => by == PokemonBoxes.Order.Box ? mon.Place : ""))
        {
            if (by == PokemonBoxes.Order.Box) shown.Children.Add(Heading($"{group.Key}  ·  {group.Count()}", 15));
            var panel = new CardsPanel { MinimumCard = 88, MaximumCard = 118 };
            shown.Children.Add(panel);
            foreach (var mon in group)
            {
                panel.Children.Add(cells[mon.Id] = Cell(mon, by));
                if (++drawn % Batch != 0) continue;
                await Dispatcher.Yield(DispatcherPriority.Background);
                // Something else has been asked meanwhile.
                if (turn != filling) return;
            }
        }
    }

    private Button Cell(PokemonBoxes.Mon mon, PokemonBoxes.Order by)
    {
        var name = Line(mon.Name, 11.5, "TextBrush");
        name.TextAlignment = TextAlignment.Center;
        var level = mon.Egg ? "" : by == PokemonBoxes.Order.Ivs ? $"{boxes.TotalOf(mon)} de {boxes.HighestTotal}" : $"Nv. {mon.Level}";
        var top = new Grid { Children = { Picture(mon, 58) } };
        if (mon.Shiny) top.Children.Add(new TextBlock { Text = "★", FontSize = 14, Foreground = Star, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 4, 0) });
        var all = new StackPanel { Children = { top, name }, Opacity = mon.Fallen ? 0.45 : 1 };
        if (editing && !mon.Egg) all.Children.Add(CellEvs(mon, top));
        else all.Children.Add(Text(level, 11, "MutedBrush", align: TextAlignment.Center));
        var cell = new Button { Style = (Style)Application.Current.FindResource("QuietButton"), Padding = new Thickness(4, 2, 4, 5), HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = all, Margin = new Thickness(3) };
        AutomationProperties.SetName(cell, mon.Egg ? $"Huevo, {mon.Place}" : $"{mon.Name}{(mon.Name == mon.Kind ? "" : $", {mon.Kind}")}, nivel {mon.Level}, {mon.Place}{(mon.Shiny ? ", variocolor" : "")}{(mon.Fallen ? ", caído" : "")}");
        cell.SizeChanged += (_, e) => all.Width = Math.Max(0, e.NewSize.Width - 10);
        cell.Click += (_, _) =>
        {
            Choose(mon.Id);
            // With the controller, the way to the sliders goes over other Pokémon.
            if (editing && PadGuide.InUse) firstSlider?.Focus();
        };
        cell.GotKeyboardFocus += (_, _) => Choose(mon.Id);
        if (mon.Id == chosen) cell.Background = Glass(0x22);
        return cell;
    }

    private static readonly SolidColorBrush Star = SpeciesPage.Frozen("#FFD66B"), Up = SpeciesPage.Frozen("#FF8A80"), Down = SpeciesPage.Frozen("#8EC5FF");

    private static FrameworkElement Picture(PokemonBoxes.Mon mon, double size)
    {
        if (mon.Egg)
            return new Path { Data = Geometry.Parse("M12,2 C16.5,2 20,9.5 20,14.5 A8,7.5 0 0 1 4,14.5 C4,9.5 7.5,2 12,2 Z"), Fill = SpeciesPage.Frozen("#EFE6D0"), Stretch = Stretch.Uniform, Height = size * 0.6, Margin = new Thickness(0, size * 0.2, 0, size * 0.2), HorizontalAlignment = HorizontalAlignment.Center };
        return SpeciesPage.Picture(mon.Species, size);
    }

    private void Choose(int id)
    {
        if (chosen == id) return;
        if (cells.GetValueOrDefault(chosen) is { } before) before.ClearValue(BackgroundProperty);
        chosen = id;
        if (cells.GetValueOrDefault(id) is { } now) now.Background = Glass(0x22);
        side.Child = Sheet(boxes.All[id]);
        side.Visibility = Visibility.Visible;
    }

    private Border Sheet(PokemonBoxes.Mon mon)
    {
        firstSlider = null;
        if (editing && !mon.Egg) return Editor(mon);
        var name = Text(mon.Name, 20, "TextBrush", FontWeights.SemiBold, align: TextAlignment.Center);
        if (mon.Shiny) name.Inlines.Add(new Run("  ★") { Foreground = Star });
        var all = new StackPanel { Children = { Picture(mon, 92), name } };
        if (mon.Egg) all.Children.Add(Text($"{Where(mon)}. Hasta que nazca no se sabe qué lleva dentro.", 13, "MutedBrush", align: TextAlignment.Center));
        else
        {
            var gender = mon.Gender switch { 0 => " ♂", 1 => " ♀", _ => "" };
            all.Children.Add(Text($"{(mon.Name == mon.Kind ? "" : mon.Kind + " · ")}Nv. {mon.Level}{gender}", 13.5, "TextBrush", align: TextAlignment.Center));
            var pills = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(6, 6, 0, 4) };
            foreach (var type in mon.Types) pills.Children.Add(SpeciesPage.TypePill(type));
            if (mon.Types.Count > 0) all.Children.Add(pills);
            all.Children.Add(Text(Where(mon) + (mon.Fallen ? "  ·  Caído" : "") + (mon.Item.Length > 0 ? $"  ·  Lleva {mon.Item}" : ""), 12.5, "MutedBrush", align: TextAlignment.Center));
            if (SheetRequested is not null)
            {
                sheet = SpeciesPage.Small($"Ficha de {mon.Kind}", false);
                (sheet.HorizontalAlignment, sheet.Margin, sheet.Background) = (HorizontalAlignment.Center, new Thickness(0, 7, 0, 0), Glass(0x1C));
                sheet.Click += (_, _) => SheetRequested?.Invoke(mon.Species);
                all.Children.Add(sheet);
            }
            if (mon.Nature >= 0) all.Children.Add(Nature(mon.Nature));
            if (mon.Ability > 0) all.Children.Add(Ability(mon));
            all.Children.Add(Values(mon));
            if (boxes.HasEvs) all.Children.Add(Efforts(mon));
            if (mon.Moves.Count > 0) all.Children.Add(Moves(mon));
        }
        return Panel(new ScrollViewer { Content = all, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Margin = new Thickness(0, 0, -8, 0), Padding = new Thickness(0, 0, 8, 0) });
    }

    private static string Where(PokemonBoxes.Mon mon) => mon.Place == PokemonBoxes.Team ? "En tu equipo" : $"En «{mon.Place}»";

    private static TextBlock Title(string words)
    {
        var title = Text(words, 14, "TextBrush", FontWeights.SemiBold, new Thickness(0, 9, 0, 1));
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
        return title;
    }

    private static StackPanel Nature(int nature)
    {
        var line = Text("", 13, "TextBrush");
        line.Inlines.Add(new Run(PokemonBoxes.NatureName(nature)));
        if (PokemonBoxes.Effect(nature) is var (up, down))
        {
            line.Inlines.Add(new Run($"   +{EvolutionPage.StatNames[up]}") { Foreground = Up });
            line.Inlines.Add(new Run($"   −{EvolutionPage.StatNames[down]}") { Foreground = Down });
        }
        else line.Inlines.Add(new Run("   no cambia nada") { Foreground = (Brush)Application.Current.FindResource("MutedBrush") });
        return new StackPanel { Children = { Title("Naturaleza"), line } };
    }

    private static StackPanel Ability(PokemonBoxes.Mon mon)
    {
        var line = Text("", 13, "TextBrush");
        line.Inlines.Add(new Run(PokemonBoxes.AbilityName(mon.Ability) + (mon.Slot == 2 ? " (oculta)" : "")));
        if (EvolutionPage.AbilityTexts.TryGetValue(mon.Ability, out var about)) line.Inlines.Add(new Run("  " + about) { Foreground = (Brush)Application.Current.FindResource("MutedBrush"), FontSize = 12.5 });
        return new StackPanel { Children = { Title("Habilidad"), line } };
    }

    private StackPanel Values(PokemonBoxes.Mon mon)
    {
        var all = new StackPanel { Children = { Title($"IVs  ·  {boxes.TotalOf(mon)} de {boxes.HighestTotal}") } };
        var effect = PokemonBoxes.Effect(mon.Nature);
        foreach (var stat in boxes.IvStats)
        {
            // Those of the first two generations go up to 15.
            var (value, part) = (mon.Ivs[stat], boxes.HighestIv == 31 ? mon.Ivs[stat] : mon.Ivs[stat] * 2 + 1);
            var row = new Grid { Margin = new Thickness(0, 2, 0, 0) };
            foreach (var width in new[] { new GridLength(72), new GridLength(28), new GridLength(1, GridUnitType.Star) }) row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            void Put(UIElement what, int column) { Grid.SetColumn(what, column); row.Children.Add(what); }
            var name = Text(StatName(stat), 12.5, "MutedBrush");
            if (effect is var (up, down) && (stat == up || stat == down)) name.Foreground = stat == up ? Up : Down;
            Put(name, 0);
            Put(Text(value.ToString(CultureInfo.InvariantCulture), 12.5, "TextBrush", FontWeights.Bold), 1);
            var bar = new Grid { Height = 8, VerticalAlignment = VerticalAlignment.Center };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(value, 0.01), GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(boxes.HighestIv + 0.01 - value, GridUnitType.Star) });
            var rail = new Border { CornerRadius = new CornerRadius(4), Background = Glass(0x1C) };
            Grid.SetColumnSpan(rail, 2);
            bar.Children.Add(rail);
            bar.Children.Add(new Border { CornerRadius = new CornerRadius(4), Background = SpeciesPage.Frozen(part >= 31 ? "#7FE0A0" : part >= 25 ? "#BFEAA9" : part >= 15 ? "#FFD28A" : part >= 6 ? "#FFAB91" : "#FF8A80") });
            Put(bar, 2);
            AutomationProperties.SetName(row, $"{StatName(stat)}: {value} de {boxes.HighestIv}");
            all.Children.Add(row);
        }
        return all;
    }

    private StackPanel Moves(PokemonBoxes.Mon mon)
    {
        const int hiddenPower = 237;
        var all = new StackPanel { Children = { Title("Movimientos") } };
        foreach (var number in mon.Moves)
        {
            // In a changed game, as its ROM says.
            var known = atlas?.Moves.Find(number);
            var type = number == hiddenPower && mon.HiddenPower >= 0 ? mon.HiddenPower : boxes.KnowsTypes ? known?.TypeIndex ?? boxes.TypeOf(number) : -1;
            var row = new Grid { Margin = new Thickness(0, 0, 0, 3), ToolTip = EvolutionPage.MoveTexts.GetValueOrDefault(number), Background = Brushes.Transparent };
            foreach (var width in new[] { new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto }) row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            void Put(FrameworkElement what, int column) { what.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(what, column); row.Children.Add(what); }
            var name = Line(PokemonBoxes.MoveName(number), 13, "TextBrush");
            name.ToolTip = null;
            Put(name, 0);
            if (known is { Power: > 1 }) Put(Text($"Pot. {known.Power}", 12, "MutedBrush", margin: new Thickness(6, 0, 8, 0)), 1);
            if (type is >= 0 and < 18) Put(SpeciesPage.TypePill(type, 11), 2);
            AutomationProperties.SetName(row, PokemonBoxes.MoveName(number) + (type is >= 0 and < 18 ? $", {SpeciesPage.TypeName(type)}" : ""));
            all.Children.Add(row);
        }
        return all;
    }
}
