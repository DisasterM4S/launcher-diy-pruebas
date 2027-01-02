using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// For who has just arrived and for when something goes wrong: the first steps, what is checked, and the notices about Azahar.
public partial class MainWindow
{
    // ---- The first steps ----

    private static string StepsMark => Path.Combine(DataRoot, "Primeros pasos vistos.txt");

    private bool stepsClosed = File.Exists(StepsMark);

    // Until something is played or randomized. It never comes back.
    private void RefreshSteps()
    {
        if (stepsClosed || initialLoad.IsReadOnly || state.Games.Any(game => game.LastPlayed is not null || PokemonVariantFiles.IsVariant(game)))
        {
            FirstSteps.Visibility = Visibility.Collapsed;
            return;
        }
        // The console of the first game, when the one on the screen has none.
        var platform = state.Games.Count == 0 || state.Games.Any(game => game.PlatformId == Current.Platform.Id) ? Current.Platform : PlatformCatalog.Get(state.Games[0].PlatformId);
        var (added, ready) = (state.Games.Count > 0, EngineOf(platform).Ready);
        FirstSteps.Visibility = Visibility.Visible;
        FirstStepsList.Children.Clear();
        FirstStepsList.Children.Add(Step(1, "Añade tu juego", added, now: !added, () => ImportGames(this, new RoutedEventArgs())));
        // Without a game it is not known which one.
        FirstStepsList.Children.Add(Step(2, added && platform.RunsAlone ? "Los juegos de PC no necesitan emulador" : added ? $"Prepara el emulador de {platform.Name}" : "Prepara su emulador", added && ready, now: added && !ready, !added ? null : () =>
        {
            ShowEngineSetup(platform);
            RefreshSteps();
        }));
        FirstStepsList.Children.Add(Step(3, platform.RunsAlone ? "Elige el juego y pulsa Jugar" : "Elige el juego y pulsa Jugar o Randomizar", false, now: added && ready, null));
    }

    private static FrameworkElement Step(int number, string words, bool done, bool now, Action? press)
    {
        var text = Pieces.Text($"{(done ? "✓" : number)}   {words}", 13, now ? "TextBrush" : "MutedBrush", now ? FontWeights.SemiBold : FontWeights.Normal);
        text.VerticalAlignment = VerticalAlignment.Center;
        System.Windows.Automation.AutomationProperties.SetName(text, $"Paso {number}: {words}{(done ? ", hecho" : "")}");
        if (press is null || done) return new Border { Child = text, Padding = new Thickness(10, 5, 10, 6), Margin = new Thickness(0, 2, 6, 2) };
        var button = new Button { Content = text, MinHeight = 0, Padding = new Thickness(10, 5, 10, 6), Margin = new Thickness(0, 2, 6, 2) };
        System.Windows.Automation.AutomationProperties.SetName(button, $"Paso {number}: {words}");
        button.Click += (_, _) => press();
        return button;
    }

    private void CloseSteps(object sender, RoutedEventArgs e)
    {
        stepsClosed = true;
        Try(() => File.WriteAllText(StepsMark, ""));
        RefreshSteps();
    }

    // ---- Algo no funciona ----

    private void OpenCheckup()
    {
        var page = new CheckupPage(new(() =>
        {
            var (now, app, data) = (state, AppContext.BaseDirectory, DataRoot);
            return Task.Run(() => Checkup.Run(now, app, data, GameRow.Title));
        }, Repair, items => Checkup.Report(items, state, AppUpdates.Current.ToString(3), DataRoot), initialLoad.IsReadOnly));
        page.BackRequested += () => OpenSettings(this, new RoutedEventArgs());
        ShowPage(page, PageColor);
    }

    private async Task Repair(Checkup.Item item)
    {
        switch (item.Fix)
        {
            case Checkup.Fix.Runtime:
                DownloadRuntime();
                break;
            case Checkup.Fix.Emulator when item.Console is { } console:
                ShowEngineSetup(PlatformCatalog.Get(console));
                break;
            case Checkup.Fix.Rpc when GetEngineExecutable(PlatformCatalog.Get("3ds")) is { } azahar:
                if (!await TurnOnRpc(azahar, "Azahar está abierto.")) Dialog.Tell(this, "Azahar", "No se pudo activar", StatusText.Text + " Cierra Azahar y pulsa «Activar» otra vez.");
                break;
        }
    }

    // ---- Games opened from Azahar itself ----

