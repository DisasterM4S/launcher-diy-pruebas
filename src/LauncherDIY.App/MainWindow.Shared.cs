using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Threading;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// The same run in two computers: what arrives is put in its place alone, and before playing there is always a last look.
public partial class MainWindow
{
    private readonly SharedRuns shared = new(DataRoot);
    private readonly DispatcherTimer sharedTimer = new() { Interval = TimeSpan.FromSeconds(8) };
    private readonly Dictionary<Guid, SharedRuns.Check> sharedNow = [];
    // Since when each save waits to be sent. One made while the app was closed, or put back from a copy, is sent once it has been still for a while:
    // a folder that travels may be bringing it, and its note comes behind.
    private readonly Dictionary<string, DateTime> waiting = [];
    // The games open from here: their own watcher sends them.
    private readonly Dictionary<string, Task> sharedPlaying = [];
    private static readonly TimeSpan Still = TimeSpan.FromSeconds(90);
    private Task sharedWork = Task.CompletedTask;
    private CancellationTokenSource? sharedCancellation;
    private bool sharedWarned;
    // What carries the folder, when it is closed. Seen twice before telling it: with Windows just started it may be about to open.
    private SharedRuns.Courier? courierClosed;
    private int timesClosed;
    // The games just played: it is told when their save reaches the other computer. False once it has been told that it is not connected.
    private readonly Dictionary<Guid, bool> delivering = [];
    // What was last told of it, to take it back when it is not true any more.
    private (Guid Game, Syncthing.Reach Reach, string Text)? delivered;

    // The tests say which folder travels: with other data, those of this computer are not looked at.
    private static IReadOnlyList<SharedRuns.Carrier> Carriers(bool closedToo = false) =>
        Environment.GetEnvironmentVariable("LAUNCHER_DIY_CARRIER")?.Split('|') is [{ Length: > 0 } test, .. var by] ? [new(test, by is [var name, ..] ? name : "Syncthing", by is [_, var configuration] ? configuration : null)]
        : AppFolders.Custom is not null ? [] : SharedRuns.Carriers(closedToo);

