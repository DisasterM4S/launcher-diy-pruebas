using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// What opens over a game that is being played (GameBreak): its pages, which are the same ones of the library, or the whole app.
public partial class MainWindow
{
    // Where the pages of a game open: this window or the one over the game.
    private sealed record Host(Action<UserControl, Color> Show, Action Leave, Window Window);

    private Host Here => new(ShowPage, HidePage, this);

    private Border? waitingStrip;

    private void StartBreak()
    {
        GameBreak.Start(DataRoot);
        GameBreak.InLibrary += ShowWaiting;
        SizeChanged += (_, _) => PlaceWaiting();
    }

    private async Task OpenBreak(int processId, GameRow row, Platform platform, IntPtr game, PadKind kind)
    {
        if (GameBreak.On) return;
        Sounds.Play(Sounds.Kind.Launch);
        // What the game has in its memory has to be asked before it stops.
        AzaharShowdownSession.Collection? live = null;
        if (HasEvolutions(row, platform))
        {
            using var limit = new CancellationTokenSource(1200);
            try
            {
                live = platform.Id == "switch" ? await Task.Run(() => EdenSession.ReadCollection(row.FilePath, processId)).WaitAsync(limit.Token)
                    : platform.Id == "ds" ? await Task.Run(() => MelonSession.ReadCollection(row.FilePath, processId)).WaitAsync(limit.Token)
                    : await Task.Run(() => AzaharShowdownSession.ReadCollectionAsync(processId, limit.Token));
            }
            catch (OperationCanceledException) { }
        }
        if (GameBreak.On) return;

        BreakWindow? window = null;
        var over = new Lazy<Host>(() => new Host((page, _) => window!.Open(page), () => window!.Back(), window!));
        var options = new List<BreakWindow.Option>();
        if (HasEvolutions(row, platform))
            options.Add(new("Evoluciones y movimientos", "Tu equipo y tus cajas: cuándo evoluciona cada uno y qué movimientos aprende.", BreakWindow.Curve, () => OpenEvolutions(row, platform, over.Value, () => Task.FromResult(live))));
        if (row.Game is not null)
            options.Add(new("¿Qué Ball lanzo?", "Lo fácil que es capturar al que tienes delante con cada Poké Ball.", BreakWindow.Ball, () => OpenCatch(row, platform, null, over.Value.Window)));
        if (row.Game is not null && WildPlaces.Of(PokemonGames.Recognize(row.FilePath)) is not null)
            options.Add(new(RoutesPage.TitleOf(row.FilePath), row.Game.IsArceus ? "Los lugares de cada mapa que aún te dan captura en esta partida." : "Las rutas, cuevas y ciudades que aún te dan captura en esta partida.", BreakWindow.Pin, () => OpenRoutes(row, platform, over.Value, live)));
        if (row.Game is not null && PokemonRandomizer.Reads(platform, row.FilePath))
            options.Add(new("Ficha de Pokémon", row.Game.IsArceus ? "Tipos, estadísticas y movimientos de cada especie." : "Tipos, estadísticas, habilidades y movimientos de cada especie.", BreakWindow.Sheet, () => OpenSheet(row, platform, over.Value)));
        if (row.Game is not null)
            options.Add(new("Tus cajas", "Todos tus Pokémon, y cuáles son de un tipo, tienen una naturaleza o buenos IVs.", BreakWindow.Box, () => OpenBoxes(row, platform, over.Value, live)));
        if (row.Game is { IsArceus: true } && live is not null && EdenRules.TradesLeft(row.FilePath, live.Badges) is { } trades)
            options.Add(new("Intercambio prodigioso", trades == 0 ? "No te quedan: ganas dos con cada hito de la historia." : $"Entrega a uno de los tuyos y recibe un Pokémon sorpresa. {(trades == 1 ? "Te queda 1." : $"Te quedan {trades}.")}", BreakWindow.Swap, () =>
            {
                if (trades > 0) EdenRules.AskTrade(processId);
                GameBreak.Return();
            }));
        if (row.HasPcRun)
            options.Add(new("Mi partida", "Tu equipo, tus medallas y las copias, de tu último guardado.", BreakWindow.Medal, () => OpenPcRun(row, over.Value)));
        if (row.Game is not null)
            options.Add(new("Mi partida", row.Game.IsArceus ? "Hitos, lugares, caídos y el próximo rival, de tu último guardado." : "Medallas, zonas, caídos y próximos rivales, de tu último guardado.", BreakWindow.Medal, () => OpenRun(row, platform, over.Value)));
        options.Add(new("Todo Launcher DIY", "La biblioteca, el salón de runs y los ajustes. El juego te espera en pausa.", BreakWindow.Tiles, () => GameBreak.OpenLibrary(this)));

        var facts = platform.Name + (playTime.Total(row.Entry.Id) is >= 60 and var seconds ? $"  ·  {AzaharRun.Duration(seconds)} desde la app" : "");
        var accent = row.Game is null ? ((SolidColorBrush)row.Accent).Color : RunView.AccentOf(row.Game);
        window = new BreakWindow(row.Name, facts, row.Game, row.Game is null ? coverImages.LoadTile(row.Entry) ?? row.View.Drawing() : null, accent, kind, options, live?.Here);
        if (live?.Here is { } where) _ = TellCatch(window, row, platform, live, where);
        await GameBreak.Begin(processId, game, row.Name, window);
    }