    private readonly DispatcherTimer outsideTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    // What each Azahar was opened with from here, and what has already been told of each one.
    private readonly Dictionary<int, string> opened = [];
    private readonly HashSet<(int, string)> told = [];
    private bool lookingOutside;

    private void StartOutside()
    {
        outsideTimer.Tick += async (_, _) => await LookOutside();
        outsideTimer.Start();
    }

    private async Task LookOutside()
    {
        if (lookingOutside || launching) return;
        lookingOutside = true;
        try
        {
            var games = state.Games.Where(game => game.PlatformId == "3ds" && !game.SsLink).ToList();
            var known = new Dictionary<int, string>(opened);
            var found = await Task.Run(() => FindOutside(games, known));
            foreach (var (process, game, trouble) in found)
            {
                if (launching || !told.Add((process, game.FilePath))) continue;
                var name = GameRow.Title(game);
                var (title, words) = trouble.OtherSave
                    ? ("Esta partida es de otro juego", $"Has abierto «{name}» desde Azahar y ha cargado la partida de {(OwnerName(trouble.Owner) is { } owner ? $"«{owner}»" : "otra variante")}. No guardes: cierra Azahar y ábrelo con «Jugar» en Launcher DIY.")
                    : ("Launcher DIY no sigue esta partida", $"Has abierto «{name}» desde Azahar, así que no funciona: {string.Join(", ", trouble.Missing)}. Guarda dentro del juego, cierra Azahar y ábrelo con «Jugar» en Launcher DIY.");
                SaveReminderWindow.ShowWarning("Aviso de Azahar", title, words, 40);
                ShowStatus(words, true);
            }
        }
        finally
        {
            lookingOutside = false;
        }
    }

    private static List<(int Process, GameEntry Game, AzaharOutside.Trouble Trouble)> FindOutside(List<GameEntry> games, Dictionary<int, string> known)
    {
        var found = new List<(int, GameEntry, AzaharOutside.Trouble)>();
        var open = Process.GetProcessesByName("azahar");
        if (open.Length > 0) games = games.Where(game => File.Exists(game.FilePath)).ToList();
        foreach (var process in open)
        {
            using (process)
            {
                try
                {
                    if (games.Count == 0 || process.MainModule?.FileName is not { } executable ||
                        FileUsers.OpenIn(process.Id, games.Select(game => game.FilePath).ToList()) is not { } file || known.GetValueOrDefault(process.Id) is { } ours && StringComparer.OrdinalIgnoreCase.Equals(ours, file)) continue;
                    var game = games.First(game => game.FilePath == file);
                    if (AzaharOutside.Look(executable, game) is { } trouble) found.Add((process.Id, game, trouble));
                }
                catch (Exception error) when (error is Win32Exception or InvalidOperationException) { }
            }
        }
        return found;
    }

    private string? OwnerName(string? rom) => rom is null ? null
        : state.Games.FirstOrDefault(game => StringComparer.OrdinalIgnoreCase.Equals(game.FilePath, rom)) is { } game ? GameRow.Title(game) : Path.GetFileNameWithoutExtension(rom);

    // ---- Saved states ----

    // Only where the app keeps something apart from the save. It says it once each time the game is opened.
    private void WarnOfStates(int processId, GameRow row, Platform platform, string executable)
    {
        if (platform.Id == "3ds" ? AzaharRpc.Options(row.Entry).Count == 0 : platform.Id != "ds" || !MelonSession.Supported(executable) || !MelonSession.Needed(row.FilePath, row.Entry.ExportShowdown)) return;
        var said = new HashSet<SavedStates.Use>();
        _ = Task.Run(() => SavedStates.WatchAsync(processId, platform.Id, executable, row.FilePath, use => Dispatcher.BeginInvoke(() =>
        {
            if (!said.Add(use)) return;
            if (use == SavedStates.Use.Loaded)
                SaveReminderWindow.ShowWarning("Aviso de estados guardados", "Has cargado un estado guardado", "El juego ha vuelto atrás, pero lo que Launcher DIY tenía apuntado no: las capturas del Nuzlocke, las muertes o la ruleta pueden no cuadrar. Para volver atrás, usa las copias de «Mi partida».", 25);
            else if (!said.Contains(SavedStates.Use.Loaded))
                SaveReminderWindow.ShowWarning("Aviso de estados guardados", "Guarda también dentro del juego", "Has hecho un estado guardado del emulador. Si lo cargas más tarde, el Nuzlocke y la ruleta pueden descuadrarse.", 15);
        }), showdownCancellation.Token));
    }
}
