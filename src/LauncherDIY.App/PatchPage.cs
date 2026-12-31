using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// A hack or a translation over a game of the library: which patch, which game, and how the new one is called.
internal sealed class PatchPage : UserControl
{
    // Archive: the file it came in, when it was compressed.
    public sealed record Source(RomPatch Patch, string? Archive);

    public sealed record Order(RomPatch Patch, GameRow Original, string Destination, bool Same);

    // Pick: a game of the computer that may not be in the library. Create: what went wrong, or nothing.
    public sealed record Links(DataTemplate Cover, Func<GameRow?> Pick, Func<string, string?> PickFolder, Func<Order, IProgress<double>, CancellationToken, Task<string?>> Create);

    private readonly IReadOnlyList<Source> patches;
    private readonly List<GameRow> games;
    private readonly GameRow? asked;
    private readonly Links links;
    private readonly CancellationTokenSource leaving = new();
    private readonly TaskCompletionSource<Order?> closed = new();
    // For each patch, its games with the best first, or why it cannot be used.
    private readonly List<(List<RomPatch.Candidate> Games, string? Problem)> found = [];

    private readonly StackPanel body = new() { Margin = new Thickness(0, 0, 10, 14), MaxWidth = 900 };
    private readonly Border patchPart = Panel(new StackPanel()), gamePart = Panel(new StackPanel()), newPart;
    private readonly TextBox name = new() { Padding = new Thickness(9, 7, 9, 7), MaxLength = 100 };
    private readonly TextBlock folderText = Line("", 13, "MutedBrush");
    private readonly CheckBox same;
    private readonly TextBlock status = Text("", 13, "MutedBrush");
    private readonly ProgressBar bar = new() { Height = 6, Maximum = 1, BorderThickness = new Thickness(0), Margin = new Thickness(0, 7, 0, 0), Visibility = Visibility.Collapsed };
    private readonly Button create = new() { Content = "_Crear juego", MinWidth = 128, IsEnabled = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 0, 0) };

    private int at;
    private RomPatch.Candidate? chosen;
    private string? folder;
    private bool named, filling, listing, working;

    // Asked: the game from whose menu it was opened.
    public PatchPage(IReadOnlyList<Source> patches, IReadOnlyList<GameRow> games, GameRow? asked, Links links)
    {
        (this.patches, this.games, this.asked, this.links) = (patches, [.. games], asked, links);
        AutomationProperties.SetName(this, "Aplicar un parche");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");

        foreach (var (property, brush) in new[] { (BackgroundProperty, "CanvasBrush"), (ForegroundProperty, "TextBrush"), (BorderBrushProperty, "LineBrush"), (System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "TextBrush") })
            name.SetResourceReference(property, brush);
        AutomationProperties.SetName(name, "Nombre del juego nuevo");
        name.TextChanged += (_, _) =>
        {
            named |= !filling;
            Check();
        };
        var change = new Button { Content = "Cambiar _carpeta…", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        change.Click += (_, _) =>
        {
            if (chosen is null || links.PickFolder(Folder) is not { } other) return;
            folder = other;
            Check();
        };
        DockPanel.SetDock(change, Dock.Right);
        var place = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Text("Se guarda en", 14, "TextBrush", FontWeights.SemiBold), folderText } };
        same = new CheckBox { Style = (Style)Application.Current.FindResource("Switch"), Margin = new Thickness(0, 16, 0, 0),
            Content = new StackPanel { Children = { Text("Usar «Mi partida» con este juego", 14, "TextBrush", FontWeights.SemiBold), Text("Déjalo puesto en traducciones y en hacks que solo cambian Pokémon, entrenadores o dificultad. Quítalo si es un juego nuevo hecho sobre el original, como Unbound o Radical Red: por dentro es distinto y saldrían datos falsos.", 12.5, "MutedBrush", margin: new Thickness(0, 1, 0, 0)) } } };
        AutomationProperties.SetName(same, "Usar «Mi partida» con este juego");
        newPart = Panel(new StackPanel { Children = { Text("Nombre", 14, "TextBrush", FontWeights.SemiBold, new Thickness(0, 0, 0, 5)), name, new DockPanel { Margin = new Thickness(0, 14, 0, 0), Children = { change, place } }, same } });

        foreach (var part in new UIElement[] { Heading("El parche"), patchPart, Heading("El juego original"), gamePart, Heading("El juego nuevo"), newPart }) body.Children.Add(part);
        (var page, var back) = Pieces.Page("Aplicar un parche", CaptionColor, body);
        create.Style = (Style)Application.Current.FindResource("PrimaryButton");
        create.Click += async (_, _) => await Create();
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        AutomationProperties.SetName(bar, "Progreso");
        bar.SetResourceReference(ForegroundProperty, "MintBrush");
        bar.SetResourceReference(BackgroundProperty, "SurfaceBrush");
        DockPanel.SetDock(create, Dock.Right);
        var foot = new Border { Margin = new Thickness(4, 8, 14, 4), MinHeight = 44, Child = new DockPanel { Children = { create, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { status, bar } } } } };
        DockPanel.SetDock(foot, Dock.Bottom);
        page.Children.Insert(1, foot);
        Content = page;
        back.Click += (_, _) => Leave();
        // Enter in the name creates it.
        name.KeyDown += async (_, e) =>
        {
            if (e.Key != Key.Enter || !create.IsEnabled) return;
            e.Handled = true;
            await Create();
        };
        Draw();
        Loaded += async (_, _) =>
        {
            back.Focus();
            if (found.Count == 0) await Compare();
        };
    }

    public Color CaptionColor { get; } = Theme.Shade(Color.FromRgb(0x23, 0x55, 0x5C));

    // What was created, or nothing if the player went back. Until then the patches have to stay in their place.
    public Task<Order?> Closed => closed.Task;

    public void Leave()
    {
        leaving.Cancel();
        if (!working) closed.TrySetResult(null);
    }

    private Source Current => patches[at];

    private GameRow Row(RomPatch.Candidate game) => games.First(row => row.FilePath == game.RomPath);

    private async Task Compare()
    {
        var paths = games.Select(row => row.FilePath).ToList();
        foreach (var (patch, archive) in patches)
        {
            try
            {
                found.Add(([.. await Task.Run(() => patch.Compare(paths, archive, leaving.Token), leaving.Token)], null));
            }
            catch (InvalidDataException error)
            {
                found.Add(([], error.Message));
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
        // The one that has its game here. With none sure, the first that can be used.
        int Rank((List<RomPatch.Candidate> Games, string? Problem) one) => one.Problem is not null ? 9 : one.Games.Count == 0 ? 8 : (int)one.Games[0].Fit;
        Choose(found.IndexOf(found.MinBy(Rank)));
    }

    private void Choose(int patch)
    {
        at = patch;
        var all = found[at].Games;
        chosen = asked is null ? null : all.FirstOrDefault(game => game.RomPath == asked.FilePath && game.Fit != RomPatchFit.No);
        // When the patch does not tell, only the player knows: many hacks have the name of another game.
        chosen ??= all.FirstOrDefault(game => game.Fit is RomPatchFit.Exact or RomPatchFit.Likely or RomPatchFit.Done);
        listing = false;
        Changed();
    }

    private void Choose(RomPatch.Candidate game)
    {
        (chosen, listing) = (game, false);
        Changed();
        gamePart.BringIntoView();
    }

    // Another patch or another game: the name and the switch are thought again, unless the player wrote the name.
    private void Changed()
    {
        if (chosen is { } game)
        {
            var row = Row(game);
            if (!named)
            {
                filling = true;
                name.Text = Free(PatchedGame.NameFrom(Current.Patch.FilePath, Current.Archive, Current.Patch.TargetName) ?? $"{row.Name} con parche");
                filling = false;
            }
            var can = PatchedGame.CanBeSame(game.RomPath);
            same.Visibility = can ? Visibility.Visible : Visibility.Collapsed;
            same.IsChecked = can && PatchedGame.SeemsSame(Current.Patch, game.RomPath);
        }
        Draw();
        Check();
    }

    private void Draw()
    {
        patchPart.Child = DrawPatch();
        gamePart.Child = DrawGame();
        var ready = chosen is { Fit: not (RomPatchFit.No or RomPatchFit.Done) };
        newPart.IsEnabled = ready;
        newPart.Opacity = ready ? 1 : 0.45;
    }

    private StackPanel DrawPatch()
    {
        var all = new StackPanel();
        if (patches.Count == 1) all.Children.Add(Line(Path.GetFileName(Current.Patch.FilePath), 15, "TextBrush", FontWeights.SemiBold));
        else
        {
            all.Children.Add(Text($"Hay {patches.Count} parches. Elige el que quieras aplicar:", 13, "MutedBrush", margin: new Thickness(0, 0, 0, 6)));
            for (var i = 0; i < patches.Count; i++)
            {
                var one = i;
                var file = Path.GetFileName(patches[i].Patch.FilePath);
                var words = Line(file, 13.5, i == at ? "AccentTextBrush" : "TextBrush", FontWeights.SemiBold);
                var choice = new Button { Content = words, HorizontalAlignment = HorizontalAlignment.Left, MinHeight = 0, Padding = new Thickness(12, 6, 12, 7), Margin = new Thickness(0, 0, 0, 5), IsEnabled = found.Count == patches.Count, Style = (Style)Application.Current.FindResource("QuietButton") };
                choice.SetResourceReference(BackgroundProperty, i == at ? "MintBrush" : "HoverBrush");
                AutomationProperties.SetName(choice, file + (i == at ? ", elegido" : ""));
                choice.Click += (_, _) =>
                {
                    if (working) return;
                    Choose(one);
                    ((StackPanel)patchPart.Child).Children.OfType<Button>().ElementAt(one).Focus();
                };
                all.Children.Add(choice);
            }
        }
        var facts = new List<string> { Current.Patch.Kind == RomPatchKind.Xdelta ? "xdelta" : Current.Patch.Kind.ToString().ToUpperInvariant(), Size(new FileInfo(Current.Patch.FilePath).Length) };
        if (Current.Archive is { } archive) facts.Add($"dentro de {Path.GetFileName(archive)}");
        all.Children.Add(Text(string.Join("  ·  ", facts), 12.5, "MutedBrush", margin: new Thickness(0, 2, 0, 0)));
        return all;
    }

    private StackPanel DrawGame()
    {
        var all = new StackPanel();
        if (found.Count < patches.Count)
        {
            all.Children.Add(Text("Buscando en tu biblioteca el juego que pide…", 13.5, "MutedBrush"));
            return all;
        }
        var (candidates, problem) = found[at];
        var others = candidates.Where(game => game.Fit is not (RomPatchFit.No or RomPatchFit.Done) && game != chosen).ToList();
        var (words, good) = problem is not null ? (problem, false) : Verdict();
        var told = Text((good ? "✓  " : "") + words, 13.5, good ? "MintBrush" : "WarningBrush", good ? FontWeights.SemiBold : FontWeights.Normal);
        AutomationProperties.SetLiveSetting(told, AutomationLiveSetting.Polite);

        var actions = new WrapPanel { Margin = new Thickness(0, 9, 0, 0) };
        void Action(string text, Action go)
        {
            var button = new Button { Content = text, Margin = new Thickness(0, 0, 8, 0) };
            button.Click += (_, _) => { if (!working) go(); };
            actions.Children.Add(button);
        }
        if (chosen is not null && others.Count > 0 && !listing) Action("Elegir _otro juego", () => { listing = true; Draw(); });
        if (problem is null && !good) Action("_Buscar en el PC…", Pick);

        if (chosen is { } game)
        {
            var row = Row(game);
            var cover = new ContentControl { Content = row, ContentTemplate = links.Cover, Focusable = false, Width = 96, Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Top };
            told.Margin = new Thickness(0, 7, 0, 0);
            all.Children.Add(new DockPanel { Children = { cover, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children =
            {
                Text(row.Name, 17, "TextBrush", FontWeights.SemiBold), Line($"{row.View.Name}  ·  {row.FileName}", 12.5, "MutedBrush"), told, actions,
            } } } });
        }
        else foreach (var part in new UIElement[] { told, actions }) all.Children.Add(part);

        if (others.Count > 0 && (listing || chosen is null))
        {
            var covers = new CardsPanel { MinimumCard = 112, MaximumCard = 136, Margin = new Thickness(-6, 12, -6, 0) };
            foreach (var other in others)
            {
                var card = Pieces.Cover(Row(other), links.Cover, _ => { if (!working) Choose(other); });
                card.ToolTip = Path.GetFileName(other.RomPath);
                card.VerticalAlignment = VerticalAlignment.Bottom;
                covers.Children.Add(card);
            }
            all.Children.Add(covers);
        }
        return all;
    }

    // What the patch says of the chosen game, or of the one that is missing.
    private (string Words, bool Good) Verdict()
    {
        var patch = Current.Patch;
        var wanted = patch.Wanted;
        if (asked is not null && chosen is { Fit: RomPatchFit.Exact or RomPatchFit.Likely } && chosen.RomPath != asked.FilePath)
            return ($"Este parche es para este juego, no para «{asked.Name}».", true);
        switch (chosen?.Fit)
        {
            case RomPatchFit.Exact: return ("Es justo el juego que pide este parche.", true);
            case RomPatchFit.Likely: return ("El parche encaja con este juego.", true);
            case RomPatchFit.Done: return ("Este juego ya lleva puesto el parche.", false);
            case RomPatchFit.Unknown: return ("Este parche no dice qué juego necesita. Comprueba que sea este en la página donde lo descargaste: con otro, el juego nuevo no funcionaría.", false);
            case RomPatchFit.No:
                return (wanted is null ? "Este parche no es para este juego, o es para otra versión."
                    : chosen.Version is { } version ? $"Este parche pide {wanted}, y este es {version}." : $"Este parche pide {wanted}, y este es otra versión o ya está modificado.", false);
        }
        if (patch.Kind == RomPatchKind.Ips)
            return (found[at].Games.Any(game => game.Fit != RomPatchFit.No) ? "Este parche no dice qué juego necesita. Elige el que ponga en la página donde lo descargaste:" : "No tienes en la biblioteca ningún juego al que se le pueda aplicar.", false);
        if (patch.Kind == RomPatchKind.Xdelta)
            return (found[at].Games.Any(game => game.Fit != RomPatchFit.No) ? "Este parche no dice qué juego necesita. Elige el que ponga en la página donde lo descargaste:"
                : "Ninguno de los juegos de tu biblioteca encaja con este parche." + (patch.SourceName is { } made ? $" Está hecho sobre «{made}»." : " En la página donde lo descargaste pone cuál necesita."), false);
        if (wanted is null) return ($"El juego que pide este parche no está en tu biblioteca. Ocupa {Size(patch.SourceSize ?? 0)}: en la página donde lo descargaste pone cuál es.", false);
        // The same game in another version is what is wrong most of the times.
        var near = found[at].Games.FirstOrDefault(game => game.Version is { } version && version.Split(" (")[0] == wanted.Split(" (")[0]);
        return ($"Este parche pide {wanted}, que no está en tu biblioteca." + (near is null ? "" : $" El que tienes es {near.Version}, y con ese no funciona."), false);
    }

    private async void Pick()
    {
        if (links.Pick() is not { } row) return;
        if (!games.Any(game => game.FilePath.Equals(row.FilePath, StringComparison.OrdinalIgnoreCase)))
        {
            games.Add(row);
            try
            {
                // It is looked at with each patch: another one can be chosen later.
                for (var i = 0; i < patches.Count; i++)
                {
                    var (patch, archive) = patches[i];
                    if (found[i].Problem is null) found[i].Games.AddRange(await Task.Run(() => patch.Compare([row.FilePath], archive, leaving.Token), leaving.Token));
                }
            }
            catch (Exception error) when (error is OperationCanceledException or InvalidDataException)
            {
                return;
            }
        }
        if (working) return;
        if (found[at].Games.FirstOrDefault(game => game.RomPath.Equals(row.FilePath, StringComparison.OrdinalIgnoreCase)) is { } read) Choose(read);
        else Say("No se pudo leer ese juego. Ciérralo si lo tienes abierto y vuelve a elegirlo.", true);
    }

    private string Folder => folder ?? Path.GetDirectoryName(chosen!.RomPath)!;

    // That of the original, or that of the author when the console takes it: some hacks turn a .gb into a .gbc.
    private string Extension => Current.Patch.TargetName is { } made && Row(chosen!).View.Platform.Accepts(made) ? Path.GetExtension(made).ToLowerInvariant() : Path.GetExtension(chosen!.RomPath);

    // A colon cannot be in the name of a file: with a low line, the library shows it again.
    private static string FileName(string written) => string.Concat(written.Replace(':', '_').Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.', ' ');

    private string Destination(string written) => Path.Combine(Folder, FileName(written) + Extension);

    // Without an old one with that name.
    private string Free(string wanted)
    {
        var free = wanted;
        for (var i = 2; Path.Exists(Destination(free)) && i < 100; i++) free = $"{wanted} {i}";
        return free;
    }

    // Whether it can be created, and what is missing.
    private void Check()
    {
        if (working) return;
        var can = chosen is { Fit: not (RomPatchFit.No or RomPatchFit.Done) };
        string? problem = null;
        if (can)
        {
            folderText.Text = Folder;
            folderText.ToolTip = Folder;
            var destination = Destination(name.Text);
            problem = FileName(name.Text).Length == 0 ? "Escribe el nombre del juego nuevo."
                : Path.Exists(destination) ? $"Ya hay un archivo «{Path.GetFileName(destination)}» en esa carpeta. Escribe otro nombre."
                : PokemonRandomizer.MissingSpace(Current.Patch.TargetSize ?? new FileInfo(chosen!.RomPath).Length, destination) is > 0 and var missing ? $"Falta espacio en esa unidad: hay que liberar {Size(missing)}."
                : null;
        }
        Say(problem ?? (can ? "Se crea un juego nuevo: el original no se toca." : ""), problem is not null);
        create.IsEnabled = can && problem is null;
    }

    private void Say(string words, bool wrong = false)
    {
        status.Text = words;
        status.SetResourceReference(TextBlock.ForegroundProperty, wrong ? "WarningBrush" : "MutedBrush");
    }

    private async Task Create()
    {
        if (working || chosen is not { } game) return;
        var order = new Order(Current.Patch, Row(game), Destination(name.Text), same is { Visibility: Visibility.Visible, IsChecked: true });
        (working, create.IsEnabled, newPart.IsEnabled, bar.Value, bar.Visibility) = (true, false, false, 0, Visibility.Visible);
        Say("Creando el juego…");
        var error = await links.Create(order, new Progress<double>(done => bar.Value = done), leaving.Token);
        (working, bar.Visibility) = (false, Visibility.Collapsed);
        if (leaving.IsCancellationRequested || error is null)
        {
            closed.TrySetResult(error is null ? order : null);
            return;
        }
        newPart.IsEnabled = create.IsEnabled = true;
        Say(error, true);
        create.Focus();
    }

    private static string Size(long bytes) => bytes switch
    {
        >= 1L << 30 => (bytes / (double)(1L << 30)).ToString("0.0", Spanish) + " GB",
        >= 1L << 20 => (bytes / (double)(1L << 20)).ToString("0.#", Spanish) + " MB",
        _ => Math.Max(1, bytes >> 10).ToString(Spanish) + " KB",
    };
}
