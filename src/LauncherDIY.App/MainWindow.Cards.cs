using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// What is won by playing: the packs of cards and the capsules, and what the player wears of them over the whole app.
public partial class MainWindow
{
    private readonly CardAlbum cards = new(Path.Combine(DataRoot, CardAlbum.FileName));
    private readonly SemaphoreSlim cardGate = new(1, 1);

    private void StartCards()
    {
        // With a library that can only be read, nothing is won nor spent.
        if (initialLoad.IsReadOnly) CardsPlace.Visibility = Visibility.Collapsed;
        Worn.Changed += Dress;
        Closed += (_, _) => Worn.Changed -= Dress;
        // Hidden or in the background, nothing moves.
        Workspace.IsVisibleChanged += (_, _) => MoveBackdrop();
        Deactivated += (_, _) => MoveBackdrop();
        Activated += (_, _) => MoveBackdrop();
        PreviewMouseLeftButtonDown += (_, e) => { if (Worn.Of(AspectKind.Toque) is { } look) Touches.Add(look, e.GetPosition(Touches)); };
        ((Grid)Workspace.Parent).Children.Add(toast);
        toast.Pressed += () => { if (sofa is null) OpenAchievements(HidePage); };
        TellCards();
        if (!initialLoad.IsReadOnly) Loaded += async (_, _) => await CountCards(loud: initialLoad.Warning is null);
    }

    private int waitingCards;

    // How many packs and tokens wait, and what is worn.
    private void TellCards()
    {
        try
        {
            var now = cards.Now;
            var done = CardMissions.Of(now, playTime.Sessions).Count(errand => errand.Ready);
            var waiting = now.Sobres + now.Dorados + now.Fichas + now.FichasPlata + now.FichasOro + done;
            if (IsLoaded && waiting > waitingCards) Motion.Pop(CardsBadge);
            waitingCards = waiting;
            CardsBadge.Visibility = waiting > 0 ? Visibility.Visible : Visibility.Collapsed;
            CardsCount.Text = waiting > 99 ? "99+" : waiting.ToString(Pieces.Spanish);
            CardsButton.ToolTip = $"Cromos y cápsulas: lo que ganas jugando.{(waiting > done ? $" Te esperan {Won(now.Sobres, now.Fichas, now.FichasPlata, now.FichasOro, now.Dorados)}." : "")}{(done > 0 ? $" Y {(done == 1 ? "un encargo" : $"{done} encargos")} por cobrar." : "")}";
            Worn.Set(now);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The page tells it when it is opened.
            System.Diagnostics.Trace.TraceWarning(error.Message);
            CardsBadge.Visibility = Visibility.Collapsed;
        }
    }

    private IReadOnlyList<string> WonAspects()
    {
        try { return cards.Now.Aspectos; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning(error.Message);
            return [];
        }
    }

    // Something of the capsules on one game. Null: the same as the rest.
    private void WearOn(GameRow row, AspectKind kind, string? id)
    {
        try { cards.Wear(row.Entry.Id, kind, id); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ShowStatus($"No se pudo guardar. {error.Message}", true);
            return;
        }
        // With the start of the consoles turned off, it would never be seen.
        if (kind == AspectKind.Arranque && id is { Length: > 0 } && !ConsoleIntro.Enabled) ConsoleIntro.Turn(true);
        TellCards();
        Sounds.Play(Sounds.Kind.Choose);
    }

    private static string Won(int packs, int tokens, int silver, int gold, int golden = 0)
    {
        static string Many(int count, string one, string many) => count == 0 ? "" : count == 1 ? $"1 {one}" : $"{count} {many}";
        return Listed([Many(packs, "sobre", "sobres"), Many(golden, "sobre dorado", "sobres dorados"), Many(tokens, "ficha", "fichas"), Many(silver, "ficha de plata", "fichas de plata"), Many(gold, "ficha de oro", "fichas de oro")]);
    }

    private static string Listed(IEnumerable<string> parts)
    {
        var all = parts.Where(part => part.Length > 0).ToList();
        return all.Count < 2 ? string.Concat(all) : string.Join(", ", all.Take(all.Count - 1)) + " y " + all[^1];
    }

    // Counts what was won since the last time. Seen: runs just read from the saves.
    private async Task CountCards(bool loud, IReadOnlyList<PersonalDex.Run>? seen = null, string? before = null)
    {
        if (initialLoad.IsReadOnly) return;
        await cardGate.WaitAsync();
        try
        {
            var reward = await Task.Run(() => cards.Count(PersonalDex.Together(dex.Note(seen ?? []), hall.Entries), playTime.Sessions.Sum(session => session.Segundos), hall.Entries));
            await ReviewPrizes();
            TellCards();
            if (reward is { Packs: 0, Tokens: 0, Silver: 0, Gold: 0, Champions: 0, Fallen: 0 }) return;
            (PageHost.Content as CardsPage)?.Refresh();
            if (!loud) return;
            var why = Listed(new[] { reward.Leagues == 0 ? "" : reward.Leagues == 1 ? "una Liga" : $"{reward.Leagues} Ligas", reward.Badges == 0 ? "" : reward.Badges == 1 ? "una medalla" : $"{reward.Badges} medallas",
                reward.Hours == 0 ? "" : reward.Hours == 1 ? "una hora de juego" : $"{reward.Hours} horas de juego" });
            var words = reward is { Packs: 0, Tokens: 0, Silver: 0, Gold: 0 } ? "" : $"Has ganado {Won(reward.Packs, reward.Tokens, reward.Silver, reward.Gold)}" + (reward.First ? " para empezar tu álbum de cromos" : why.Length == 0 ? " por lo que ya habías jugado" : $" por {why}") + ". Están en «Cromos y cápsulas».";
            // Those of its runs.
            var own = new[] { reward.Champions == 0 ? "" : $"{reward.Champions} de tu equipo campeón", reward.Fallen == 0 ? "" : reward.Fallen == 1 ? "uno en recuerdo de tu caído" : $"{reward.Fallen} en recuerdo de tus caídos" }.Where(part => part.Length > 0).ToList();
            if (own.Count > 0) words = $"{words} Tienes cromos nuevos de tus partidas: {string.Join(" y ", own)}.".TrimStart();
            // What was just said about the game stays with it.
            ShowStatus(before is { Length: > 0 } ? $"{before} {words}" : words);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning(error.Message);
        }
        finally
        {
            cardGate.Release();
        }
    }

