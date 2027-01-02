using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;
using Part = LauncherDIY.Core.SpeciesAtlas.Part;

namespace LauncherDIY.App;

// The sheet of any Pokémon, had or not: what it is like in this very game, and what a randomized copy or a patch changed from the original.
internal sealed class SpeciesPage : UserControl
{
    private static readonly SolidColorBrush Changed = Frozen("#FFD28A"), Better = Frozen("#7FE0A0"), Worse = Frozen("#FF8A80");
    private readonly StackPanel body = new() { Margin = new Thickness(0, 0, 10, 10) };
    private readonly Border side = new() { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
    private readonly CardsPanel cells = new() { MinimumCard = 88, MaximumCard = 118, Margin = new Thickness(0, 4, 0, 0) };
    private readonly WrapPanel regions = new() { Margin = new Thickness(4, 0, 0, 2) };
    private readonly TextBox search = new() { BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0, 7, 0, 7), MinWidth = 120 };
    private readonly List<Button> chips = [];
    private readonly Dictionary<int, bool> different = [];
    private readonly string game;
    private readonly string? made;
    private readonly int? first;
    private SpeciesAtlas atlas = null!;
    private SpeciesAtlas? original;
    private int region;
    private int chosen;
    private int chosenForm;

    // Made: "randomizado" or "juego con parche", null for an original. First: the species to begin with.
    public SpeciesPage(string game, string? made, Func<Task<(SpeciesAtlas? Now, SpeciesAtlas? Before)>> read, int? first = null)
    {
        (this.game, this.made, this.first) = (game, made, first);
        AutomationProperties.SetName(this, "Ficha de Pokémon");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        (var page, var back) = Pieces.Page("Ficha de Pokémon", Color.FromRgb(0x5A, 0x2F, 0x55), body);
        DockPanel.SetDock(side, Dock.Right);
        page.Children.Insert(1, side);
        Content = page;
        back.Click += (_, _) => BackRequested?.Invoke();
        body.Children.Add(Text($"Leyendo los Pokémon de «{game}»…", 13.5, "MutedBrush", margin: new Thickness(4)));
        search.SetResourceReference(ForegroundProperty, "TextBrush");
        search.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "TextBrush");
        search.TextChanged += (_, _) => FillCells();
        AutomationProperties.SetName(search, "Buscar Pokémon por nombre o número");
        SizeChanged += (_, e) => side.Width = Math.Clamp(e.NewSize.Width * 0.54, 300, 700);
        Loaded += async (_, _) =>
        {
            if (atlas is not null) return;
            back.Focus();
            var (now, before) = await read();
            body.Children.Clear();
            if (now is null) body.Children.Add(Empty("No se han podido leer los Pokémon de este juego."));
            else Fill(now, before);
        };
    }

    public event Action? BackRequested;
    public event Action<int>? WhereRequested;

    internal static SolidColorBrush Frozen(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }

    private void Fill(SpeciesAtlas now, SpeciesAtlas? before)
    {
        (atlas, original) = (now, before);
        if (original is not null)
            foreach (var species in atlas.Species) different[species] = atlas.Changed(original, species, 0) != Part.None;
        var count = different.Values.Count(yes => yes);
        body.Children.Add(Text(game, 20, "TextBrush", FontWeights.SemiBold, new Thickness(4, 0, 0, 0)));
        body.Children.Add(Text(made is null ? "Tal como son en el juego original."
            : original is null ? $"Tal como son en este {made}. Añade el juego original a la biblioteca para ver también qué ha cambiado."
            : count == 0 ? $"Tal como son en este {made}: sus datos son los del juego original."
            : $"Tal como son en este {made}. En amarillo, lo que cambia respecto al original: {(count == atlas.Species.Count ? "todos tienen algo distinto" : $"{count} de {atlas.Species.Count} tienen algo distinto")}.",
            13, "MutedBrush", margin: new Thickness(4, 0, 0, 8)));
        var glass = Text("🔍", 13, "MutedBrush", margin: new Thickness(0, 0, 7, 0));
        (glass.FontFamily, glass.VerticalAlignment) = (new FontFamily("Segoe UI Emoji, Segoe UI Symbol"), VerticalAlignment.Center);
        body.Children.Add(new Border { CornerRadius = new CornerRadius(10), Background = Glass(0x1C), Padding = new Thickness(11, 0, 11, 0), Margin = new Thickness(4, 0, 4, 8), Width = 300, HorizontalAlignment = HorizontalAlignment.Left,
            Child = new DockPanel { Children = { glass, search } } });
        void Add(string words, string name, int at)
        {
            var chip = new Button { Content = Text(words, 13, "TextBrush", FontWeights.SemiBold), Tag = at, Padding = new Thickness(12, 6, 12, 7), MinHeight = 0, Margin = new Thickness(0, 0, 6, 6), Style = (Style)Application.Current.FindResource("QuietButton") };
            AutomationProperties.SetName(chip, name);
            chip.Click += (_, _) => { region = at; search.Text = ""; FillCells(); };
            regions.Children.Add(chip);
            chips.Add(chip);
        }
        if (count > 0 && count < atlas.Species.Count) Add($"Con cambios  {count}", $"Con cambios: {count} Pokémon", -1);
        for (var i = 0; i < PersonalDex.Regions.Count; i++)
        {
            var (name, from, to) = PersonalDex.Regions[i];
            var here = atlas.Species.Count(species => species >= from && species <= to);
            if (here > 0) Add($"{name}  {here}", $"{name}: {here} Pokémon", i);
        }
        var start = first is { } wanted && atlas.Species.Contains(wanted) ? wanted : atlas.Species[0];
        region = Math.Max(0, PersonalDex.Regions.ToList().FindIndex(one => start >= one.First && start <= one.Last));
        body.Children.Add(regions);
        body.Children.Add(cells);
        FillCells();
        Choose(start);
        chips[0].Focus();
    }

    private void FillCells()
    {
        if (atlas is null) return;
        var typed = SearchPalette.Fold(search.Text.Trim());
        foreach (var chip in chips)
        {
            var on = typed.Length == 0 && (int)chip.Tag == region;
            chip.SetResourceReference(BackgroundProperty, on ? "MintBrush" : "SurfaceBrush");
            ((TextBlock)chip.Content).SetResourceReference(TextBlock.ForegroundProperty, on ? "AccentTextBrush" : "TextBrush");
        }
        cells.Children.Clear();
        var shown = typed.Length > 0
            ? atlas.Species.Where(species => int.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? species == number : SearchPalette.Fold(NameOf(species)).Contains(typed, StringComparison.Ordinal))
            : region < 0 ? atlas.Species.Where(species => different.GetValueOrDefault(species))
            : atlas.Species.Where(species => species >= PersonalDex.Regions[region].First && species <= PersonalDex.Regions[region].Last);
        foreach (var species in shown) cells.Children.Add(Cell(species));
        if (cells.Children.Count == 0) cells.Children.Add(Text("Ninguno.", 13.5, "MutedBrush", margin: new Thickness(4, 8, 0, 0)));
    }

    private Button Cell(int species)
    {
        var name = Line(NameOf(species), 11.5, "TextBrush");
        name.TextAlignment = TextAlignment.Center;
        var all = new StackPanel { Children = { Picture(species, 58), name } };
        var cell = new Button { Style = (Style)Application.Current.FindResource("QuietButton"), Padding = new Thickness(4, 2, 4, 5), HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = all, Margin = new Thickness(3) };
        AutomationProperties.SetName(cell, NameOf(species));
        cell.SizeChanged += (_, e) => all.Width = Math.Max(0, e.NewSize.Width - 10);
        cell.Click += (_, _) => Choose(species);
        cell.GotKeyboardFocus += (_, _) => Choose(species);
        return cell;
    }

    internal static FrameworkElement Picture(int species, double size)
    {
        if (EvolutionPage.Sprite(species) is not { } sprite) return new Border { Width = size, Height = size };
        var picture = new Image { Source = sprite, Width = size, Height = size };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        return picture;
    }

    private void Choose(int species, int form = 0)
    {
        if (chosen == species && chosenForm == form) return;
        (chosen, chosenForm) = (species, form);
        var all = new StackPanel();
        all.Children.Add(Header(species, form));
        all.Children.Add(Stats(species, form));
        if (atlas.Evolutions.HasAbilities && atlas.Generation >= 3) all.Children.Add(Abilities(species, form));
        all.Children.Add(Evolution(species, form));
        all.Children.Add(Learnset(species, form));
        if (Machines(species, form) is { } machines) all.Children.Add(machines);
        side.Child = Panel(new ScrollViewer { Content = all, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Margin = new Thickness(0, 0, -8, 0), Padding = new Thickness(0, 0, 10, 0) });
        side.Visibility = Visibility.Visible;
    }

    private DockPanel Header(int species, int form)
    {
        var picture = Picture(species, 112);
        picture.Margin = new Thickness(-4, -4, 12, 0);
        picture.VerticalAlignment = VerticalAlignment.Top;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Text(NameOf(species), 23, "TextBrush", FontWeights.SemiBold), Text($"N.º {species:000}", 12.5, "MutedBrush") } };
        var kinds = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        foreach (var type in atlas.Types(species, form)) kinds.Children.Add(TypePill(type));
        if (original is not null && atlas.Changed(original, species, form).HasFlag(Part.Types))
            kinds.Children.Add(Before(string.Join(" y ", original.Types(species, form).Select(TypeName))));
        words.Children.Add(kinds);
        var forms = atlas.Forms(species);
        var actions = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        if (forms.Count > 1)
            foreach (var shape in forms)
            {
                var chip = Small(shape.Name, shape.Form == form);
                chip.Click += (_, _) =>
                {
                    Choose(species, shape.Form);
                    // The buttons are other ones now.
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => FindSmall(side, shape.Name)?.Focus());
                };
                actions.Children.Add(chip);
            }
        var where = Small("¿Dónde sale?", false);
        where.Click += (_, _) => WhereRequested?.Invoke(species);
        actions.Children.Add(where);
        words.Children.Add(actions);
        return new DockPanel { Children = { picture, words } };
    }

    private static Button? FindSmall(DependencyObject from, string name)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child is Button button && AutomationProperties.GetName(button) == name) return button;
            if (FindSmall(child, name) is { } found) return found;
        }
        return null;
    }

    internal static Button Small(string words, bool on)
    {
        var chip = new Button { Content = Text(words, 12.5, on ? "AccentTextBrush" : "TextBrush", FontWeights.SemiBold), Padding = new Thickness(10, 4, 10, 5), MinHeight = 0, Margin = new Thickness(0, 4, 6, 0), Style = (Style)Application.Current.FindResource("QuietButton") };
        chip.SetResourceReference(BackgroundProperty, on ? "MintBrush" : "HoverBrush");
        AutomationProperties.SetName(chip, words);
        return chip;
    }

    internal static string TypeName(int type) => PKHeX.Core.GameInfo.GetStrings("es").Types[type];

    // The colour of a type and that of the letters over it: dark on the light ones.
    internal static (SolidColorBrush Color, SolidColorBrush Ink) TypeColors(int type)
    {
        var brush = Frozen(EvolutionPage.Types[type].Color);
        var color = brush.Color;
        return (brush, (0.299 * color.R + 0.587 * color.G + 0.114 * color.B) / 255 > 0.6 ? Frozen("#1B1D2C") : Brushes.White);
    }

    internal static Border TypePill(int type, double size = 12.5)
    {
        var (color, ink) = TypeColors(type);
        return new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 2, 9, 3), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, Background = color,
            Child = new TextBlock { Text = TypeName(type), FontSize = size, FontWeight = FontWeights.Bold, Foreground = ink } };
    }

    private static TextBlock Before(string words) => new() { Text = $"Antes: {words}", FontSize = 12.5, Foreground = Changed, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };

    // The title of each part, and whether the variant changed it.
    private static TextBlock Title(string words, bool changed)
    {
        var title = Text(words, 14.5, "TextBrush", FontWeights.SemiBold, new Thickness(0, 14, 0, 4));
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
        if (changed) title.Inlines.Add(new System.Windows.Documents.Run("   cambiado") { FontSize = 12, FontWeight = FontWeights.Normal, Foreground = Changed });
        return title;
    }

    private bool Has(int species, int form, Part part) => original is not null && atlas.Changed(original, species, form).HasFlag(part);

    private StackPanel Stats(int species, int form)
    {
        var now = atlas.Stats(species, form) ?? new int[6];
        var before = original?.Stats(species, form);
        // The first generation has one Special for both.
        var shown = atlas.Generation == 1 ? new[] { 0, 1, 2, 3, 5 } : [0, 1, 2, 3, 4, 5];
        int Total(int[] all) => shown.Sum(i => all[i]);
        var changed = Has(species, form, Part.Stats);
        var all = new StackPanel { Children = { Title($"Estadísticas base · {Total(now)}" + (changed && Total(before!) != Total(now) ? $" (antes: {Total(before!)})" : ""), changed) } };
        foreach (var i in shown)
        {
            var (value, name) = (now[i], atlas.Generation == 1 && i == 3 ? "Especial" : EvolutionPage.StatNames[i]);
            var row = new Grid { Margin = new Thickness(0, 2, 0, 0) };
            foreach (var width in new[] { new GridLength(72), new GridLength(34), new GridLength(1, GridUnitType.Star), new GridLength(before is null ? 0 : 44) }) row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            void Put(UIElement part, int column) { Grid.SetColumn(part, column); row.Children.Add(part); }
            Put(Text(name, 12.5, "MutedBrush"), 0);
            Put(Text(value.ToString(CultureInfo.InvariantCulture), 12.5, "TextBrush", FontWeights.Bold), 1);
            var full = Math.Min(value, 180);
            var bar = new Grid { Height = 8, VerticalAlignment = VerticalAlignment.Center };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(full, 1), GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180.001 - full, GridUnitType.Star) });
            var rail = new Border { CornerRadius = new CornerRadius(4), Background = Glass(0x1C) };
            Grid.SetColumnSpan(rail, 2);
            bar.Children.Add(rail);
            bar.Children.Add(new Border { CornerRadius = new CornerRadius(4), Background = Frozen(value >= 120 ? "#7FE0A0" : value >= 100 ? "#BFEAA9" : value >= 80 ? "#FFD28A" : value >= 60 ? "#FFAB91" : "#FF8A80") });
            Put(bar, 2);
            var step = before is null ? 0 : value - before[i];
            if (step != 0) Put(new TextBlock { Text = step.ToString("+0;−0", CultureInfo.InvariantCulture), FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = step > 0 ? Better : Worse, TextAlignment = TextAlignment.Right, ToolTip = $"Antes, {before![i]}" }, 3);
            AutomationProperties.SetName(row, $"{name}: {value}" + (step == 0 ? "" : $", antes {before![i]}"));
            all.Children.Add(row);
        }
        return all;
    }

    private StackPanel Abilities(int species, int form)
    {
        var (normal, hidden) = atlas.Evolutions.Abilities(species, form);
        var changed = Has(species, form, Part.Abilities);
        var all = new StackPanel { Children = { Title(normal.Count + (hidden > 0 ? 1 : 0) == 1 ? "Habilidad" : "Habilidades", changed) } };
        foreach (var ability in hidden > 0 ? normal.Append(hidden) : normal)
        {
            var line = Text("", 13, "TextBrush", margin: new Thickness(0, 0, 0, 4));
            line.Inlines.Add(new System.Windows.Documents.Run(atlas.Evolutions.AbilityName(ability) + (ability == hidden ? " (oculta)" : "")) { FontWeight = FontWeights.SemiBold });
            if (EvolutionPage.AbilityTexts.TryGetValue(ability, out var about)) line.Inlines.Add(new System.Windows.Documents.Run("  " + about) { Foreground = (Brush)FindResource("MutedBrush"), FontSize = 12.5 });
            all.Children.Add(line);
        }
        if (changed)
        {
            var (before, secret) = original!.Evolutions.Abilities(species, form);
            all.Children.Add(Before(string.Join(", ", before.Select(atlas.Evolutions.AbilityName).Concat(secret > 0 ? [atlas.Evolutions.AbilityName(secret) + " (oculta)"] : []))));
        }
        return all;
    }

    private StackPanel Evolution(int species, int form)
    {
        var line = atlas.Evolutions.Line(species, form);
        var changed = Has(species, form, Part.Evolutions);
        var all = new StackPanel { Children = { Title("Evolución", changed) } };
        if (line.Next.Count == 0) all.Children.Add(Text("No evoluciona, ni viene de otro.", 13, "MutedBrush"));
        else all.Children.Add(new Viewbox { Child = Node(line, species), StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left });
        foreach (var mega in atlas.Evolutions.Megas(species)) all.Children.Add(Text($"{mega.Name}: {mega.Method}.", 12.5, "MutedBrush", margin: new Thickness(0, 3, 0, 0)));
        if (changed)
        {
            var before = original!.Evolutions.Next(species, form);
            all.Children.Add(Before(before.Count == 0 ? "no evolucionaba" : string.Join("; ", before.Select(step => $"{NameOf(step.Species)} ({step.Method})"))));
        }
        return all;
    }

    // A stage and, to its right, those that come from it.
    private StackPanel Node(AzaharEvolutions.Stage stage, int current)
    {
        var name = Text(stage.Name, 12.5, "TextBrush", stage.Species == current ? FontWeights.Bold : FontWeights.Normal, align: TextAlignment.Center);
        var card = new Button { Style = (Style)Application.Current.FindResource("QuietButton"), Padding = new Thickness(6, 0, 6, 5), MinWidth = 84, VerticalAlignment = VerticalAlignment.Center, Content = new StackPanel { Children = { Picture(stage.Species, 62), name } } };
        if (stage.Species == current) card.Background = Glass(0x20);
        AutomationProperties.SetName(card, $"Ver a {stage.Name}");
        card.Click += (_, _) => Choose(stage.Species);
        var branches = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var branch in stage.Next)
        {
            var how = Text(branch.Method, 12, "MutedBrush", align: TextAlignment.Center);
            how.MaxWidth = 128;
            var step = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MinWidth = 62, Margin = new Thickness(5, 0, 5, 0), Children = { how, Text("→", 17, "TextBrush", align: TextAlignment.Center, margin: new Thickness(0, -3, 0, 0)) } };
            branches.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { step, Node(branch.Target, current) } });
        }
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { card, branches } };
    }

    private StackPanel Learnset(int species, int form)
    {
        var moves = atlas.Moves.Learnset(species, form);
        var changed = Has(species, form, Part.Moves);
        var before = original?.Moves.Learnset(species, form).Select(one => one.Move).ToHashSet();
        var all = new StackPanel { Children = { Title("Movimientos por nivel", changed) } };
        foreach (var (level, number) in moves.Distinct())
            if (atlas.Moves.Find(number) is { } move)
                all.Children.Add(MoveLine(level == 0 ? "Evol." : level.ToString(CultureInfo.InvariantCulture), move, changed && !before!.Contains(number)));
        if (moves.Count == 0) all.Children.Add(Text("No aprende ninguno al subir de nivel.", 13, "MutedBrush"));
        return all;
    }

    private Grid MoveLine(string at, AzaharMoveReminder.Move move, bool isNew)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 3), ToolTip = EvolutionPage.MoveTexts.GetValueOrDefault(move.Number), Background = Brushes.Transparent };
        foreach (var width in new[] { new GridLength(46), new GridLength(1, GridUnitType.Star), new GridLength(82), new GridLength(62), new GridLength(56), new GridLength(58) }) row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        void Put(FrameworkElement part, int column) { part.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(part, column); row.Children.Add(part); }
        Put(Text(at, 12.5, "MutedBrush", FontWeights.SemiBold), 0);
        var name = Line(move.Name, 13, "TextBrush", FontWeights.SemiBold);
        name.ToolTip = null;
        if (isNew) name.Foreground = Changed;
        Put(name, 1);
        if (move.TypeIndex is >= 0 and < 18) Put(TypePill(move.TypeIndex, 11), 2);
        Put(Text(move.Category, 12, "MutedBrush"), 3);
        Put(Text(move.Power > 1 ? $"Pot. {move.Power}" : "", 12, "TextBrush"), 4);
        Put(Text(move.Accuracy is > 0 and <= 100 ? $"{move.Accuracy} %" : "No falla", 12, "MutedBrush", align: TextAlignment.Right), 5);
        AutomationProperties.SetName(row, $"{(at == "Evol." ? "Al evolucionar" : "Nivel " + at)}: {move.Name}, {move.Type}, {move.Category}" + (move.Power > 1 ? $", potencia {move.Power}" : "") + (isNew ? ", nuevo" : ""));
        return row;
    }

    private StackPanel? Machines(int species, int form)
    {
        var machines = atlas.Machines(species, form);
        if (machines.Count == 0) return null;
        var changed = Has(species, form, Part.Machines);
        var before = original?.Machines(species, form).Select(one => one.Move.Number).ToHashSet();
        var all = new WrapPanel();
        foreach (var machine in machines)
        {
            var words = Text("", 12.5, "TextBrush");
            if (!atlas.IsLegends) words.Inlines.Add(new System.Windows.Documents.Run(machine.Name + "  ") { Foreground = (Brush)FindResource("MutedBrush"), FontSize = 11.5 });
            var name = new System.Windows.Documents.Run(machine.Move.Name) { FontWeight = FontWeights.SemiBold };
            if (changed && !before!.Contains(machine.Move.Number)) name.Foreground = Changed;
            words.Inlines.Add(name);
            var tint = (Color)ColorConverter.ConvertFromString(EvolutionPage.Types[Math.Clamp(machine.Move.TypeIndex, 0, 17)].Color);
            all.Children.Add(new Border { CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Color.FromArgb(0x38, tint.R, tint.G, tint.B)), Padding = new Thickness(9, 3, 9, 4), Margin = new Thickness(0, 0, 5, 5), Child = words,
                ToolTip = $"{machine.Move.Type} · {machine.Move.Category}" + (machine.Move.Power > 1 ? $" · Pot. {machine.Move.Power}" : "") + (EvolutionPage.MoveTexts.TryGetValue(machine.Move.Number, out var about) ? "\n" + about : "") });
        }
        return new StackPanel { Children = { Title(atlas.IsLegends ? "Con Zisu, en el Campo de Práctica" : "Con MT y MO", changed), all } };
    }

    private static string NameOf(int species) => PKHeX.Core.SpeciesName.GetSpeciesName((ushort)species, (int)PKHeX.Core.LanguageID.Spanish);
}
