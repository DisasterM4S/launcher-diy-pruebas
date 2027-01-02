using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LauncherDIY.Core;
using Wpf.Ui.Controls;
using static LauncherDIY.Core.PokemonOption;
using TextBlock = System.Windows.Controls.TextBlock;

namespace LauncherDIY.App;

// Randomizer settings, laid out like the usual randomizers: categories on the side with how many options each
// has on, option cards with a switch, a search over every option, quick settings and the seed with a dice.
// It is a page of the main window, which waits for its Result.
public partial class PokemonRandomizerPage : UserControl
{
    private sealed class Category(string name, SymbolRegular symbol, string color, string hint, PokemonOption[] options)
        : INotifyPropertyChanged
    {
        public string Name { get; } = name;
        public SymbolRegular Symbol { get; } = symbol;
        public string Hint { get; } = hint;
        public PokemonOption[] Options { get; } = options;
        public Brush IconBackground { get; } = Frozen(Brush(color, 0x38));
        public Brush IconForeground { get; } = Frozen(Brush(color));
        // Pokémon of the game being randomized on the icon (null: the Fluent symbol). Set per page.
        public ImageSource? Sprite { get; set; }
        public Visibility SymbolVisibility => Sprite is null ? Visibility.Visible : Visibility.Collapsed;
        public int Selected { get; private set; }
        public int Total { get; set; }
        public string CountText => Total == 0 ? "–" : $"{Selected}/{Total}";
        public Brush CountBackground => Selected > 0 ? Frozen(Brush(Accent, 0x33)) : Frozen(Brush("#FFFFFF", 0x14));
        public Brush CountForeground => Selected > 0 ? Frozen(Brush(Accent)) : Frozen(Brush("#BEC1D5"));
        public string AccessibleName => Total == 0 ? $"{Name}, sin opciones en este juego" : $"{Name}, {Selected} de {Total} opciones activadas";
        public event PropertyChangedEventHandler? PropertyChanged;

        public void Update(int selected)
        {
            if (selected == Selected) return;
            Selected = selected;
            foreach (var property in new[] { nameof(CountText), nameof(CountBackground), nameof(CountForeground), nameof(AccessibleName) })
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
        }
    }

    private sealed record Entry(PokemonOption Option, string Label, string Description, ToggleButton Box, Border Card,
        Border Requirement, string Search);

    // Accent of the game being randomized (mint when the game is not recognised). One randomizer page at a time.
    private static string Accent = "#BFEAA9";
    private readonly Dictionary<PokemonOption, ToggleButton> boxes = [];
    private readonly Dictionary<PokemonOption, Entry> entries = [];
    private readonly HashSet<PokemonOption> available;
    private readonly string lastPath;
    private readonly PokemonOption[] last;
    private readonly bool arceus;
    private bool updating;

    // What was chosen, and the file for the variant.
    public sealed record Order(PokemonRandomizerOptions Options, string Destination);

    private readonly TaskCompletionSource<Order?> result = new(TaskCreationOptions.RunContinuationsAsynchronously);

    // Asks where to save a variant with this seed and options. With null the page goes on as it was.
    private readonly Func<PokemonRandomizerOptions, string?> askDestination;

    public PokemonRandomizerPage(string gameName, IReadOnlySet<PokemonOption> available, bool is3ds, string? romPath,
        Func<PokemonRandomizerOptions, string?> askDestination)
    {
        this.askDestination = askDestination;
        this.available = [.. available];
        InitializeComponent();
        Theme.KeepNight(Resources);
        var look = GameLook.Of(romPath);
        arceus = look?.IsArceus == true;
        PrepareCode(romPath, look);
        if (look is not null)
            ApplyLook(look);
        else
            Accent = "#BFEAA9";
        ShowLegend(look?.Legend);
        ShowCategorySprites(look);
        HeaderCard.SizeChanged += (_, e) => HeaderCard.Clip = new RectangleGeometry(new Rect(e.NewSize), 12, 12);
        SizeChanged += (_, _) => FitToSize();
        // The heading already says which game it is, unless the player calls it something else.
        GameTitle.Text = look is null ? gameName : (gameName == look.Title ? "" : $"{gameName} · ") + $"{look.Region} · {look.Platform}";
        GameTitle.ToolTip = GameTitle.Text;

        bool boundless = romPath is not null && PokemonGames.HackOf(romPath) == PokemonHack.Boundless;
        if (boundless) builtIn = InBoundless;
        else if (arceus) builtIn = AlreadyInArceus;
        RegisterOptions(look, is3ds, boundless);
        foreach (var category in Categories)
            category.Total = category.Options.Count(entries.ContainsKey);
        CategoryList.ItemsSource = Categories;

        lastPath = Path.Combine(DataDirectory(), "randomizador.json");
        last = PokemonRandomizerOptions.Current(LoadLast(lastPath)).Where(boxes.ContainsKey).ToArray();
        if (last.Length > 0)
        {
            LastButton.Visibility = Visibility.Visible;
            LastButton.ToolTip = "Las opciones que usaste la última vez que randomizaste un juego (" +
                (last.Length == 1 ? "1 opción)." : $"{last.Length} opciones).");
        }
        RecommendedButton.IsEnabled = Recommended.Any(available.Contains);

        SeedField.Text = Random.Shared.NextInt64(1, long.MaxValue).ToString(CultureInfo.InvariantCulture);
        CategoryList.SelectedIndex = 0;
        Recompute(null);
        Loaded += (_, _) => (CategoryList.ItemContainerGenerator.ContainerFromIndex(CategoryList.SelectedIndex) as ListBoxItem)?.Focus();
    }