    // The achievements that are done, and the week of the errands. The gate of the cards must be held.
    private async Task ReviewPrizes()
    {
        var sessions = playTime.Sessions;
        var news = await Task.Run(() =>
        {
            var entries = hall.Entries;
            return cards.Review(PersonalDex.Together(dex.Note([], false), entries), sessions, entries, DateTime.Now);
        });
        if (news.Won.Count == 0) return;
        toast.Show(news.Won);
        (PageHost.Content as CardsPage)?.Recount();
        QueueProfile();
    }

    private readonly AchievementToast toast = new();

    // Something changed in the page of the cards: it may have been the last one that an achievement needed.
    private async void LookAtPrizes()
    {
        if (initialLoad.IsReadOnly) return;
        await cardGate.WaitAsync();
        try
        {
            await ReviewPrizes();
            TellCards();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { System.Diagnostics.Trace.TraceWarning(error.Message); }
        finally { cardGate.Release(); }
    }

    private void OpenAchievements(Action back)
    {
        var games = PokemonOfLibrary();
        var page = new AchievementsPage(async () =>
        {
            var seen = await Task.Run(() => ReadDex(games));
            await CountCards(loud: false, seen);
            var sessions = playTime.Sessions;
            return await Task.Run(() =>
            {
                var entries = hall.Entries;
                return Achievements.Of(new(cards.Now, PersonalDex.Together(dex.Note([], false), entries), entries, sessions));
            });
        });
        page.BackRequested += back;
        ShowPage(page, PageColor);
    }

    private void OpenCards(object sender, RoutedEventArgs e) => OpenCards(HidePage);

    // One of the showcase, in the hand.
    private void ViewCard(CardAlbum.Shown card)
    {
        var viewer = new CardViewer(cards, card);
        viewer.Closed += HidePage;
        ShowPage(viewer, Color.FromRgb(0x33, 0x2C, 0x66));
        Sounds.Play(Sounds.Kind.Flip);
    }

    private async void OpenCards(Action back, int tab = 0)
    {
        // The packs of the last games played, one of each.
        var played = EveryGame().Where(row => row is { Game: not null, Entry.LastPlayed: not null }).OrderByDescending(row => row.Entry.LastPlayed).Select(row => row.Game!.Title).Distinct().Take(6).ToList();
        var page = new CardsPage(cards, played, () => playTime.Sessions, tab);
        page.BackRequested += back;
        page.Changed += () => { TellCards(); QueueProfile(); LookAtPrizes(); };
        page.ThemeRequested += id =>
        {
            ChooseTheme(id);
            // The consoles, painted again behind, had put their own.
            WindowAppearance.ApplyCaption(this, PageColor);
        };
        ShowPage(page, PageColor);
        // The badges of the runs that were never noted, as those of before the cards.
        var games = PokemonOfLibrary();
        var seen = await Task.Run(() => ReadDex(games));
        await CountCards(loud: false, seen);
    }

    private void Dress()
    {
        Backdrop.Look = Worn.Of(AspectKind.Fondo);
        MoveBackdrop();
        var trio = Worn.Of(AspectKind.Pegatinas) is { } id ? Worn.Trio(id) : null;
        foreach (var (image, i, own) in new[] { (PreviousSticker, 0, nameof(PlatformView.FirstSticker)), (NextSticker, 1, nameof(PlatformView.SecondSticker)), (SidebarSticker, 2, nameof(PlatformView.ThirdSticker)) })
        {
            if (trio is not null) image.Source = EvolutionPage.Sprite(trio[i]);
            else image.SetBinding(Image.SourceProperty, new Binding(own));
        }
        TiltStickers();
    }

    // Pixels look wrong when tilted.
    private void TiltStickers()
    {
        if (Platforms.SelectedItem is not PlatformView view) return;
        (FirstTilt.Angle, SecondTilt.Angle, ThirdTilt.Angle) = view.PixelStickers || Worn.Of(AspectKind.Pegatinas) is not null ? (0, 0, 0) : (13, -14, 10);
    }

    private void MoveBackdrop() => Backdrop.Live = Workspace.IsVisible && IsActive && finale is null && sofa is null && gamesOpen == 0;
}