    private void StartShared()
    {
        if (initialLoad.IsReadOnly) return;
        sharedTimer.Tick += (_, _) => _ = CheckShared();
        sharedTimer.Start();
        Loaded += async (_, _) =>
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            await InviteShared();
            await CheckShared();
        };
    }

    private void StopShared()
    {
        sharedTimer.Stop();
        sharedCancellation?.Cancel();
        try
        {
            Task.WaitAll([sharedWork, .. sharedPlaying.Values], TimeSpan.FromSeconds(8));
            // What was waiting does not stay behind.
            foreach (var id in waiting.Keys)
                if (EntryOf(id) is { } game && !sharedPlaying.ContainsKey(id)) shared.Send(id, game, EmulatorOf(game.PlatformId), playTime.Sessions);
        }
        catch (Exception error) when (error is AggregateException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            System.Diagnostics.Trace.TraceWarning(error.Message);
        }
    }

    private GameEntry? EntryOf(string id) => shared.Now.Juegos.TryGetValue(id, out var link) ? state.Games.FirstOrDefault(game => game.Id == link.Juego) : null;

    // The other computer has already started: here it is enough to say yes.
    private async Task InviteShared()
    {
        if (shared.Active || shared.Now.NoPreguntar) return;
        var found = await Task.Run(() => Carriers().FirstOrDefault(carrier => SharedRuns.HasGames(SharedRuns.FolderIn(carrier.Root))));
        if (found is null) return;
        try
        {
            const string question = "¿Seguir aquí las partidas de tu otro PC?";
            const string words = "Tu otro PC las está compartiendo. Los juegos aparecerán solos en la biblioteca, con su última partida.";
            var answer = sofa is { } page ? await page.Choose(question, words, [new("Sí"), new("No")])
                : Dialog.Yes(this, "Seguir en otro PC", question, words, no: "_No") ? 0 : 1;
            // Closed without an answer: it is asked again another day.
            if (answer < 0) return;
            if (answer == 0)
            {
                shared.Start(found.Root);
                ShowStatus("Hecho. Los juegos irán apareciendo en la biblioteca.");
            }
            else shared.DoNotAsk();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ShowStatus($"No se ha podido activar. {error.Message}", true);
        }
    }

    // Back: it was here, and its file was missing.
    private sealed record Arrival(string Id, GameEntry Game, bool New, bool Back = false);
    private sealed record Brought(GameEntry Game, SharedRuns.Sent From);

    // Now and then: new games, new saves and those that were waiting to be sent.
    private async Task CheckShared()
    {
        if (!shared.Active || launching || !sharedWork.IsCompleted || activeRandomization is not null) return;
        // Taken out of the library: it is no longer shared here.
        foreach (var (id, link) in shared.Now.Juegos)
            if (state.Games.All(game => game.Id != link.Juego)) Try(() => shared.Leave(id));
        var games = state.Games.ToList();
        var emulators = PlatformCatalog.All.ToDictionary(platform => platform.Id, platform => EmulatorOf(platform.Id));
        var playing = sharedPlaying.Keys.ToHashSet();
        // A page of the run may be writing its notes.
        var free = Workspace.IsVisible || sofa is not null;
        using var cancellation = sharedCancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        var arrivals = new List<Arrival>();
        var brought = new List<Brought>();
        var seen = new Dictionary<string, (Guid Game, SharedRuns.Check Check)>();
        SharedRuns.Courier? courier = null;
        string? problem = null;
        var work = sharedWork = Task.Run(() =>
        {
            try
            {
                var carriers = Carriers(closedToo: true);
                courier = shared.CourierOf(carriers);
                foreach (var game in shared.NotHere())
                    if (shared.Receive(game, games, token) is { } entry) arrivals.Add(new(game.Id, entry, games.All(known => known.Id != entry.Id)));
                foreach (var (id, link) in shared.Now.Juegos)
                {
                    token.ThrowIfCancellationRequested();
                    if ((games.FirstOrDefault(game => game.Id == link.Juego) ?? arrivals.FirstOrDefault(arrival => arrival.Id == id)?.Game) is not { } game) continue;
                    var emulator = emulators.GetValueOrDefault(game.PlatformId);
                    if (playing.Contains(id))
                    {
                        // The emulator may be writing it: the next time.
                        try { seen[id] = (game.Id, new(SharedRuns.Situation.Same, [], shared.StampOf(id, game, emulator))); }
                        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                        continue;
                    }
                    if (free && !File.Exists(game.FilePath) && !PokemonSaves.EmulatorOpen(PlatformCatalog.Get(game.PlatformId)) && shared.Recover(id, game, emulator, token) is { } found)
                    {
                        arrivals.Add(new(id, found, New: false, Back: true));
                        game = found;
                    }
                    if (shared.Look(id, game, emulator) is not { } check) continue;
                    if (check.Situation == SharedRuns.Situation.ToBring && free && !PokemonSaves.EmulatorOpen(PlatformCatalog.Get(game.PlatformId)))
                    {
                        shared.Bring(id, game, emulator, check, check.News[0]);
                        brought.Add(new(game, check.News[0]));
                        check = new(SharedRuns.Situation.Same, [], shared.StampOf(check.News[0]));
                    }
                    if (check.Situation == SharedRuns.Situation.Same && courier is { Running: true }) check = check with { Reached = shared.ReachedBy(id, carriers) };
                    seen[id] = (game.Id, check);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
            {
                problem = error.Message;
            }
        });
        await work;
        sharedCancellation = null;

        if (arrivals.Count > 0)
        {
            var next = arrivals.Aggregate(state, (library, arrival) => library with
            {
                Games = arrival.New ? [.. library.Games, arrival.Game]
                    : arrival.Back ? library.Games.Select(game => game.Id == arrival.Game.Id ? game with { FilePath = arrival.Game.FilePath } : game).ToArray()
                    // Only how it was randomized: the rest may have changed meanwhile.
                    : library.Games.Select(game => game.Id != arrival.Game.Id ? game : game with { ExportShowdown = arrival.Game.ExportShowdown, NuzlockeAssist = arrival.Game.NuzlockeAssist,
                        NuzlockeDuplicates = arrival.Game.NuzlockeDuplicates, SaveReminder = arrival.Game.SaveReminder, BothBikes = arrival.Game.BothBikes }).ToArray(),
            });
            if (Persist(next)) ShowStatus(arrivals.All(arrival => arrival.Back) ? arrivals.Count == 1 ? $"«{GameRow.Title(arrivals[0].Game)}» vuelve a estar en su sitio, con su partida." : $"{arrivals.Count} juegos compartidos vuelven a estar en su sitio, con sus partidas."
                : arrivals.Count == 1 ? $"«{GameRow.Title(arrivals[0].Game)}» ya está aquí: puedes seguir la partida de tu otro PC." : $"{arrivals.Count} juegos de tu otro PC ya están aquí.");
        }
        foreach (var (game, from) in brought) Remember(game, from);
        if (brought.Count > 0) ShowStatus($"Partida de «{GameRow.Title(brought[^1].Game)}» al día: la última es de {brought[^1].From.Nombre}, {When(brought[^1].From.Guardado)}.");
        if (arrivals.Count + brought.Count > 0)
        {
            RefreshGames();
            sofa?.Forget();
            sofa?.Refresh();
            if (atHome) RefreshHome();
            else UpdateDetails();
            foreach (var group in arrivals.Where(arrival => arrival.New).GroupBy(arrival => arrival.Game.PlatformId))
                _ = FindCovers(PlatformCatalog.Get(group.Key), group.Select(arrival => arrival.Game).ToList(), reportStatus: false);
        }

        sharedNow.Clear();
        foreach (var (_, (game, check)) in seen) sharedNow[game] = check;
        foreach (var id in waiting.Keys.Where(id => !seen.TryGetValue(id, out var now) || now.Check.Situation != SharedRuns.Situation.ToSend).ToList()) waiting.Remove(id);
        foreach (var (id, now) in seen)
            if (now.Check.Situation == SharedRuns.Situation.ToSend)
            {
                waiting.TryAdd(id, DateTime.UtcNow);
                if (DateTime.UtcNow - waiting[id] >= Still && !launching) SendShared(id);
            }
        // Once is enough.
        if (problem is not null && !sharedWarned) ShowStatus($"No se han podido poner al día las partidas compartidas. {problem} Lo intentaré de nuevo.", true);
        sharedWarned = problem is not null;
        timesClosed = courier is { Running: false } ? timesClosed + 1 : 0;
        courierClosed = timesClosed > 1 ? courier : null;
        if (timesClosed == 2) ShowStatus($"{courier!.Name} está cerrado: la partida no viaja entre tus PC, y la de aquí puede no ser la última.", true);
        TellDelivered();
        ShowShared();
    }

    // After playing: whether this computer can be turned off.
    private void TellDelivered()
    {
        void Tell(GameEntry game, Syncthing.Reach reach, string text, bool important = false)
        {
            ShowStatus(text, important);
            delivered = (game.Id, reach, text);
        }
        if (delivered is { } told && (!sharedNow.TryGetValue(told.Game, out var after) || after.Reached?.Reach != told.Reach))
        {
            if (StatusText.Text == told.Text) ShowStatus(null);
            delivered = null;
        }
        foreach (var (id, waits) in delivering.ToList())
        {
            if (!sharedNow.TryGetValue(id, out var now) || state.Games.FirstOrDefault(game => game.Id == id) is not { } game || now.Situation == SharedRuns.Situation.ToSend) continue;
            if (now.Reached is not { } reached)
            {
                // Nobody can tell: it was not a new save, or it is not Syncthing who carries it.
                if (courierClosed is null && timesClosed == 0) delivering.Remove(id);
                continue;
            }
            if (reached.Reach == Syncthing.Reach.Received)
            {
                Tell(game, reached.Reach, $"{reached.Where} ya tiene la partida de «{GameRow.Title(game)}». Puedes apagar este PC.");
                delivering.Remove(id);
            }
            else if (reached.Reach == Syncthing.Reach.Away && waits)
            {
                Tell(game, reached.Reach, $"{reached.Where} no está conectado: la partida de «{GameRow.Title(game)}» le llegará cuando los dos PC estén encendidos a la vez.", true);
                delivering[id] = false;
            }
        }
    }

    private void Try(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { System.Diagnostics.Trace.TraceWarning(error.Message); }
    }

    // The hours of the other computer count, and the game goes to the front as if it had been played here.
    private void Remember(GameEntry game, SharedRuns.Sent from)
    {
        var known = playTime.Sessions.Where(session => session.Juego == game.Id).GroupBy(session => session.Inicio).ToDictionary(session => session.Key, session => session.Max(one => one.Segundos));
        foreach (var session in from.Sesiones.Where(session => known.GetValueOrDefault(session.Inicio) < session.Segundos))
            playTime.Record(new(game.Id, GameRow.Title(game), PlatformCatalog.Get(game.PlatformId).Name, session.Inicio, session.Segundos));
        var last = from.Sesiones.Select(session => session.Inicio).Append(from.Guardado).Max();
        if (last <= DateTime.Now && state.Games.FirstOrDefault(entry => entry.Id == game.Id) is { } now && (now.LastPlayed ?? default) < last) Persist(state.PlayGame(game.Id, last));
    }

    private void SendShared(string id)
    {
        if (EntryOf(id) is not { } game || !sharedWork.IsCompleted) return;
        var emulator = EmulatorOf(game.PlatformId);
        sharedWork = Task.Run(() => Try(() =>
        {
            if (!shared.Send(id, game, emulator, playTime.Sessions)) return;
            var stamp = shared.StampOf(id, game, emulator);
            Dispatcher.BeginInvoke(() =>
            {
                waiting.Remove(id);
                sharedNow[game.Id] = new(SharedRuns.Situation.Same, [], stamp);
                ShowShared();
            });
        }));
    }

    private async Task<bool> Ask(string words) => sofa is { } page ? await page.Choose("Seguir en otro PC", words, [new("Sí"), new("No")], 1) == 0
        : Dialog.Yes(this, "Seguir en otro PC", words, no: "_No", careful: true);

    // Which of the two runs goes on. Null when neither.
    private async Task<SharedRuns.Sent?> ChooseRun(GameEntry game, SharedRuns.Sent mine, IReadOnlyList<SharedRuns.Sent> others)
    {
        if (sofa is not { } page)
        {
            var choice = new ChooseRunWindow(GameRow.Title(game), mine, others, PokemonGames.IsArceus(game.FilePath)) { Owner = this };
            return choice.ShowDialog() == true ? choice.Chosen : null;
        }
        var runs = others.Prepend(mine).ToList();
        var newest = runs.Max(run => run.Guardado);
        var options = runs.Select(run => new SofaMenu.Option("Seguir con la de " + (ReferenceEquals(run, mine) ? "este PC" : run.Nombre), string.Join("  ·  ", new[]
        {
            $"Guardada {When(run.Guardado)}" + (run.Guardado == newest ? ", la más reciente" : ""), run.Equipado.Count == 0 ? "" : $"{run.Medallas} {ArceusStory.Marks(run.Medallas, PokemonGames.IsArceus(game.FilePath))}",
            run.Segundos >= 60 ? AzaharRun.Duration(run.Segundos) : "", string.Join(", ", run.Equipado.Select(member => $"{member.Nombre} {member.Nivel}")),
        }.Where(part => part.Length > 0)))).Append(new("Ahora no")).ToList();
        var chosen = await page.Choose("¿Con cuál sigues?", $"Has jugado a «{GameRow.Title(game)}» en los dos PC sin que se pusieran al día entre medias. La que elijas seguirá en ambos; la otra se guarda por si acaso.", options);
        return chosen >= 0 && chosen < runs.Count ? runs[chosen] : null;
    }

    // Before opening a game: true when it can be opened, with the last save of the two computers in its place.
    private async Task<bool> PrepareShared(GameEntry game, Platform platform, string? emulator)
    {
        sharedCancellation?.Cancel();
        await sharedWork;
        if (!shared.Active || shared.IdOf(game.Id) is not { } id) return true;
        if (!shared.Reachable) return await Ask($"No encuentro la carpeta compartida ({shared.Now.Carpeta}), así que no sé si en tu otro PC hay una partida más nueva.\n\n¿Jugar con la de este PC?");
        // Already open from here.
        if (sharedPlaying.ContainsKey(id)) return true;
        try
        {
            if (await Task.Run(() => shared.PlayingElsewhere(id, DateTime.Now)) is { } other &&
                !await Ask($"Este juego está abierto en {other}.\n\nGuarda allí la partida y cierra el emulador, y aquí tendrás la última en unos segundos.\n\n¿Abrirlo aquí de todas formas? Podrías acabar con dos partidas distintas.")) return false;
            var check = await Task.Run(() => shared.Look(id, game, emulator));
            for (var second = 0; check?.Situation == SharedRuns.Situation.Arriving && second < 25; second++)
            {
                ShowStatus("Está llegando la última partida de tu otro PC…");
                await Task.Delay(1000);
                check = await Task.Run(() => shared.Look(id, game, emulator));
            }
            switch (check?.Situation)
            {
                case SharedRuns.Situation.Arriving:
                    return await Ask("La última partida de tu otro PC todavía no ha terminado de llegar.\n\n¿Jugar con la de este PC? Podrías acabar con dos partidas distintas.");
                case SharedRuns.Situation.ToSend:
                    await Task.Run(() => shared.Send(id, game, emulator, playTime.Sessions));
                    return true;
                case SharedRuns.Situation.ToBring or SharedRuns.Situation.Conflict when PokemonSaves.EmulatorOpen(platform):
                    ShowStatus($"Hay una partida más nueva de tu otro PC. Cierra {platform.Engine} y pulsa Jugar otra vez.", true);
                    return false;
                case SharedRuns.Situation.ToBring:
                    await Task.Run(() => shared.Bring(id, game, emulator, check, check.News[0]));
                    Remember(game, check.News[0]);
                    return true;
                case SharedRuns.Situation.Conflict:
                    var mine = await Task.Run(() => shared.Mine(game, emulator));
                    if (await ChooseRun(game, mine, check.News) is not { } chosen)
                    {
                        ShowStatus("No se ha abierto el juego ni se ha cambiado ninguna partida.");
                        return false;
                    }
                    await Task.Run(() =>
                    {
                        if (ReferenceEquals(chosen, mine)) shared.KeepMine(id, game, check);
                        else shared.Bring(id, game, emulator, check, chosen);
                        shared.Send(id, game, emulator, playTime.Sessions);
                    });
                    if (!ReferenceEquals(chosen, mine)) Remember(game, chosen);
                    return true;
                default:
                    return true;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            return await Ask($"No se ha podido poner al día la partida. {error.Message}\n\n¿Jugar con la de este PC?");
        }
    }

    private void WatchShared(int processId, GameEntry game, string? emulator)
    {
        if (!shared.Active || shared.IdOf(game.Id) is not { } id || sharedPlaying.ContainsKey(id)) return;
        var status = new Progress<string>(message => ShowStatus(message));
        var work = Task.Run(() => shared.WatchAsync(processId, id, game, emulator, () => playTime.Sessions, status, showdownCancellation.Token));
        sharedPlaying[id] = work;
        _ = Forget();

        async Task Forget()
        {
            await work;
            sharedPlaying.Remove(id);
            if (shared.IdOf(game.Id) is not null) delivering[game.Id] = true;
            await CheckShared();
        }
    }

    // The line under the name of the game, and its button.
    private void ShowShared()
    {
        var row = Selected;
        var can = row is { Exists: true } && SharedRuns.Supports(row.Entry);
        var on = can && shared.Active && shared.IdOf(row!.Entry.Id) is not null;
        DetailsShared.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        CourierButton.Visibility = on && courierClosed?.Program is not null ? Visibility.Visible : Visibility.Collapsed;
        if (!on) return;
        DetailsShared.Inlines.Clear();
        var how = new Run($"⇄ En tus dos PC · {HowShared(row!.Entry)}");
        how.SetResourceReference(TextElement.ForegroundProperty, courierClosed is null ? "TextBrush" : "WarningBrush");
        DetailsShared.Inlines.Add(how);
        if (SavedText(row.Entry) is { Length: > 0 } saved)
        {
            DetailsShared.Inlines.Add(new LineBreak());
            DetailsShared.Inlines.Add(new Run(saved) { FontWeight = FontWeights.SemiBold });
        }
        CourierButton.Content = $"Abrir {courierClosed?.Name}";
    }

    private string HowShared(GameEntry game) => !shared.Reachable ? "no encuentro la carpeta compartida" : courierClosed is { } closed ? $"{closed.Name} está cerrado"
        : shared.IdOf(game.Id) is { } id && sharedPlaying.ContainsKey(id) ? "enviando cada guardado"
        : sharedNow.TryGetValue(game.Id, out var now) ? now.Situation switch
        {
            SharedRuns.Situation.ToSend => "enviando la partida…", SharedRuns.Situation.ToBring => "hay una más nueva, la traigo al jugar", SharedRuns.Situation.Arriving => "llegando la última partida…",
            SharedRuns.Situation.Conflict => "hay dos partidas distintas: eliges al jugar",
            _ => now.Reached switch
            {
                { Reach: Syncthing.Reach.Received } there => $"{there.Where} ya la tiene, puedes apagar este PC", { Reach: Syncthing.Reach.OnItsWay } there => $"va de camino a {there.Where}, no apagues este PC todavía",
                { Reach: Syncthing.Reach.Away } there => $"{there.Where} no está conectado: aún no tiene esta partida", _ => "al día",
            },
        } : "comprobando…";

    // The day and the hour of the save that is here, and of the newer one when there is: to tell at a glance whether it is the right one. Empty while it is not known.
    private string SavedText(GameEntry game)
    {
        if (!sharedNow.TryGetValue(game.Id, out var now)) return "";
        var mine = now.Mine is { } stamp ? $"Guardada {Moment(stamp.Saved)}{(stamp.Here ? " · este PC" : stamp.Where is { } where ? $" · {where}" : "")}" : "Aquí aún no hay partida";
        return now.News.Count > 0 ? $"{mine}\nLa otra: {Moment(now.News[0].Guardado)} · {now.News[0].Nombre}" : mine;
    }

    private async void OpenCourier(object sender, RoutedEventArgs e) => await OpenCourier();

    // What went wrong, or null.
    private async Task<string?> OpenCourier()
    {
        if (courierClosed is not { } closed) return null;
        try
        {
            await Task.Run(() => SharedRuns.Open(closed));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            var problem = $"No se ha podido abrir {closed.Name}. {error.Message}";
            ShowStatus(problem, true);
            return problem;
        }
        (courierClosed, timesClosed) = (null, 0);
        ShowStatus($"{closed.Name} está abierto. La última partida puede tardar un poco en llegar: mira aquí su fecha antes de jugar.");
        ShowShared();
        return null;
    }

    private async void ToggleShared(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } row) return;
        if (!shared.Active || !shared.Reachable || shared.IdOf(row.Entry.Id) is not null) OpenShared(row.Entry);
        else await ShareGame(row.Entry, null);
    }

    // Null when all went well; otherwise, what happened.
    private async Task<string?> ShareGame(GameEntry game, IProgress<double>? progress)
    {
        sharedCancellation?.Cancel();
        await sharedWork;
        ShowStatus($"Preparando «{GameRow.Title(game)}» para tu otro PC…");
        var emulator = EmulatorOf(game.PlatformId);
        string? problem = null;
        using var cancellation = sharedCancellation = new CancellationTokenSource();
        var work = sharedWork = Task.Run(() =>
        {
            try
            {
                var id = shared.Share(game, Carriers(), progress, cancellation.Token);
                if (shared.Look(id, game, emulator) is { Situation: SharedRuns.Situation.ToSend }) shared.Send(id, game, emulator, playTime.Sessions);
            }
            catch (OperationCanceledException)
            {
                problem = "Se ha interrumpido.";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                problem = error.Message;
            }
        });
        await work;
        sharedCancellation = null;
        ShowStatus(problem is null ? $"«{GameRow.Title(game)}» ya va hacia tu otro PC. Allí aparecerá solo en Launcher DIY." : $"No se ha podido compartir. {problem}", problem is not null);
        await CheckShared();
        return problem;
    }

    private void OpenShared(GameEntry? first = null)
    {
        var games = state.Games.Where(game => File.Exists(game.FilePath) && SharedRuns.Supports(game)).OrderByDescending(game => game.Id == first?.Id)
            .ThenByDescending(game => shared.IdOf(game.Id) is not null).ThenByDescending(game => game.LastPlayed ?? default).ToList();
        new SharedWindow(shared, Carriers(), games, first, ShareGame, SavedText, () => courierClosed, OpenCourier) { Owner = this }.ShowDialog();
        ShowShared();
        _ = CheckShared();
    }

    // The date always, also today: it is compared with that of the other computer.
    private static string Moment(DateTime saved) => ((DateTime.Today - saved.Date).Days switch { 0 => "hoy ", 1 => "ayer ", _ => "el " })
        + saved.ToString(saved.Year == DateTime.Today.Year ? "d MMM, HH:mm" : "d MMM yyyy, HH:mm", Pieces.Spanish);

    internal static string When(DateTime saved) => (DateTime.Today - saved.Date).Days switch
    {
        0 => $"hoy a las {saved:HH:mm}", 1 => $"ayer a las {saved:HH:mm}", _ => saved.ToString("d 'de' MMMM, HH:mm", Pieces.Spanish),
    };
}