    // The chosen options, or null when going back without randomizing.
    public Task<Order?> Result => result.Task;

    // What was set when it was left, to go on from there. Null when nothing was chosen.
    public PokemonRandomizerOptions? Draft => TryReadSeed(out var seed) && Selection() is { Count: > 0 } selected ? new(seed, selected) : null;

    public void Resume(PokemonRandomizerOptions draft, string message)
    {
        SeedField.Text = draft.Seed.ToString(CultureInfo.InvariantCulture);
        Apply(draft.Selected);
        if (ContinueButton.IsEnabled) ValidationMessage.Text = message;
    }

    // Colour for the caption of the main window while the page is open.
    public Color CaptionColor { get; private set; } = Color.FromRgb(0x17, 0x18, 0x2A);

    public void Cancel() => result.TrySetResult(null);

    private void GoBack(object sender, RoutedEventArgs e) => Cancel();

    // The main window can be much smaller than the page would like: tighter header, columns and margins.
    private void FitToSize()
    {
        var narrow = ActualWidth < 900;
        var small = ActualHeight < 570;
        PageBody.Margin = narrow || small ? new Thickness(12, 10, 12, 10) : new Thickness(20, 18, 20, 18);
        HeaderCard.Padding = small ? new Thickness(12, 6, 12, 6) : new Thickness(18, 14, 18, 14);
        HeaderCard.Margin = new Thickness(0, 0, 0, small ? 8 : 14);
        var zoom = small ? 0.3 : narrow ? 0.5 : 1;
        LegendImage.LayoutTransform = new ScaleTransform(zoom, zoom);
        HeaderArt.Height = small ? 180 : 230;
        CountPill.Visibility = small ? Visibility.Collapsed : Visibility.Visible;
        RecommendedText.Text = narrow ? "_Recomendado" : "_Recomendado Nuzlocke";
        BackButton.Margin = new Thickness(0, 0, narrow ? 10 : 18, 0);
        Heading.FontSize = narrow ? 17 : 23;
        SeedField.Width = narrow ? 175 : 230;
        SearchField.Width = narrow ? 170 : 250;
        CategoryColumn.Width = new GridLength(narrow ? 212 : 240);
        CategoryHint.Visibility = small ? Visibility.Collapsed : Visibility.Visible;
        SeedLabel.Visibility = small ? Visibility.Collapsed : Visibility.Visible;
        QuickLabel.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
    }

    // The ones that this game does not have: they are only named, so it is known where to find them.
    private readonly Dictionary<PokemonOption, (string Label, string Search)> elsewhere = [];

    // Of those, the ones that need no option here, and why.
    private readonly IReadOnlyDictionary<PokemonOption, string> builtIn = new Dictionary<PokemonOption, string>();

    private void Register((PokemonOption Option, string Label, string Description)[] list)
    {
        foreach (var one in list)
        {
            var option = one.Option;
            var (label, description) = arceus && InArceus.TryGetValue(option, out var own) ? own : (one.Label, one.Description);
            if (!available.Contains(option))
            {
                if (OnlyIn.ContainsKey(option) || builtIn.ContainsKey(option)) elsewhere[option] = (label, Fold($"{label} {description}"));
                continue;
            }

            var box = new ToggleSwitch
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(14, 0, 0, 0), Cursor = Cursors.Hand,
            };
            AutomationProperties.SetAutomationId(box, option.ToString());
            AutomationProperties.SetName(box, label);
            AutomationProperties.SetHelpText(box, description);
            box.Checked += OptionsChanged;
            box.Unchecked += OptionsChanged;
            boxes.Add(option, box);

            var title = new WrapPanel();
            title.Children.Add(new TextBlock
            {
                Text = label, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 8, 2),
                Foreground = (Brush)FindResource("TextBrush"), TextWrapping = TextWrapping.Wrap,
            });
            if (Recommended.Contains(option))
                title.Children.Add(Pill("★ Recomendada", Accent));
            var requirement = Pill(Needs.TryGetValue(option, out var need) ? "Con " + Join(need) : "", "#BEC1D5");
            requirement.Visibility = Visibility.Collapsed;
            title.Children.Add(requirement);

