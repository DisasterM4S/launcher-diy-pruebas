using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// «Rutas por capturar»: the places that still give a capture in the run that is being played.
internal sealed class RoutesPage : UserControl
{
    private readonly StackPanel body = new() { Margin = new Thickness(0, 0, 10, 10) };
    private readonly List<Button> cells = [];
    private readonly Button back;
    private readonly string game;
    private readonly string romPath;
    private readonly string title;
    private readonly bool live;
    private readonly Func<Task<AzaharRun?>> read;

    // Live: the run also counts what has been caught since the last save.
    public RoutesPage(string game, string romPath, bool live, Func<Task<AzaharRun?>> read)
    {
        (this.game, this.romPath, this.live, this.read, title) = (game, romPath, live, read, TitleOf(romPath));
        AutomationProperties.SetName(this, title);
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        (Content, back) = Pieces.Page(title, Color.FromRgb(0x1F, 0x4E, 0x46), body);
        back.Click += (_, _) => BackRequested?.Invoke();
        body.Children.Add(Text("Mirando qué has capturado ya…", 13.5, "MutedBrush", margin: new Thickness(4)));
        Loaded += async (_, _) =>
        {
            if (cells.Count > 0) return;
            back.Focus();
            await Fill(0);
        };
    }

    // Leyendas Pokémon: Arceus has no routes.
    public static string TitleOf(string romPath) => PokemonGames.IsArceus(romPath) ? "Zonas por capturar" : "Rutas por capturar";

    public event Action? BackRequested;

    // Focus: which of the places gets it.
    private async Task Fill(int focus)
    {
        var run = await read();
        body.Children.Clear();
        cells.Clear();
        if (run is null || run.PlaceCount == 0 || (run.Pending.Count == 0 && run.Unreadable.Count > 0))
        {
            body.Children.Add(Empty("No se ha podido leer qué has capturado en esta partida."));
            back.Focus();
            return;
        }
        body.Children.Add(Text(game, 14, "MutedBrush", margin: new Thickness(4, 0, 0, 0)));
        var left = run.Pending.Count;
        body.Children.Add(Text(left switch { 0 => "Ya has gastado todas las zonas conocidas", 1 => "Te queda 1 zona con captura", _ => $"Te quedan {left} zonas con captura" }, 24, "TextBrush", FontWeights.SemiBold, new Thickness(4, 0, 0, 5)));
        var track = Track(run.PlaceCount - left, run.PlaceCount);
        (track.MaxWidth, track.HorizontalAlignment, track.Margin) = (520, HorizontalAlignment.Stretch, new Thickness(4, 0, 0, 3));
        body.Children.Add(new Grid { MaxWidth = 524, HorizontalAlignment = HorizontalAlignment.Left, Children = { new Border { Width = 524 }, track } });
        body.Children.Add(Text($"{run.PlaceCount - left} de {run.PlaceCount} gastadas", 12.5, "MutedBrush", margin: new Thickness(4, 0, 0, 5)));
        body.Children.Add(Text(NoteOf(run), 13, "MutedBrush", margin: new Thickness(4, 0, 0, 4)));
        var routes = run.Pending.Where(place => place.Name.StartsWith("Ruta ", StringComparison.Ordinal)).ToList();
        var canSpend = run.CanCorrectPlaces && !run.NotSavedYet;
        if (WildPlaces.Of(PokemonGames.Recognize(romPath)) is { } wild && run.Pending.Any(place => wild.MapOf(place.Number) is not null))
            foreach (var map in run.Pending.GroupBy(place => wild.MapOf(place.Number))) Group(map.Key ?? "Otros lugares", [.. map], canSpend);
        else
        {
            Group("Rutas", routes, canSpend);
            Group("Cuevas, ciudades y otros lugares", run.Pending.Except(routes).ToList(), canSpend);
        }
        // They are measured before they can be reached with the controller.
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (cells.Count > 0) cells[Math.Min(focus, cells.Count - 1)].Focus();
            else back.Focus();
            PadGuide.Arrive();
        });
    }

    private string NoteOf(AzaharRun run) =>
        !run.PlacesFromSaves ? "Las apunta el Nuzlocke asistido. En las cuevas con varias plantas, puede quedarte captura en alguna aunque ya no salga aquí."
        : run.PlacesFromGame ? (live ? "Las apunta el Nuzlocke asistido: cuenta todo lo que has gastado hasta ahora, con captura o sin ella." : "Las apunta el Nuzlocke asistido: cuenta las que habías gastado en tu último guardado, con captura o sin ella.")
        : run.NotSavedYet ? "Es una partida nueva: guarda una vez dentro del juego y podrás marcar las zonas en las que se te escape el Pokémon."
        : RunView.Forgetful(romPath) ? "Este juego no recuerda dónde capturaste cada Pokémon. Pulsa una zona cuando la gastes."
        : (live ? "Cuenta todo lo que has capturado hasta ahora." : "Cuenta lo que has capturado hasta tu último guardado dentro del juego.") + " Pulsa una zona si el Pokémon se te escapó, para darla por gastada.";

    private void Group(string title, List<AzaharRun.PendingPlace> places, bool canSpend)
    {
        if (places.Count == 0) return;
        body.Children.Add(Heading($"{title} ({places.Count})"));
        var grid = new CardsPanel { MinimumCard = 200, MaximumCard = 300 };
        foreach (var place in places) grid.Children.Add(canSpend ? Cell(place) : Plain(place));
        body.Children.Add(grid);
    }

    // The live journal closes the places by itself: there is nothing to press.
    private static Border Plain(AzaharRun.PendingPlace place)
    {
        var card = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(13, 10, 13, 11), Margin = new Thickness(3), Child = Text(place.Name, 14.5, "TextBrush", FontWeights.SemiBold) };
        card.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
        return card;
    }

    private Button Cell(AzaharRun.PendingPlace place)
    {
        var name = Text(place.Name, 14.5, "TextBrush", FontWeights.SemiBold);
        var cell = new Button { Style = (Style)Application.Current.FindResource("QuietButton"), Padding = new Thickness(13, 10, 13, 11), Content = name, Margin = new Thickness(3), Cursor = Cursors.Hand };
        cell.SetResourceReference(BackgroundProperty, "SurfaceBrush");
        AutomationProperties.SetName(cell, place.Name);
        cell.SizeChanged += (_, e) => name.Width = Math.Max(0, e.NewSize.Width - 28);
        cell.Click += (_, _) =>
        {
            var spend = new MenuItem { Header = RunView.SpendWords(romPath) };
            spend.Click += async (_, _) => await Spend(place, cells.IndexOf(cell));
            var menu = new ContextMenu { Style = (Style)FindResource("DarkMenu"), PlacementTarget = cell, Placement = PlacementMode.Bottom, Items = { spend } };
            menu.Opened += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Input, () => spend.Focus());
            menu.IsOpen = true;
        };
        cells.Add(cell);
        return cell;
    }

    private async Task Spend(AzaharRun.PendingPlace place, int at)
    {
        try
        {
            await Task.Run(() => RunDiary.Open(romPath).Spend(place.Number));
            Sounds.Play(Sounds.Kind.Choose);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            Dialog.Tell(Window.GetWindow(this), title, "No se ha podido apuntar", error.Message);
            return;
        }
        await Fill(at);
    }
}
