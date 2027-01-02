using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using LauncherDIY.Core;
using PKHeX.Core;

namespace LauncherDIY.App;

// Evolution panel: the evolution line of every Pokémon of the party and the PC, with the level or method of
// each step as it works in the variant (randomized species, trade and item evolutions already replaced).
// It is a page of the main window.
public partial class EvolutionPage : UserControl
{
    // Party first, then one colour per box (same palette as the Move Reminder).
    private static readonly string[] PlaceColors =
        ["#8EC5FF", "#F7B2D9", "#FFD28A", "#B9A6FF", "#8FE3CF", "#FFAB91", "#D4E88A", "#A0C4FF"];

    private static readonly Dictionary<int, ImageSource?> Sprites = [];

    private sealed record PokemonRow(string Title, string Place, int Species, int Form, int Level, string Search,
        Brush AccentBrush, ImageSource? Sprite, AzaharEvolutions.Stage Line, string NextText, Brush NextBrush,
        Brush NextBackground, string Summary, PK6 Pokemon, IReadOnlyList<MoveRow> Known, IReadOnlyList<MoveRow> Now,
        IReadOnlyList<MoveRow> Upcoming)
    {
        public string RemindText => Now.Count == 1 ? "1 para recordar" : $"{Now.Count} para recordar";
        public Visibility RemindVisibility => Now.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        // Slot of its ability (0, 1 or 2 = hidden): it keeps that slot when it evolves.
        public int AbilitySlot => Pokemon.AbilityNumber switch { 4 => 2, 2 => 1, _ => 0 };
        public string LevelText => $"Nv. {Level}";
        public Brush PlaceBrush => Tint(AccentBrush, 0x30);
        public Brush SelectedBrush => Tint(AccentBrush, 0x1E);
        public string AccessibleName => $"{Title}, {Place}, nivel {Level}. {Summary}";
    }

    private readonly PokemonRandomizer engine;
    private readonly Platform platform;
    private readonly string romPath;
    private readonly Func<string?> findSave;
    private readonly CancellationTokenSource closing = new();
    private AzaharEvolutions? data;
    private AzaharMoveReminder? moveData;
    private int chosenMove;

    // Usual type colours of the series, game order (0 Normal … 17 Fairy), with a glyph for each type.
    internal static readonly (string Color, string Icon)[] Types =
    [
        ("#A8A77A", "★"), ("#C22E28", "✊"), ("#A98FF3", "🕊"), ("#A33EA1", "☠"), ("#E2BF65", "⛰"),
        ("#B6A136", "◆"), ("#A6B91A", "🐞"), ("#735797", "👻"), ("#B7B7CE", "⚙"), ("#EE8130", "🔥"),
        ("#6390F0", "💧"), ("#7AC74C", "🍃"), ("#F7D02C", "⚡"), ("#F95587", "👁"), ("#96D9D6", "❄"),
        ("#6F35FC", "🐉"), ("#705746", "🌙"), ("#D685AD", "✨"),
    ];

    private static readonly Brush DarkInk = Frozen(new SolidColorBrush(Color.FromRgb(0x1B, 0x1D, 0x2C)));
    private static readonly Brush LightInk = Brushes.White;
    private static readonly System.Windows.Media.Effects.DropShadowEffect Shadow = FrozenShadow();

    private static System.Windows.Media.Effects.DropShadowEffect FrozenShadow()
    {
        var shadow = new System.Windows.Media.Effects.DropShadowEffect
            { BlurRadius = 4, ShadowDepth = 1, Opacity = 0.5, Color = Colors.Black };
        shadow.Freeze();
        return shadow;
    }

    private sealed record MoveRow(int Number, string Name, string Type, string Icon, string Category, string CategoryIcon,
        Brush CategoryBrush, string Power, string Accuracy, string PP, string Level, Brush CardBrush, Brush TypeBrush,
        Brush Ink, string Detail, bool Chosen = false)
    {
        public string AccessibleName => $"{Name}, {Detail}";
        public Visibility LevelVisibility => Level.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        // White names get a soft shadow so they stay readable on the light end of the gradient.
        public System.Windows.Media.Effects.Effect? NameShadow => ReferenceEquals(Ink, LightInk) ? Shadow : null;
    }

    private static MoveRow MoveCard(AzaharMoveReminder.Move move, int? level)
    {
        var (hex, icon) = move.TypeIndex is >= 0 and < 18 ? Types[move.TypeIndex] : ("#8A8FA8", "?");
        var color = (Color)ColorConverter.ConvertFromString(hex);
        var card = new LinearGradientBrush(Shade(color, 1.0), Shade(color, 0.58), new Point(0, 0), new Point(1, 1));
        card.Freeze();
        // Light type colours (Electric, Ice, Steel, Ground…) read better with dark text.
        double luminance = (0.299 * color.R + 0.587 * color.G + 0.114 * color.B) / 255;
        var ink = luminance > 0.68 ? DarkInk : LightInk;
        var (categoryIcon, categoryColor) = move.Physical ? ("💥", "#D9472F") : move.Special ? ("🌀", "#3E6FD8") : ("◎", "#6E7390");
        var power = move.Power > 0 ? $"Pot. {move.Power}" : "Pot. —";
        var accuracy = move.Accuracy is > 0 and <= 100 ? $"Prec. {move.Accuracy}" : "No falla";
        var levelText = level is null ? "" : level <= 1 ? "1" : level.Value.ToString(CultureInfo.InvariantCulture);
        var detail = $"{move.Type} · {move.Category} · {power} · {accuracy} · PP {move.PP}" +
            (level is null ? "" : level <= 1 ? " · desde el principio" : $" · nivel {level}");
        return new MoveRow(move.Number, move.Name, move.Type, icon, move.Category, categoryIcon, Frozen(Brush(categoryColor)),
            power, accuracy, $"PP {move.PP}", levelText, card, Frozen(new SolidColorBrush(color)), ink, detail);
    }

