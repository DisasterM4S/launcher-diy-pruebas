using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using LauncherDIY.Arceus;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// Opening a game with its emulator, and what follows it while it is played.
public partial class MainWindow
{
    private async void PlayGame(object sender, RoutedEventArgs e) => await LaunchSelected();

    private async void GameDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.Handled || IsFamilyButton(e.OriginalSource)) return;
        if (e.ChangedButton == MouseButton.Left && e.OriginalSource is DependencyObject element &&
            ItemsControl.ContainerFromElement(Games, element) is ListBoxItem)
        {
            await LaunchSelected();
        }
    }

    private async Task LaunchSelected()
    {
        if (Selected is not { } row || launching)
            return;

        // With a game waiting, playing is going back to it, or leaving it for another one.
        if (GameBreak.On)
        {
            if (playedRow == row.Entry.Id)
            {
                GameBreak.Return();
                return;
            }
            GameBreak.Drop();
        }
        var platform = Current.Platform;
        if (!File.Exists(row.FilePath))
        {
            RefreshGames(row.Entry.Id);
            ShowStatus("El juego cambió de ubicación. Usa «Localizar archivo» para encontrarlo.", true);
            return;
        }

        var link = row.Entry.SsLink;
        if (link ? !await CanOpenSsLink() : !EngineOf(platform).Ready && !ShowEngineSetup(platform)) return;
        var engine = EngineOf(platform);
        if (!link && !engine.Ready) return;
        var (executable, emulatorName) = link ? (SsLinkApp.Program, SsLinkApp.Name) : platform.RunsAlone ? (row.FilePath, row.Name) : (engine.Executable, engine.Name);
        // Two of the same one would write over the save of each other.
        if (platform.RunsAlone && await Task.Run(() => PcGame.IsOpen(row.FilePath)))
        {
            ShowStatus($"«{row.Name}» ya está abierto. Si no ves su ventana, mira en la barra de tareas.", true);
            return;
        }
        if (!platform.RunsAlone && !await HasRuntime(emulatorName, executable!)) return;
        var withAzahar = platform.Id == "3ds" && IsAzahar(executable);
        if (withAzahar && (!await AzaharCanOpen(row) || !await AllowRpc(row, executable!))) return;

        // The last save of the other computer, before opening.
        launching = true;
        HoldMusic();
        UpdateActions();
        var ready = false;
        try
        {
            // The one that goes between the computers is the save of the emulator.
            ready = link || await PrepareShared(row.Entry, platform, executable);
        }
        finally
        {
            if (!ready)
            {
                launching = false;
                HoldMusic();
                UpdateActions();
            }
        }
        if (!ready) return;

        // A variant of Arceus has its own Eden. The first time it has to copy it.
        var player = executable;
        if (!link && ArceusVariant.Is(row.FilePath))
            try
            {
                ShowStatus($"Preparando «{row.Name}»…");
                player = (await Task.Run(() => ArceusEden.Prepare(row.FilePath, executable))).Executable;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                launching = false;
                HoldMusic();
                UpdateActions();
                ShowStatus(error is GameUnreadableException or ArceusEden.NotReadyException ? error.Message : "No se pudo preparar la versión randomizada. " + error.Message, true);
                return;
            }

        PauseAutoCopy();
        UpdateActions();
        ShowStatus($"Abriendo {emulatorName}…");
        Sounds.Play(Sounds.Kind.Launch);
        var speed = link ? null : GameSpeed.Prepare(platform.Id, executable!);
        var root = (Grid)Content;
        var curtain = Motion.Enabled ? new LaunchCurtain(row, emulatorName, coverImages.LoadTile(row.Entry) ?? row.View.Drawing(), speed) : null;
        if (curtain is not null) root.Children.Add(curtain);
        var started = false;
        try
        {
            Action<int>? onStarted = null;
            bool wonderTrades = platform.Id == "3ds" && AzaharWonderTrades.HasPool(row.FilePath);
            // Every Azahar game is watched: a Permadeath variant gets its dead Pokémon's items back in the bag.
            if (withAzahar)
            {
                // Each ROM file gets its own save: a freshly generated seed must not open an older run.
                var dataRoot = DataRoot;
                try
                {
                    var store = Path.Combine(dataRoot, "Partidas 3DS");
                    var romPath = row.FilePath;
                    var exe = executable!;
                    await Task.Run(() => AzaharSaves.Prepare(exe, romPath, store));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    ShowStatus("No se pudo separar la partida de esta ROM: " + error.Message, true);
                }
                var progress = new Progress<string>(message => ShowStatus(message));
                var azahar = executable!;
                onStarted = processId =>
                {
                    _ = AzaharShowdownSession.WatchAsync(processId, row.FilePath,
                        progress, showdownCancellation.Token, row.Entry.ExportShowdown, row.Entry.NuzlockeAssist,
                        row.Entry.NuzlockeDuplicates, wonderTrades, row.Entry.BothBikes);
                    // The wheel and the change of team after each Gym Badge.
                    _ = AzaharShowdownSession.WatchGymsAsync(processId, row.FilePath, new GymScreen(processId, azahar), progress, showdownCancellation.Token);
                    _ = Task.Run(() => AzaharSpeedHold.WatchAsync(processId, azahar, showdownCancellation.Token));
                    // A copy of the run after each save in the game.
                    if (row.Game is not null &&
                        AzaharSaves.SaveFile(azahar, row.FilePath, Path.Combine(dataRoot, "Partidas 3DS")) is { } copied)
                    {
                        var copies = new AzaharSaveCopies(row.FilePath, copied, Path.Combine(dataRoot, CopiesFolder));
                        _ = Task.Run(() => copies.WatchAsync(processId, progress, showdownCancellation.Token));
                    }
                    // Permadeath: a team wipe sends the fallen to Muertos in the last save, except one survivor.
                    if (AzaharSaves.SaveDataDirectory(azahar, row.FilePath) is { } saveData3ds)
                    {
                        var saveFile = Path.Combine(saveData3ds, "00000001", "main");
                        var backups = Path.Combine(dataRoot, "Copias antes de una derrota", AzaharSaves.Key(row.FilePath));
                        _ = AzaharShowdownSession.WatchWipesAsync(processId, saveFile, backups, progress,
                            showdownCancellation.Token);
                    }
                };
            }
            // A copy of each save, as in the consoles.
            if (row.HasPcRun) onStarted = processId => _ = Task.Run(() => new PcSaveCopies(row.FilePath, DataRoot).WatchAsync(() => IsRunning(processId), showdownCancellation.Token));
            if (link) onStarted = processId => FollowSsLink(processId, row, executable!);
            // Platinum brings the rest in its ROM; what needs a window, the team for Showdown and the statistics are followed from here.
            if (platform.Id == "ds" && MelonSession.Supported(executable!) && (PokemonGames.IsPlatinum(row.FilePath) || MelonSession.Needed(row.FilePath, row.Entry.ExportShowdown)))
            {
                var progress = new Progress<string>(message => ShowStatus(message));
                var melon = executable!;
                onStarted = processId => _ = Task.Run(() =>
                    MelonSession.WatchAsync(processId, row.FilePath, new GymScreen(processId, melon), progress, row.Entry.ExportShowdown, showdownCancellation.Token));
            }
            // Leyendas Pokémon: Arceus. Its original game is only looked at for the team for Showdown.
            if (platform.Id == "switch" && PokemonGames.IsArceus(row.FilePath))
            {
                var progress = new Progress<string>(message => ShowStatus(message));
                var eden = executable!;
                onStarted = processId => _ = Task.Run(() =>
                    EdenSession.WatchAsync(processId, row.FilePath, new GymScreen(processId, eden, hisui: true), progress, row.Entry.ExportShowdown, showdownCancellation.Token));
            }
            if (platform.Id is "3ds" or "ds") _ = NameMachines(platform, row.FilePath);
            if (live is not null && LiveTeam.Supports(row.FilePath)) live.Follow(row.FilePath, row.Name);
            var before = await RunBeforePlaying(row, platform, executable);
            var result = await EmulatorLauncher.StartAsync(platform, row.Entry, player, processId =>
            {
                onStarted?.Invoke(processId);
                if (!link)
                {
                    opened[processId] = row.FilePath;
                    told.RemoveWhere(one => one.Item1 == processId);
                    WarnOfStates(processId, row, platform, executable!);
                }
                _ = Task.Run(() => playTime.WatchAsync(processId, row.Entry.Id, row.Name, platform.Name, showdownCancellation.Token));
                if (!link) WatchShared(processId, row.Entry, executable);
                _ = WaitForEnd(processId, row, platform, executable, showdownCancellation.Token);
                if (speed is not null) _ = GameSpeed.WatchAsync(processId, speed, showdownCancellation.Token);
                RemindToSave(processId, row, platform, executable);
                _ = LeaveWithPad(processId, emulatorName, showdownCancellation.Token);
                // SS Link does not wait: the others go on playing.
                if (!link) _ = GameBreak.WatchAsync(processId, (game, kind) =>
                {
                    playedRow = row.Entry.Id;
                    return OpenBreak(processId, row, platform, game, kind);
                }, showdownCancellation.Token);
                if (sofa is not null) _ = ReturnToSofa(processId, row, platform, executable, before, showdownCancellation.Token);
                // The other consoles get a copy of the run after each save as well.
                if (platform.Id != "3ds" && PokemonSaves.SaveFile(platform, row.FilePath, executable, "") is { } save)
                {
                    var copies = new AzaharSaveCopies(row.FilePath, save, Path.Combine(DataRoot, CopiesFolder));
                    var status = new Progress<string>(message => ShowStatus(message));
                    _ = Task.Run(() => copies.WatchAsync(processId, status, showdownCancellation.Token));
                }
            });
            started = result.Issue is LaunchIssue.None or LaunchIssue.EndedNormally;
            if (started)
                RememberPlayed(row.Entry.Id);
            if (Current.Platform.Id != platform.Id)
                return;

            var message = result.Issue switch
            {
                LaunchIssue.None when MissingOptions(row, executable) is { } missing => $"«{row.Name}» se ha abierto en {emulatorName}, pero sin: {missing}. Para tenerlo, cierra Azahar y pulsa «Activar» en la ficha del juego.",
                LaunchIssue.None when platform.RunsAlone => $"«{row.Name}» se ha abierto.",
                LaunchIssue.EarlyExit when platform.RunsAlone => $"«{row.Name}» se cerró nada más abrirse, con el código {result.ExitCode}. Prueba a abrirlo desde su carpeta para ver qué dice.",
                LaunchIssue.CannotStart when platform.RunsAlone => $"Windows no ha podido abrir «{row.Name}». Mira si tu antivirus lo ha bloqueado.",
                LaunchIssue.None => $"«{row.Name}» se ha abierto en {emulatorName}.",
                LaunchIssue.EndedNormally => $"{emulatorName} se ha cerrado enseguida. Comprueba si el juego está en otra ventana.",
                LaunchIssue.EmulatorMissing when link => "SS Link ya no está donde estaba. Instálalo otra vez desde su página.",
                LaunchIssue.EmulatorMissing => $"{emulatorName} ya no está donde estaba. Elígelo en «Configurar emulador».",
                LaunchIssue.GameMissing => "El archivo ya no está en su ubicación. Localízalo de nuevo.",
                LaunchIssue.UnsupportedFile => "El formato del archivo no es compatible con esta consola.",
                LaunchIssue.EarlyExit => $"{emulatorName} se cerró con el código {result.ExitCode}. Revisa su configuración y el archivo del juego.",
                _ => $"No se pudo abrir {emulatorName}. Comprueba su programa y su configuración.",
            };
            if (result.Issue == LaunchIssue.GameMissing)
                RefreshGames(row.Entry.Id);
            if (result.Issue == LaunchIssue.None &&
                onStarted is null && (platform.Id == "ds" ? !MelonSession.Supported(executable!) && MelonSession.Needed(row.FilePath, row.Entry.ExportShowdown)
                    : row.Entry.ExportShowdown || row.Entry.NuzlockeAssist || row.Entry.BothBikes || wonderTrades))
                message = platform.Id == "ds" ? "La ruleta, las cartas, el equipo rotatorio y Showdown necesitan abrir la variante con melonDS." : "El seguimiento de Pokémon necesita abrir la variante con Azahar.";
            ShowStatus(message, result.Issue is not (LaunchIssue.None or LaunchIssue.EndedNormally) || result.Issue == LaunchIssue.None && MissingOptions(row, executable) is not null);
        }
        finally
        {
            launching = false;
            HoldMusic();
            UpdateActions();
            if (curtain is not null) await curtain.Leave(root, started);
        }
    }

    private static bool IsRunning(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return !process.HasExited;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return false;
        }
    }

    // The game over which the app was opened the last time.
    private Guid playedRow;
    private bool rpcRefused;
    private bool runtimeRefused;

    // Says that the emulator needs Visual C++ before Windows does it with the name of a DLL. False when it is better not to open the game yet.
    private async Task<bool> HasRuntime(string emulator, string executable)
    {
        if (runtimeRefused || (await Task.Run(() => VisualRuntime.Missing(executable))).Count == 0) return true;
        var question = $"{emulator} necesita {VisualRuntime.Name}";
        const string words = "Este PC no lo tiene, o le falta una parte. Es gratis: descárgalo de la página de Microsoft, ábrelo para instalarlo y pulsa Jugar otra vez.";
        var download = sofa is { } page ? await page.Choose(question, words, [new("Descargar"), new("Abrir de todas formas")]) == 0
            : Dialog.Yes(this, "Visual C++", question, words, "_Descargar", "_Abrir de todas formas");
        if (!download)
        {
            runtimeRefused = true;
            return true;
        }
        DownloadRuntime();
        return false;
    }

    private void DownloadRuntime()
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(VisualRuntime.Download.AbsoluteUri) { UseShellExecute = true });
            ShowStatus("Visual C++ se descarga en tu navegador. Instálalo y pulsa Jugar otra vez.");
        }
        catch (Exception error) when (error is Win32Exception or IOException or InvalidOperationException)
        {
            ShowStatus($"No se pudo abrir el navegador. Descárgalo de {VisualRuntime.Download}", true);
        }
    }

    private static bool IsAzahar(string? executable) => string.Equals(Path.GetFileName(executable), "azahar.exe", StringComparison.OrdinalIgnoreCase);

    // The options of the game that are not going to work, because Azahar does not let the app follow it. Null when they all do.
    private static string? MissingOptions(GameRow row, string? executable) =>
        row.Exists && !row.Entry.SsLink && row.Entry.PlatformId == "3ds" && IsAzahar(executable) && AzaharRpc.Options(row.Entry) is { Count: > 0 } options &&
        AzaharRpc.Of(executable!) == AzaharRpc.Situation.Off ? string.Join(", ", options) : null;

    // With another game in Azahar this one would use its save. And an encrypted one does not open.
    private async Task<bool> AzaharCanOpen(GameRow row)
    {
        if (await Task.Run(() => AzaharRom.Encrypted(row.FilePath)))
        {
            ShowStatus(EncryptedText, true);
            return false;
        }
        // It may be closing right now.
        launching = true;
        UpdateActions();
        try
        {
            for (var wait = 0; AzaharRpc.IsOpen(); wait++)
            {
                if (wait == 12)
                {
                    const string question = "Azahar ya está abierto", words = "Guarda dentro del juego, cierra Azahar y pulsa Jugar otra vez. Con los dos abiertos se mezclarían las partidas.";
                    if (sofa is { } page) await page.Choose(question, words, [new("Entendido")]);
                    else Dialog.Tell(this, "Azahar", question, words);
                    return false;
                }
                await Task.Delay(250);
            }
        }
        finally
        {
            launching = false;
            UpdateActions();
        }
        return true;
    }

    private const string EncryptedText = "Este juego está cifrado y Azahar no puede abrirlo. Hace falta una copia descifrada de tu cartucho.";

    private async void TurnOnRpc(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } row || GetEngineExecutable(Current.Platform) is not { } azahar) return;
        if (await TurnOnRpc(azahar, "Azahar está abierto. Ciérralo y pulsa «Activar» otra vez.")) ShowStatus("Activado. Al jugar funcionarán todas las opciones de este randomizado.");
        ShowRpc(row);
    }

    // False when it could not be done, and it has been told.
    private async Task<bool> TurnOnRpc(string executable, string open)
    {
        if (await Task.Run(() => EmulatorUpdateCatalog.IsRunning(executable)))
        {
            ShowStatus(open, true);
            return false;
        }
        try
        {
            new AzaharConfig(executable).EnableRpc();
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ShowStatus($"No se pudo cambiar la configuración de Azahar. {error.Message}", true);
            return false;
        }
    }

    // Asks once to turn on what some options of the variant need. False when it is better not to open the game yet.
    // Live: for the window of the team, that has just been asked for.
    private async Task<bool> AllowRpc(GameRow row, string executable, bool live = false)
    {
        if (rpcRefused && !live || !IsAzahar(executable) || !live && !AzaharRpc.Needed(row.Entry) && !(this.live is not null && LiveTeam.Supports(row.FilePath))) return true;
        var situation = AzaharRpc.Of(executable);
        if (situation == AzaharRpc.Situation.Ready) return true;
        var open = live ? "Azahar está abierto. Ciérralo y elige «Equipo en directo» otra vez." : "Azahar está abierto. Ciérralo y pulsa Jugar otra vez.";
        // Before its first start there is no choice of the player to respect: it starts already prepared.
        if (situation == AzaharRpc.Situation.NeverOpened)
        {
            await TurnOnRpc(executable, open);
            return true;
        }
        var question = live ? "¿Activar en Azahar lo que necesita el equipo en directo?" : "¿Activar en Azahar lo que necesita este randomizado?";
        var words = (live ? "Para ver tu equipo a tiempo real, Launcher DIY lee la partida mientras juegas. " : "Algunas de sus opciones, como el Nuzlocke asistido, los Viales, el equipo rotatorio o la ruleta de medallas, funcionan porque Launcher DIY sigue la partida mientras juegas. ") +
            "Para eso Azahar tiene que tener activado «Enable RPC server», y ahora no lo está.";
        var yes = sofa is { } page ? await page.Choose(question, words, [new("Sí, activarlo"), new("Ahora no")]) == 0 : Dialog.Yes(this, "Azahar", question, words, "_Activar", "_Ahora no");
        if (!yes)
        {
            rpcRefused = true;
            return true;
        }
        if (await TurnOnRpc(executable, open)) return true;
        if (EmulatorUpdateCatalog.IsRunning(executable)) return false;
        rpcRefused = true;
        return true;
    }
}