            var text = new StackPanel();
            text.Children.Add(title);
            text.Children.Add(new TextBlock
            {
                Text = description, FontSize = 12.5, Margin = new Thickness(0, 3, 0, 0), LineHeight = 18,
                Foreground = (Brush)FindResource("MutedBrush"), TextWrapping = TextWrapping.Wrap,
            });
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.Children.Add(text);
            Grid.SetColumn(box, 1);
            grid.Children.Add(box);

            var card = new Border
            {
                CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 12, 14, 12), Margin = new Thickness(0, 0, 0, 8),
                BorderThickness = new Thickness(1), Child = grid, Cursor = Cursors.Hand,
            };
            // The whole card toggles its switch, like the rows of a settings page.
            card.MouseLeftButtonUp += (_, e) =>
            {
                if (box.IsMouseOver) return;
                box.IsChecked = box.IsChecked != true;
                e.Handled = true;
            };
            card.MouseEnter += (_, _) => Paint(option);
            card.MouseLeave += (_, _) => Paint(option);
            entries[option] = new Entry(option, label, description, box, card, requirement, Fold($"{label} {description}"));
            Paint(option);
        }
    }

    // «Encuentros salvajes» y «Equipos de entrenadores», as it is said.
    private string Join(Need need) => string.Join(need.Any ? " o " : " y ", need.Options.Select(option => $"«{NameOf(option)}»"));

    private string NameOf(PokemonOption option) => entries.TryGetValue(option, out var entry) ? entry.Label : PokemonOptionNames.Of(option);

    private bool Met(PokemonOption option) => Met(option, IsSelected);

    private bool Met(PokemonOption option, Func<PokemonOption, bool> selected) =>
        !Needs.TryGetValue(option, out var need) || (need.Any ? need.Options.Any(selected) : need.Options.All(one => builtIn.ContainsKey(one) || selected(one)));

    private void Paint(PokemonOption option)
    {
        var entry = entries[option];
        bool on = IsOn(option);
        entry.Card.Background = on ? Frozen(Brush(Accent, 0x1C)) : Frozen(Brush("#FFFFFF", (byte)(entry.Card.IsMouseOver ? 0x12 : 0x08)));
        entry.Card.BorderBrush = on ? Frozen(Brush(Accent, 0x99)) : (Brush)FindResource("LineBrush");
        entry.Requirement.Visibility = !on && !Met(option) ? Visibility.Visible : Visibility.Collapsed;
    }

    private static Border Pill(string text, string color) => new()
    {
        CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 1, 8, 2), Margin = new Thickness(0, 1, 6, 2),
        Background = Frozen(Brush(color, 0x2E)), VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = text, FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = Frozen(Brush(color)) },
    };

    private void CategoryChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CategoryList.SelectedItem is null) return;
        if (SearchField.Text.Length > 0)
        {
            SearchField.Text = "";
            return;
        }
        ShowOptions();
    }

    private void SearchChanged(object sender, TextChangedEventArgs e) => ShowOptions();

    private void ShowOptions()
    {
        OptionPanel.Children.Clear();
        var query = Fold(SearchField.Text.Trim());
        if (query.Length > 0)
        {
            int found = 0;
            foreach (var category in Categories)
            {
                var matches = category.Options.Where(entries.ContainsKey).Select(option => entries[option])
                    .Where(entry => entry.Search.Contains(query, StringComparison.Ordinal)).ToList();
                if (matches.Count == 0) continue;
                found += matches.Count;
                OptionPanel.Children.Add(Section(category.Name, found == matches.Count ? 0 : 8));
                foreach (var entry in matches) OptionPanel.Children.Add(entry.Card);
            }
            ShowElsewhere(elsewhere.Where(option => option.Value.Search.Contains(query, StringComparison.Ordinal)).Select(option => option.Key));
            CategoryTitle.Text = "Resultados de la búsqueda";
            CategoryIcon.Symbol = SymbolRegular.Search24;
            CategoryIcon.Visibility = Visibility.Visible;
            CategoryImage.Source = null;
            CategoryIcon.Foreground = (Brush)FindResource("TextBrush");
            CategoryBadge.Background = Frozen(Brush("#FFFFFF", 0x1A));
            CategoryHint.Text = found == 0 ? "Ninguna opción coincide." : found == 1 ? "1 opción" : $"{found} opciones";
        }
        else if (CategoryList.SelectedItem is Category category)
        {
            foreach (var option in category.Options.Where(entries.ContainsKey))
                OptionPanel.Children.Add(entries[option].Card);
            ShowElsewhere(category.Options.Where(elsewhere.ContainsKey));
            CategoryTitle.Text = category.Name;
            CategoryIcon.Symbol = category.Symbol;
            CategoryIcon.Foreground = category.IconForeground;
            CategoryIcon.Visibility = category.SymbolVisibility;
            CategoryImage.Source = category.Sprite;
            CategoryBadge.Background = category.IconBackground;
            CategoryHint.Text = category.Hint;
        }
        OptionScroll.ScrollToTop();
    }

    private TextBlock Section(string name, double top) => new()
    {
        Text = name.ToUpper(CultureInfo.GetCultureInfo("es-ES")), FontSize = 11.5, FontWeight = FontWeights.Bold, Margin = new Thickness(4, top, 0, 6), Foreground = (Brush)FindResource("MutedBrush"),
    };

    private void ShowElsewhere(IEnumerable<PokemonOption> options)
    {
        var all = options.ToList();
        ShowNames("Ya lo trae el juego", all.Where(builtIn.ContainsKey).ToList(), builtIn);
        ShowNames("Solo en otros juegos", all.Where(option => !builtIn.ContainsKey(option)).ToList(), OnlyIn);
    }

    private void ShowNames(string title, List<PokemonOption> list, IReadOnlyDictionary<PokemonOption, string> about)
    {
        if (list.Count == 0) return;
        OptionPanel.Children.Add(Section(title, OptionPanel.Children.Count == 0 ? 0 : 10));
        var lines = new StackPanel { Margin = new Thickness(4, 0, 4, 6) };
        foreach (var option in list)
        {
            var line = new TextBlock { FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 4), Foreground = (Brush)FindResource("MutedBrush") };
            line.Inlines.Add(new System.Windows.Documents.Run(elsewhere[option].Label) { Foreground = (Brush)FindResource("TextBrush") });
            line.Inlines.Add($"  ·  {about[option]}");
            lines.Children.Add(line);
        }
        OptionPanel.Children.Add(lines);
    }

    private void OptionsChanged(object sender, RoutedEventArgs e) => Recompute(sender);

    private void Recompute(object? sender)
    {
        if (ContinueButton is null || updating)
            return;

        updating = true;
        PokemonOption? pressed = boxes.FirstOrDefault(pair => ReferenceEquals(pair.Value, sender)) is { Value.IsChecked: true } on ? on.Key : null;
        var before = boxes.Keys.Where(IsSelected).ToHashSet();
        if (pressed is { } wanted && !Met(wanted)) BringNeeded(wanted);
        if (pressed is { } main && Companions.TryGetValue(main, out var companions))
            foreach (var companion in companions) TurnOn(companion);
        // What needs Launcher DIY next to the game does not go with SS Link: the last one pressed stays.
        if (IsSelected(SsLink) && pressed is { } last && PokemonRandomizerOptions.NotInSsLink.Contains(last))
            boxes[SsLink].IsChecked = false;
        else if (IsSelected(SsLink))
            foreach (var option in PokemonRandomizerOptions.NotInSsLink)
                if (boxes.TryGetValue(option, out var box)) box.IsChecked = false;
        // Without what they need, the others go off. Some need another that also needs something.
        while (boxes.Where(pair => pair.Value.IsChecked == true && !Met(pair.Key)).ToList() is { Count: > 0 } alone)
            foreach (var (_, box) in alone) box.IsChecked = false;
        updating = false;
        var dropped = before.Contains(SsLink) && pressed is { } cause && (cause == SsLink || PokemonRandomizerOptions.NotInSsLink.Contains(cause))
            ? before.Where(option => !IsSelected(option)).Select(option => $"«{NameOf(option)}»").ToList() : [];
        // What the player did not press is told: it may be in another category.
        var brought = boxes.Keys.Where(option => IsSelected(option) && !before.Contains(option)).Select(option => $"«{NameOf(option)}»").ToList();

        ShowDifficulty();
        foreach (var option in entries.Keys) Paint(option);
        foreach (var category in Categories)
            category.Update(category.Options.Count(IsOn));

        var validSeed = TryReadSeed(out _);
        var count = boxes.Values.Count(box => box.IsChecked == true);
        CountText.Text = count == 1 ? "1 opción activada" : $"{count} opciones activadas";
        ValidationMessage.Text = !validSeed ? "La semilla debe ser un número entero de hasta 19 cifras."
            : count == 0 ? "Activa las opciones que quieras, o empieza por «Recomendado»."
            : string.Join(" ", new[] { Tell("También se", brought, "activado"), Tell("No va con esto y se", dropped, "desactivado") }.Where(text => text.Length > 0));
        ValidationMessage.Foreground = (Brush)FindResource(validSeed ? "MutedBrush" : "WarningBrush");
        ContinueButton.IsEnabled = validSeed && count > 0;
    }

    private static string Tell(string start, List<string> names, string what) => names.Count switch
    {
        0 => "",
        1 => $"{start} ha {what} {names[0]}.",
        _ => $"{start} han {what} {string.Join(", ", names.SkipLast(1))} y {names[^1]}.",
    };

    // What an option needs, as if the player had also turned it on.
    private void BringNeeded(PokemonOption option)
    {
        foreach (var needed in Needs[option] is { Any: true } any ? any.Options.Where(available.Contains).Take(1) : Needs[option].Options)
        {
            if (IsSelected(needed) || !boxes.ContainsKey(needed)) continue;
            if (!Met(needed)) BringNeeded(needed);
            TurnOn(needed);
            foreach (var companion in Companions.GetValueOrDefault(needed, [])) TurnOn(companion);
        }
    }

    private void TurnOn(PokemonOption option)
    {
        if (boxes.TryGetValue(option, out var box)) box.IsChecked = true;
    }

    private bool IsSelected(PokemonOption option) =>
        boxes.TryGetValue(option, out var box) && box.IsChecked == true;

    private bool TryReadSeed(out long seed) =>
        long.TryParse(SeedField.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out seed);

    private void NewSeed(object sender, RoutedEventArgs e) =>
        SeedField.Text = Random.Shared.NextInt64(1, long.MaxValue).ToString(CultureInfo.InvariantCulture);

    private void ApplyRecommended(object sender, RoutedEventArgs e) => Apply(Recommended);

    private void ApplyLast(object sender, RoutedEventArgs e) => Apply(last);

    private void ClearAll(object sender, RoutedEventArgs e) => Apply([]);

    // Sets exactly these options (the base ones first, so their dependent options can stay on).
    private void Apply(IEnumerable<PokemonOption> chosen)
    {
        updating = true;
        var selection = PokemonRandomizerOptions.Current(chosen).ToHashSet();
        foreach (var (option, box) in boxes)
            box.IsChecked = selection.Contains(option);
        updating = false;
        Recompute(null);
    }

    private void Confirm(object sender, RoutedEventArgs e)
    {
        if (TryReadSeed(out var seed) && ContinueButton.IsEnabled)
        {
            var selected = Selection();
            if (askDestination(new(seed, selected)) is not { } destination)
            {
                ValidationMessage.Text = "No se ha guardado nada. Tus opciones siguen puestas.";
                return;
            }
            SaveLast(selected);
            result.TrySetResult(new(new(seed, selected), destination));
        }
    }

    private static string DataDirectory() => AppFolders.Root;

    private static IEnumerable<PokemonOption> LoadLast(string path)
    {
        try
        {
            if (!File.Exists(path)) return [];
            var names = JsonSerializer.Deserialize<string[]>(File.ReadAllText(path)) ?? [];
            return names.Select(name => Enum.TryParse<PokemonOption>(name, out var option) ? option : (PokemonOption?)null)
                .OfType<PokemonOption>().ToList();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    private void SaveLast(IEnumerable<PokemonOption> selected)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(lastPath)!);
            File.WriteAllText(lastPath, JsonSerializer.Serialize(selected.Select(option => option.ToString()).ToArray()));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning(error.Message);
        }
    }

    private static SolidColorBrush Brush(string hex, byte alpha = 0xFF)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex);
        return new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
    }

    private static T Frozen<T>(T brush) where T : Freezable
    {
        brush.Freeze();
        return brush;
    }

    private static string Fold(string text)
    {
        var decomposed = text.ToLower(CultureInfo.GetCultureInfo("es-ES")).Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) builder.Append(c);
        return builder.ToString();
    }
}