    private static Color Shade(Color color, double factor) =>
        Color.FromRgb((byte)(color.R * factor), (byte)(color.G * factor), (byte)(color.B * factor));
    private List<PokemonRow> rows = [];
    // The team and the boxes of the game that is open, when it is stopped and cannot be asked for them.
    private readonly Func<Task<AzaharShowdownSession.Collection?>>? live;
    private readonly bool ssLink;
    private int cap = 100;
    private bool busy;

    public EvolutionPage(PokemonRandomizer engine, Platform platform, string romPath, Func<string?> findSave,
        Func<Task<AzaharShowdownSession.Collection?>>? live = null, bool ssLink = false)
    {
        this.ssLink = ssLink;
        InitializeComponent();
        SizeChanged += (_, _) => FitToSize();
        this.engine = engine;
        this.platform = platform;
        this.romPath = romPath;
        this.findSave = findSave;
        this.live = live;
        if (platform.Id == "switch") Subtitle.Text = Subtitle.Text.Replace("habilidad, naturaleza, IVs", "naturaleza, niveles de esfuerzo");
        ShowDetail(null);
        Loaded += async (_, _) =>
        {
            SearchField.Focus();
            await Refresh();
        };
    }

    // Raised by «Volver» (or Esc): the main window goes back to the library.
    public event Action? BackRequested;

    // Stops reading the game; the page is not used again.
    public void Cancel() => closing.Cancel();

    private void GoBack(object sender, RoutedEventArgs e) => BackRequested?.Invoke();

    // The main window can be much smaller than the page would like: tighter header and margins.
    private void FitToSize()
    {
        var narrow = ActualWidth < 900;
        var small = ActualHeight < 570;
        PageBody.Margin = narrow || small ? new Thickness(12, 10, 12, 8) : new Thickness(20, 18, 20, 14);
        HeaderCard.Padding = small ? new Thickness(12, 7, 12, 7) : new Thickness(18, 14, 18, 14);
        HeaderCard.Margin = new Thickness(0, 0, 0, small ? 8 : 14);
        BackButton.Margin = new Thickness(0, 0, narrow ? 10 : 18, 0);
        SearchBox.Width = narrow ? 150 : 250;
        PageTitle.FontSize = narrow ? 17 : 22;
        Subtitle.Visibility = narrow || small ? Visibility.Collapsed : Visibility.Visible;
        PokeBallIcon.Visibility = narrow || small ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void RefreshClick(object sender, RoutedEventArgs e) => await Refresh();

    private async Task Refresh()
    {
        if (busy) return;
        busy = true;
        try
        {
            data ??= await LoadData();
            if (data is null) return;
            moveData ??= await LoadMoves();
            bool platinum = platform.Id == "ds", arceus = platform.Id == "switch";
            StatusText.Text = $"Leyendo el equipo y las cajas en {(arceus ? "Eden" : platinum ? "melonDS" : ssLink ? SsLinkApp.Name : "Azahar")}…";
            var collection = await (live?.Invoke() ?? (arceus ? Task.Run(() => EdenSession.ReadCollection(romPath)) : platinum ? Task.Run(() => MelonSession.ReadCollection(romPath)) : ssLink ? Task.Run(() => AzaharShowdownSession.ReadSsLinkCollectionAsync(romPath, closing.Token)) : AzaharShowdownSession.ReadCollectionAsync(closing.Token)));
            string? savedAt = null;
            if (collection is null)
            {
                // With the game closed, the last save made in it.
                (collection, savedAt) = await Task.Run(() => findSave() is { } file && AzaharRun.ReadCollection(file, romPath) is { } read
                    ? (read, CopyView.When(File.GetLastWriteTime(file))) : (null, null));
            }
            if (collection is null)
            {
                StatusText.Text = arceus ? "Aún no hay una partida que leer. Guarda dentro del juego, o ábrelo desde Launcher DIY, y pulsa Actualizar." : platinum ? "Aún no hay una partida que leer. Guarda dentro del juego, o ábrelo en melonDS, y pulsa Actualizar." : ssLink ? "Aún no hay una partida que leer. Guarda dentro del juego, o ábrelo en SS Link desde Launcher DIY, y pulsa Actualizar." : "Aún no hay una partida que leer. Guarda dentro del juego, o ábrelo en Azahar desde Launcher DIY " +
                    "(con «Enable RPC server» activo), y pulsa Actualizar.";
                return;
            }
            // Without the option, Platinum has no cap at all.
            cap = (platinum || arceus) && PokemonRandomizationCode.OfVariant(romPath)?.Options.Contains(PokemonOption.LevelCap) != true ? 100 : AzaharMoveReminder.LevelCap(collection.Badges, romPath);
            var stored = collection.Pokemon.Where(item => !item.Pokemon.IsEgg && item.Pokemon.Species > 0).ToList();
            var places = stored.Select(item => item.Place).Distinct().ToList();
            rows = stored.Select(item => Build(item, places.IndexOf(item.Place))).ToList();
            ApplyFilter();
            int boxes = stored.Count(item => item.Place != "Equipo");
            int badges = System.Numerics.BitOperations.PopCount(collection.Badges);
            // With the controller, the box to write in is not where one wants to be.
            if (PadGuide.InUse && SearchField.IsKeyboardFocused && PokemonList.SelectedItem is { } chosen)
            {
                PokemonList.UpdateLayout();
                (PokemonList.ItemContainerGenerator.ContainerFromItem(chosen) as ListBoxItem)?.Focus();
                PadGuide.Arrive();
            }
            StatusText.Text = $"Leídos {stored.Count - boxes} Pokémon del equipo y {boxes} de las cajas " +
                (savedAt is null ? $"a las {DateTime.Now:HH:mm}" : $"de tu último guardado ({savedAt})") + $". {badges} {ArceusStory.Marks(badges, platform.Id == "switch")}{(cap < 100 ? $": tope de nivel {cap}" : "")}.";
        }
        catch (OperationCanceledException) when (closing.IsCancellationRequested) { }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            StatusText.Text = $"No se pudieron preparar las evoluciones. {error.Message}";
        }
        finally
        {
            busy = false;
        }
    }