    // The same that the page of the places says, without opening it.
    private async Task TellCatch(BreakWindow window, GameRow row, Platform platform, AzaharShowdownSession.Collection live, string where)
    {
        var emulator = EmulatorOf(row.Entry);
        if (await Task.Run(() => ReadRun(row.FilePath, platform, emulator, live).Run) is { PlaceCount: > 0 } run && (run.Pending.Count > 0 || run.Unreadable.Count == 0)) window.TellCatch(run.CanCatchAt(where));
    }

    private static bool HasEvolutions(GameRow row, Platform platform) =>
        row.Exists && row.Game is not null && (platform.Id == "switch" ? row.Game.IsArceus : PokemonRandomizer.OutputExtension(platform, row.FilePath) is not null) && (platform.Id is "3ds" or "switch" || platform.Id == "ds" && PokemonGames.IsPlatinum(row.FilePath));

    // Live: the Pokémon of the game before it stopped, which may have more catches than its save.
    private void OpenRoutes(GameRow row, Platform platform, Host host, AzaharShowdownSession.Collection? live)
    {
        var emulator = EmulatorOf(row.Entry);
        var page = new RoutesPage(row.Name, row.FilePath, live is { Pokemon.Count: > 0 }, () => Task.Run(() => ReadRun(row.FilePath, platform, emulator, live).Run));
        page.BackRequested += host.Leave;
        host.Show(page, PageColor);
    }

    // The way back to the game that waits, while the whole app is used.
    private void ShowWaiting(string? name)
    {
        if (waitingStrip is not null) ((Grid)Content).Children.Remove(waitingStrip);
        waitingStrip = null;
        if (name is null) return;
        var back = new Button { Content = "_Volver al juego", Style = (Style)FindResource("PrimaryButton"), Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        back.Click += (_, _) => GameBreak.Return();
        var words = new TextBlock { Text = $"«{name}» está en pausa", FontSize = 14.5, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 420, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 14, 0) };
        var glyph = SofaGlyphs.Of(PadButton.Sofa, PadGuide.Kind == PadKind.PlayStation ? PadKind.PlayStation : PadKind.Xbox);
        waitingStrip = new Border { CornerRadius = new CornerRadius(20), Padding = new Thickness(20, 8, 9, 8),
            Background = new SolidColorBrush(Color.FromArgb(0xF4, 0x16, 0x17, 0x2A)), BorderBrush = Pieces.Glass(0x48), BorderThickness = new Thickness(1.5), Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { words, glyph, back } } };
        PlaceWaiting();
        ((Grid)Content).Children.Add(waitingStrip);
        Motion.Enter(waitingStrip, 12, 200);
    }

    // The sofa is seen from further away, and has the consoles at the top and its help at the bottom: there it goes under the clock.
    private void PlaceWaiting()
    {
        if (waitingStrip is null) return;
        var far = sofa is not null;
        var scale = far ? Math.Clamp(ActualHeight / 820, 1, 2) : 1;
        waitingStrip.LayoutTransform = new ScaleTransform(scale, scale);
        waitingStrip.VerticalAlignment = far ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        waitingStrip.HorizontalAlignment = far ? HorizontalAlignment.Right : HorizontalAlignment.Center;
        waitingStrip.Margin = far ? new Thickness(0, 78 * scale, 52 * scale, 0) : new Thickness(0, 12, 0, 14);
    }
}