    // New variants bring their evolutions; for older ones they are read from the variant once (about a minute).
    private async Task<AzaharEvolutions?> LoadData()
    {
        if (AzaharEvolutions.Load(romPath) is { IsCurrent: true } loaded) return loaded;
        StatusText.Text = "Preparando las evoluciones de esta variante. Solo hace falta la primera vez y tarda un minuto…";
        var result = await engine.WriteMoveDataAsync(platform, romPath, closing.Token);
        if (result == PokemonRandomizerResult.Success && AzaharEvolutions.Load(romPath) is { } written) return written;
        StatusText.Text = result == PokemonRandomizerResult.EngineMissing
            ? "Falta el motor. Comprueba que la carpeta RandomizadorPokemon acompaña al ejecutable."
            : "No se pudieron leer las evoluciones de esta variante." +
                (engine.LastLogPath is { } log ? $" Registro: {log}" : "");
        return null;
    }

    // The move data comes with the evolutions; very old variants may still need it read once.
    private async Task<AzaharMoveReminder?> LoadMoves()
    {
        try
        {
            if (AzaharMoveReminder.Load(romPath) is { } loaded) return loaded;
            StatusText.Text = "Preparando los movimientos de esta variante. Solo hace falta la primera vez y tarda un minuto…";
            var result = await engine.WriteMoveDataAsync(platform, romPath, closing.Token);
            return result == PokemonRandomizerResult.Success ? AzaharMoveReminder.Load(romPath) : null;
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    private PokemonRow Build(AzaharShowdownSession.StoredPokemon stored, int placeIndex)
    {
        var pokemon = stored.Pokemon;
        int species = pokemon.Species, level = pokemon.CurrentLevel;
        var name = data!.SpeciesName(species);
        var title = pokemon.IsNicknamed && pokemon.Nickname.Length > 0 && pokemon.Nickname != name
            ? $"{pokemon.Nickname} ({name})" : name;
        var accent = stored.Place == "Equipo"
            ? (Brush)FindResource("MintBrush")
            : Frozen(Brush(PlaceColors[Math.Max(0, placeIndex - 1) % PlaceColors.Length]));
        var line = data.Line(species, pokemon.Form);
        var next = AzaharEvolutions.Find(line, species)?.Next ?? [];
        int? nextLevel = next.Select(branch => branch.Level).Where(value => value is not null).Min();

        string text, summary;
        Brush ink, background;
        if (next.Count == 0)
        {
            text = line.Next.Count == 0 ? "No evoluciona" : "Forma final";
            summary = line.Next.Count == 0 ? $"{name} no evoluciona." : $"{name} es la última fase de su línea.";
            ink = (Brush)FindResource("MutedBrush");
            background = Frozen(Brush("#22FFFFFF"));
        }
        else if (nextLevel is { } at)
        {
            var targets = string.Join(" o ", next.Where(branch => branch.Level == at).Select(branch => branch.Target.Name));
            bool ready = level >= at;
            text = ready ? $"Evoluciona ya (Nv. {at})" : $"Evoluciona al Nv. {at}";
            summary = ready
                ? $"Ya tiene el nivel para evolucionar en {targets}: " + (data.IsLegends ? "hazlo cuando quieras desde el morral." : "lo hará al subir de nivel.")
                : $"Evoluciona en {targets} al nivel {at}: le {(at - level == 1 ? "falta 1 nivel" : $"faltan {at - level} niveles")}." +
                  (at > cap ? $" El tope actual es el {cap}, así que necesitarás {(data.IsLegends ? "otro hito" : "otra medalla")}." : "");
            bool blocked = !ready && at > cap;
            ink = blocked ? (Brush)FindResource("WarningBrush") : (Brush)FindResource("MintBrush");
            background = Tint(ink, 0x33);
        }
        else
        {
            text = "Otro método";
            summary = next.Count > 2
                ? $"Tiene {next.Count} evoluciones posibles, cada una con su método: míralo en cada flecha."
                : string.Join(" · ", next.Select(branch => $"{branch.Target.Name}: {branch.Method}")) + ".";
            ink = Frozen(Brush("#B9A6FF"));
            background = Tint(ink, 0x33);
        }
        if (next.Count > 0 && nextLevel is not null && next.Any(branch => branch.Level is null))
            summary += " También: " + string.Join(" · ", next.Where(branch => branch.Level is null)
                .Select(branch => $"{branch.Target.Name} ({branch.Method})")) + ".";

        var names = new List<string>();
        Collect(line, names);
        return new PokemonRow(title, stored.Place, species, pokemon.Form, level,
            Fold($"{title} {stored.Place} {string.Join(' ', names)}"), accent, Sprite(species), line, text, ink,
            background, summary, pokemon, Known(pokemon),
            moveData?.RemindableMoves(pokemon).Select(item => MoveCard(item.Move, item.Level)).ToList() ?? [],
            moveData?.UpcomingMoves(pokemon, cap).Select(item => MoveCard(item.Move, item.Level)).ToList() ?? []);
    }

    private static void Collect(AzaharEvolutions.Stage stage, List<string> names)
    {
        names.Add(stage.Name);
        foreach (var branch in stage.Next) Collect(branch.Target, names);
    }

    private void SearchChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

    private void ApplyFilter()
    {
        var query = Fold(SearchField.Text.Trim());
        var previous = PokemonList.SelectedItem as PokemonRow;
        var shown = rows.Where(row => query.Length == 0 || row.Search.Contains(query, StringComparison.Ordinal)).ToList();
        PokemonList.ItemsSource = shown;
        PokemonList.SelectedItem = shown.FirstOrDefault(row => previous is not null && row.Title == previous.Title &&
            row.Place == previous.Place && row.Level == previous.Level) ?? shown.FirstOrDefault();
        PokemonCount.Text = (shown.Count == 1 ? "1 POKÉMON" : $"{shown.Count} POKÉMON") + (cap < 100 ? $" · TOPE NV. {cap}" : "");
        if (shown.Count == 0) ShowDetail(null);
    }

    private void PokemonChanged(object sender, SelectionChangedEventArgs e) => ShowDetail(PokemonList.SelectedItem as PokemonRow);

    // The stage (or Mega Evolution) chosen in the line, whose abilities show at the top, and the chosen ability.
    private (int Species, int Form, bool Mega, string Name) chosenStage;
    private int chosenAbility;

    private IReadOnlyList<MoveRow> Known(PK6 pokemon) =>
        moveData is null ? [] : new[] { pokemon.Move1, pokemon.Move2, pokemon.Move3, pokemon.Move4 }
            .Where(number => number != 0).Select(number => moveData.Find(number)).OfType<AzaharMoveReminder.Move>()
            .Select(move => MoveCard(move, null)).ToList();

    private void ViewChanged(object sender, RoutedEventArgs e)
    {
        if (LineView is null || MovesView is null) return;
        bool moves = MovesTab.IsChecked == true;
        LineView.Visibility = moves ? Visibility.Collapsed : Visibility.Visible;
        MovesView.Visibility = moves ? Visibility.Visible : Visibility.Collapsed;
    }

    private void MoveClicked(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not MoveRow move) return;
        e.Handled = true;
        ChooseMove(move);
    }

    private void MoveKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key is not (System.Windows.Input.Key.Enter or System.Windows.Input.Key.Space) ||
            (sender as FrameworkElement)?.DataContext is not MoveRow move) return;
        e.Handled = true;
        ChooseMove(move);
    }

    private void ChooseMove(MoveRow move)
    {
        chosenMove = move.Number;
        var offset = MoveScroll.VerticalOffset;
        ShowMoves(PokemonList.SelectedItem as PokemonRow);
        MoveScroll.ScrollToVerticalOffset(offset);
    }

    private void ShowMoves(PokemonRow? row)
    {
        IReadOnlyList<MoveRow> Mark(IReadOnlyList<MoveRow>? list) =>
            list?.Select(move => move with { Chosen = move.Number == chosenMove }).ToList() ?? [];
        KnownMoves.ItemsSource = Mark(row?.Known);
        NowMoves.ItemsSource = Mark(row?.Now);
        UpcomingMoves.ItemsSource = Mark(row?.Upcoming);
        KnownLabel.Visibility = row is { Known.Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        NowLabel.Visibility = row is { Now.Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        UpcomingLabel.Text = $"APRENDERÁ SUBIENDO HASTA EL NV. {cap} (TOPE ACTUAL)";
        UpcomingLabel.Visibility = row is { Upcoming.Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        EmptyMoves.Text = row is null ? "Elige un Pokémon de la lista."
            : moveData is null ? "No se pudieron leer los movimientos de esta variante."
            : row.Now.Count + row.Upcoming.Count == 0 ? "No tiene movimientos por nivel para recordar ahora ni hasta el tope." : "";
        var all = (row?.Known ?? []).Concat(row?.Now ?? []).Concat(row?.Upcoming ?? []);
        var chosen = all.FirstOrDefault(move => move.Number == chosenMove);
        MoveAbout.Visibility = chosen is null ? Visibility.Collapsed : Visibility.Visible;
        MoveAboutText.Inlines.Clear();
        if (chosen is null) return;
        MoveAboutText.Inlines.Add(new System.Windows.Documents.Run(chosen.Name) { FontWeight = FontWeights.Bold, FontSize = 14.5 });
        MoveAboutText.Inlines.Add(new System.Windows.Documents.Run("   " + chosen.Detail) { Foreground = (Brush)FindResource("MutedBrush"), FontSize = 12 });
        MoveAboutText.Inlines.Add(new System.Windows.Documents.LineBreak());
        MoveAboutText.Inlines.Add(new System.Windows.Documents.Run(MoveTexts.TryGetValue(chosen.Number, out var about)
            ? about : "Sin descripción disponible."));
    }

    private void ShowDetail(PokemonRow? row)
    {
        DetailTitle.Text = row is null ? "Elige un Pokémon" : $"{row.Title} · Nv. {row.Level}";
        DetailSummary.Text = row?.Summary ?? "Elige un Pokémon de la lista para ver su línea evolutiva.";
        if (row is not null)
        {
            chosenStage = (row.Species, row.Form, false, data!.SpeciesName(row.Species));
            chosenAbility = row.Pokemon.Ability;
            chosenMove = row.Known.FirstOrDefault()?.Number ?? row.Now.FirstOrDefault()?.Number ?? 0;
        }
        Redraw(row);
        ShowMoves(row);
        MoveScroll.ScrollToTop();
    }

    private void Redraw(PokemonRow? row)
    {
        InfoHost.Content = row is null ? null : Info(row);
        TreeHost.Content = row is null ? null : Node(row.Line, row, false);
    }

    private void ChooseStage(PokemonRow row, AzaharEvolutions.Stage stage, bool mega)
    {
        bool own = !mega && stage.Species == row.Species;
        chosenStage = (stage.Species, own ? row.Form : stage.Form, mega, stage.Name);
        chosenAbility = own ? row.Pokemon.Ability : Yours(row, stage.Species, chosenStage.Form, mega);
        Redraw(row);
    }

    // The ability your Pokémon has, or would get in that stage: it keeps its slot when it evolves.
    private int Yours(PokemonRow row, int species, int form, bool mega)
    {
        if (!mega && species == row.Species) return row.Pokemon.Ability;
        var (normal, hidden) = data!.Abilities(species, form);
        if (normal.Count == 0) return 0;
        return mega ? normal[0] : row.AbilitySlot == 2 && hidden > 0 ? hidden : normal[Math.Min(row.AbilitySlot, normal.Count - 1)];
    }

    internal static readonly Dictionary<int, string> AbilityTexts = LoadTexts("Habilidades.txt");
    internal static readonly Dictionary<int, string> MoveTexts = LoadTexts("Movimientos.txt");

    // Descriptions shipped with the app (Omega Ruby / Alpha Sapphire, Spanish): id, tab, text.
    private static Dictionary<int, string> LoadTexts(string file)
    {
        var result = new Dictionary<int, string>();
        try
        {
            var resource = Application.GetResourceStream(new Uri($"pack://application:,,,/Launcher DIY;component/Assets/{file}"));
            if (resource is null) return result;
            using var reader = new StreamReader(resource.Stream, Encoding.UTF8);
            while (reader.ReadLine() is { } line)
            {
                var tab = line.IndexOf('\t');
                if (tab > 0 && int.TryParse(line[..tab], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
                    result[id] = line[(tab + 1)..];
            }
        }
        catch (IOException) { }
        return result;
    }

    internal static readonly string[] StatNames = ["PS", "Ataque", "Defensa", "At. Esp.", "Def. Esp.", "Velocidad"];

    // Left: its ability and the others its species could have, then its nature. Right: its IVs or its base stats.
    private FrameworkElement Info(PokemonRow row)
    {
        var pokemon = row.Pokemon;
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var left = new StackPanel();
        var stage = chosenStage;
        bool ownStage = !stage.Mega && stage.Species == row.Species;
        // In Leyendas Pokémon: Arceus there are no abilities.
        if (!data!.IsLegends) Abilities();
        void Abilities()
        {
        left.Children.Add(Heading(ownStage ? "HABILIDAD" : $"HABILIDAD · {stage.Name.ToUpper(CultureInfo.GetCultureInfo("es-ES"))}"));
        var pills = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        var (normal, hidden) = data!.Abilities(stage.Species, stage.Form);
        int yours = Yours(row, stage.Species, stage.Form, stage.Mega);
        string mine = ownStage ? "la suya" : "la tendría";
        var list = new List<(int Ability, string Kind, Brush Ink)>();
        if (stage.Mega)
            list.Add((yours, "Megaevolución · " + mine, MegaInk));
        else
        {
            foreach (var ability in normal)
                list.Add((ability, ability == yours ? "Normal · " + mine : "Normal", ability == yours ? row.AccentBrush : (Brush)FindResource("MutedBrush")));
            if (hidden > 0)
                list.Add((hidden, hidden == yours ? "Oculta · " + mine : "Oculta", hidden == yours ? row.AccentBrush : Frozen(Brush("#B9A6FF"))));
            if (ownStage && !list.Any(item => item.Ability == yours))
                list.Insert(0, (yours, "La suya", row.AccentBrush));
        }
        if (!list.Any(item => item.Ability == chosenAbility) && list.Count > 0)
            chosenAbility = list.Any(item => item.Ability == yours) ? yours : list[0].Ability;
        foreach (var (ability, kind, ink) in list.Where(item => item.Ability > 0))
            pills.Children.Add(AbilityPill(ability, kind, ink, ability == yours, ability == chosenAbility, row));
        left.Children.Add(pills);
        if (chosenAbility > 0)
        {
            var description = new TextBlock
            {
                FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 2, 0, 0),
                Foreground = (Brush)FindResource("TextBrush"),
            };
            description.Inlines.Add(new System.Windows.Documents.Run(data.AbilityName(chosenAbility) + ": ") { FontWeight = FontWeights.Bold });
            description.Inlines.Add(new System.Windows.Documents.Run(AbilityTexts.TryGetValue(chosenAbility, out var about)
                ? about : "Sin descripción disponible.") { Foreground = (Brush)FindResource("MutedBrush") });
            left.Children.Add(description);
        }
        }

        int nature = (int)pokemon.Nature;
        int up = nature / 5, down = nature % 5;
        string[] natureStats = ["Ataque", "Defensa", "Velocidad", "At. Esp.", "Def. Esp."];
        left.Children.Add(Heading("NATURALEZA", data.IsLegends ? 0 : 8));
        var natureLine = new TextBlock { FontSize = 13.5, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap };
        natureLine.Inlines.Add(new System.Windows.Documents.Run(data.NatureName(nature))
            { FontWeight = FontWeights.Bold, Foreground = (Brush)FindResource("TextBrush") });
        if (up == down)
            natureLine.Inlines.Add(new System.Windows.Documents.Run("  ·  neutra") { Foreground = (Brush)FindResource("MutedBrush") });
        else
        {
            natureLine.Inlines.Add(new System.Windows.Documents.Run($"  +{natureStats[up]}")
                { Foreground = Frozen(Brush("#FF8A80")), FontWeight = FontWeights.SemiBold });
            natureLine.Inlines.Add(new System.Windows.Documents.Run($"  −{natureStats[down]}")
                { Foreground = Frozen(Brush("#8EC5FF")), FontWeight = FontWeights.SemiBold });
        }
        left.Children.Add(natureLine);
        grid.Children.Add(left);

        int[] ivs = [pokemon.IV_HP, pokemon.IV_ATK, pokemon.IV_DEF, pokemon.IV_SPA, pokemon.IV_SPD, pokemon.IV_SPE];
        // Base stats of the stage shown above (the Mega Evolution's own when one is chosen).
        int[] bases = data.BaseStats(stage.Species, stage.Form);
        // There, the effort levels are what counts.
        var effort = data.IsLegends;
        int[] evs = [pokemon.EV_HP, pokemon.EV_ATK, pokemon.EV_DEF, pokemon.EV_SPA, pokemon.EV_SPD, pokemon.EV_SPE];
        int[] own = effort ? [.. evs.Zip(ivs, ArceusStory.Effort)] : ivs;
        int most = effort ? 10 : 31;
        int[] values = showBaseStats ? bases : own;
        var right = new StackPanel();
        var top = new DockPanel { LastChildFill = true };
        var switcher = new StackPanel { Orientation = Orientation.Horizontal };
        switcher.Children.Add(ViewPill(effort ? "Esfuerzo" : "IVs", !showBaseStats, () => { showBaseStats = false; Redraw(row); }));
        switcher.Children.Add(ViewPill("Base", showBaseStats, () => { showBaseStats = true; Redraw(row); }));
        DockPanel.SetDock(switcher, Dock.Right);
        top.Children.Add(switcher);
        top.Children.Add(Heading(showBaseStats
            ? (ownStage ? $"ESTADÍSTICAS BASE  ·  TOTAL {bases.Sum()}"
                        : $"BASE · {stage.Name.ToUpper(CultureInfo.GetCultureInfo("es-ES"))}  ·  TOTAL {bases.Sum()}")
            : effort ? $"NIVELES DE ESFUERZO  ·  TOTAL {own.Sum()}/60" : $"IVs  ·  TOTAL {ivs.Sum()}/186"));
        right.Children.Add(top);
        // The nature's stats (Attack, Defense, Speed, Sp. Atk, Sp. Def) in the order of the rows.
        int[] natureRow = [-1, 0, 1, 3, 4, 2];
        for (int i = 0; i < 6; i++)
        {
            var line = new Grid { Margin = new Thickness(0, i == 0 ? 4 : 2, 0, 0) };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            Brush label = up != down && natureRow[i] == up ? Frozen(Brush("#FF8A80"))
                : up != down && natureRow[i] == down ? Frozen(Brush("#8EC5FF")) : (Brush)FindResource("MutedBrush");
            line.Children.Add(new TextBlock { Text = StatNames[i], FontSize = 12, Foreground = label, VerticalAlignment = VerticalAlignment.Center });
            int v = values[i];
            var color = showBaseStats
                ? (v >= 120 ? "#7FE0A0" : v >= 100 ? "#BFEAA9" : v >= 80 ? "#FFD28A" : v >= 60 ? "#FFAB91" : "#FF8A80")
                : (v == most ? "#7FE0A0" : v >= 0.8 * most ? "#BFEAA9" : v >= 0.48 * most ? "#FFD28A" : v >= 0.19 * most ? "#FFAB91" : "#FF8A80");
            // Base stats fill against 180 (higher ones, like Blissey's HP, fill the whole bar).
            double scale = showBaseStats ? 180 : most;
            double filled = Math.Min(v, scale);
            var track = new Border { Height = 8, CornerRadius = new CornerRadius(4), Background = Frozen(Brush("#22FFFFFF")),
                VerticalAlignment = VerticalAlignment.Center };
            var fill = new Grid();
            fill.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(filled, 0.4), GridUnitType.Star) });
            fill.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(scale - filled + 0.0001, GridUnitType.Star) });
            fill.Children.Add(new Border { CornerRadius = new CornerRadius(4), Background = Frozen(Brush(color)) });
            track.Child = fill;
            Grid.SetColumn(track, 1);
            line.Children.Add(track);
            var value = new TextBlock { Text = v.ToString(CultureInfo.InvariantCulture), FontSize = 12, FontWeight = FontWeights.Bold,
                Foreground = Frozen(Brush(color)), TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(value, 2);
            line.Children.Add(value);
            AutomationProperties.SetName(line, showBaseStats ? $"{StatNames[i]} base: {v}" : $"{StatNames[i]}: {v} de {most}");
            right.Children.Add(line);
        }
        Grid.SetColumn(right, 2);
        grid.Children.Add(right);

        return new Border
        {
            CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 9, 12, 10), Child = grid,
            Background = Frozen(Brush("#10FFFFFF")), BorderBrush = (Brush)FindResource("LineBrush"), BorderThickness = new Thickness(1),
        };
    }

    private bool showBaseStats;

    // Small switch between the IVs of the Pokémon and the base stats of its species.
    private Border ViewPill(string text, bool chosen, Action action)
    {
        var pill = new Border
        {
            CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 1, 8, 2), Margin = new Thickness(4, 0, 0, 0),
            Background = chosen ? (Brush)FindResource("MintBrush") : Frozen(Brush("#16FFFFFF")),
            Cursor = System.Windows.Input.Cursors.Hand, Focusable = true, FocusVisualStyle = (Style)FindResource("KeyboardFocus"),
            Child = new TextBlock
            {
                Text = text, FontSize = 11.5, FontWeight = FontWeights.Bold,
                Foreground = chosen ? Frozen(Brush("#FF10201A")) : (Brush)FindResource("TextBrush"),
            },
            ToolTip = text == "IVs" ? "Ver los IVs de este Pokémon" : text == "Esfuerzo" ? "Ver sus niveles de esfuerzo" : "Ver las estadísticas base de su especie",
        };
        Clickable(pill, action);
        AutomationProperties.SetName(pill, text == "IVs" ? "Mostrar IVs" : text == "Esfuerzo" ? "Mostrar niveles de esfuerzo" : "Mostrar estadísticas base");
        return pill;
    }

    private TextBlock Heading(string text, double top = 0) => new()
    {
        Text = text, FontSize = 11.5, FontWeight = FontWeights.Bold, Foreground = (Brush)FindResource("MintBrush"),
        Margin = new Thickness(0, top, 0, 0),
    };

    private Border AbilityPill(int ability, string kind, Brush ink, bool own, bool chosen, PokemonRow row)
    {
        var name = data!.AbilityName(ability);
        var text = new TextBlock { FontSize = 12.5 };
        text.Inlines.Add(new System.Windows.Documents.Run(name)
            { FontWeight = FontWeights.Bold, Foreground = own ? ink : (Brush)FindResource("TextBrush") });
        text.Inlines.Add(new System.Windows.Documents.Run("  " + kind) { FontSize = 11, Foreground = ink });
        var pill = new Border
        {
            CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 5, 4),
            Background = own ? Tint(ink, 0x30) : Frozen(Brush("#16FFFFFF")),
            BorderBrush = chosen ? Brushes.White : own ? ink : Frozen(Brush("#00000000")),
            BorderThickness = new Thickness(chosen ? 2 : own ? 1.5 : 0), Child = text,
            Cursor = System.Windows.Input.Cursors.Hand, Focusable = true, FocusVisualStyle = (Style)FindResource("KeyboardFocus"),
            ToolTip = "Ver la descripción",
        };
        Clickable(pill, () => { chosenAbility = ability; Redraw(row); });
        AutomationProperties.SetName(pill, $"{name}, {kind}");
        return pill;
    }

    private static void Clickable(UIElement element, Action action)
    {
        element.MouseLeftButtonUp += (_, e) => { e.Handled = true; action(); };
        element.KeyDown += (_, e) =>
        {
            if (e.Key is System.Windows.Input.Key.Enter or System.Windows.Input.Key.Space) { e.Handled = true; action(); }
        };
    }

    // One stage and, to its right, each of its evolutions (Eevee's stack vertically).
    // Lines that split three ways or more (Eevee, Tyrogue) show their branches as compact cards.
    private FrameworkElement Node(AzaharEvolutions.Stage stage, PokemonRow row, bool compact)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        var card = StageCard(stage, row, compact);
        card.VerticalAlignment = VerticalAlignment.Center;
        panel.Children.Add(card);
        IReadOnlyList<AzaharEvolutions.Mega> megas = stage.Form == 0 ? data!.Megas(stage.Species) : [];
        if (stage.Next.Count == 0 && megas.Count == 0) return panel;
        // Many branches (Eevee) go in two columns so the line does not shrink too much.
        Panel branches = stage.Next.Count + megas.Count > 4
            ? new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, VerticalAlignment = VerticalAlignment.Center }
            : new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var branch in stage.Next)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
            var arrow = Arrow(branch, row);
            arrow.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(arrow);
            line.Children.Add(Node(branch.Target, row, compact || stage.Next.Count > 2));
            branches.Children.Add(line);
        }
        // Mega Evolutions hang from their stage like one more branch, in pink, with the stone (or move) they need.
        foreach (var mega in megas)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
            var arrow = MegaArrow(mega);
            arrow.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(arrow);
            // Always compact: they hang from the last stage and would otherwise make the whole line shrink.
            var megaCard = StageCard(new AzaharEvolutions.Stage(stage.Species, mega.Form, mega.Name, []), row, true, mega: true);
            megaCard.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(megaCard);
            branches.Children.Add(line);
        }
        panel.Children.Add(branches);
        return panel;
    }

    private static readonly SolidColorBrush MegaInk = Frozen(Brush("#FF8FC8"));

    private FrameworkElement MegaArrow(AzaharEvolutions.Mega mega)
    {
        var panel = new StackPanel { Width = 112, Margin = new Thickness(4, 0, 4, 0) };
        panel.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 3, 8, 3), Background = Tint(MegaInk, 0x33),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = new TextBlock { Text = "Megaevolución", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = MegaInk },
        });
        panel.Children.Add(new TextBlock
        {
            Text = mega.Method, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = MegaInk,
            TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 4, 0, 0),
        });
        var arrow = new Grid { Height = 14, Margin = new Thickness(4, 6, 4, 0) };
        for (int dash = 0; dash < 5; dash++)
            arrow.Children.Add(new Rectangle
            {
                Width = 10, Height = 3, Fill = MegaInk, HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(dash * 17, 0, 0, 0), RadiusX = 1.5, RadiusY = 1.5,
            });
        arrow.Children.Add(new Polygon
        {
            Points = [new Point(0, 0), new Point(12, 7), new Point(0, 14)], Fill = MegaInk,
            HorizontalAlignment = HorizontalAlignment.Right,
        });
        panel.Children.Add(arrow);
        AutomationProperties.SetName(panel, $"Megaevoluciona en {mega.Name}: {mega.Method} en combate");
        return panel;
    }

    private Border StageCard(AzaharEvolutions.Stage stage, PokemonRow row, bool compact, bool mega = false)
    {
        bool current = !mega && stage.Species == row.Species;
        bool chosen = chosenStage.Mega == mega && chosenStage.Species == stage.Species && (current || chosenStage.Form == stage.Form);
        int size = compact ? 64 : 96;
        var sprite = Sprite(stage.Species);
        FrameworkElement picture = sprite is null
            ? new TextBlock
            {
                Text = "?", FontSize = compact ? 28 : 40, FontWeight = FontWeights.Bold, Height = size, Width = size,
                TextAlignment = TextAlignment.Center, Foreground = (Brush)FindResource("MutedBrush"),
                Padding = new Thickness(0, compact ? 12 : 18, 0, 0),
            }
            : new Image { Source = sprite, Width = size, Height = size };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.NearestNeighbor);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock
        {
            Text = stage.Name, FontWeight = FontWeights.Bold, FontSize = 14.5,
            TextAlignment = compact ? TextAlignment.Left : TextAlignment.Center,
            Foreground = (Brush)FindResource("TextBrush"), TextWrapping = TextWrapping.Wrap,
        });
        text.Children.Add(new TextBlock
        {
            Text = mega ? "MEGA" : $"Nº {stage.Species:000}", FontSize = 11.5, TextAlignment = compact ? TextAlignment.Left : TextAlignment.Center,
            Foreground = mega ? MegaInk : (Brush)FindResource("MutedBrush"), Margin = new Thickness(0, 1, 0, 0),
            FontWeight = mega ? FontWeights.Bold : FontWeights.Normal,
        });
        if (current)
            text.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 5, 0, 0),
                Background = row.AccentBrush,
                HorizontalAlignment = compact ? HorizontalAlignment.Left : HorizontalAlignment.Center,
                Child = new TextBlock
                {
                    Text = "TU POKÉMON", FontSize = 11, FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x1B, 0x1D, 0x2C)),
                },
            });
        var content = new StackPanel { Orientation = compact ? Orientation.Horizontal : Orientation.Vertical };
        picture.HorizontalAlignment = HorizontalAlignment.Center;
        content.Children.Add(picture);
        int cardWidth = mega ? 218 : compact ? 190 : 132;
        if (compact) { text.Margin = new Thickness(4, 0, 0, 0); text.Width = cardWidth - size - 18; }
        content.Children.Add(text);
        var border = new Border
        {
            Width = cardWidth, CornerRadius = new CornerRadius(14),
            Padding = compact ? new Thickness(6, 4, 8, 4) : new Thickness(8, 6, 8, 10),
            Background = current ? Tint(row.AccentBrush, 0x2A) : mega ? Tint(MegaInk, 0x1C) : Frozen(Brush("#14FFFFFF")),
            BorderBrush = chosen ? Brushes.White : current ? row.AccentBrush : mega ? Tint(MegaInk, 0x90) : (Brush)FindResource("LineBrush"),
            BorderThickness = new Thickness(chosen ? 3 : current ? 2 : 1), Child = content, Focusable = true,
            FocusVisualStyle = (Style)FindResource("KeyboardFocus"), Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = data!.IsLegends ? "Ver sus estadísticas arriba" : "Ver sus habilidades arriba",
        };
        Clickable(border, () => ChooseStage(row, stage, mega));
        AutomationProperties.SetName(border, current ? $"{stage.Name}, tu Pokémon" : stage.Name);
        return border;
    }

    private FrameworkElement Arrow(AzaharEvolutions.Branch branch, PokemonRow row)
    {
        Brush ink = branch.Level is null ? Frozen(Brush("#B9A6FF"))
            : branch.Level > cap && branch.Level > row.Level ? (Brush)FindResource("WarningBrush")
            : (Brush)FindResource("MintBrush");
        var panel = new StackPanel { Width = 128, Margin = new Thickness(6, 0, 6, 0) };
        if (branch.Level is { } level)
            panel.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 3, 10, 3), Background = Tint(ink, 0x33),
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = new TextBlock { Text = $"Nv. {level}", FontSize = 15, FontWeight = FontWeights.Bold, Foreground = ink },
            });
        var detail = branch.Level is null ? branch.Method
            : branch.Method.StartsWith($"Nv. {branch.Level}, ", StringComparison.Ordinal) ? branch.Method[$"Nv. {branch.Level}, ".Length..]
            : branch.Method == $"Nv. {branch.Level}" ? "" : branch.Method.Replace($"Nv. {branch.Level} ", "");
        if (detail.Length > 0)
            panel.Children.Add(new TextBlock
            {
                Text = char.ToUpper(detail[0], CultureInfo.GetCultureInfo("es-ES")) + detail[1..], FontSize = 12,
                FontWeight = FontWeights.SemiBold, Foreground = ink, TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 4, 0, 0),
            });
        // Arrow line with its head.
        var arrow = new Grid { Height = 14, Margin = new Thickness(4, 6, 4, 0) };
        arrow.Children.Add(new Rectangle { Height = 3, Fill = ink, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0), RadiusX = 1.5, RadiusY = 1.5 });
        arrow.Children.Add(new Polygon
        {
            Points = [new Point(0, 0), new Point(12, 7), new Point(0, 14)], Fill = ink,
            HorizontalAlignment = HorizontalAlignment.Right,
        });
        panel.Children.Add(arrow);
        AutomationProperties.SetName(panel, $"Evoluciona en {branch.Target.Name}: {branch.Method}");
        return panel;
    }

    // Box sprites shipped with the app (the whole national dex).
    internal static ImageSource? Sprite(int species)
    {
        if (Sprites.TryGetValue(species, out var cached)) return cached;
        ImageSource? image = null;
        if (species is >= 1 and <= PersonalDex.LastOfAll)
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri($"pack://application:,,,/Launcher DIY;component/Assets/Sprites/{species}.png");
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                bitmap.Freeze();
                image = bitmap;
            }
            catch (IOException) { }
        }
        return Sprites[species] = image;
    }

    private static SolidColorBrush Brush(string hex) => new((Color)ColorConverter.ConvertFromString(hex));

    private static Brush Tint(Brush brush, byte alpha) =>
        brush is SolidColorBrush solid
            ? Frozen(new SolidColorBrush(Color.FromArgb(alpha, solid.Color.R, solid.Color.G, solid.Color.B)))
            : brush;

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
