using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// The packs of cards, the album, the cards of the runs and the machine of the capsules. All of it is won by playing.
internal sealed class CardsPage : UserControl
{
    private const double SideWidth = 268;
    private const int AtOnce = 10;
    private static readonly IReadOnlyList<(string Region, int First, int Last)> Groups = [("Todas", 1, PersonalDex.LastOfAll), .. PersonalDex.Regions];

    public const int AlbumTab = 1, RunsTab = 2, CapsulesTab = 3, CombatsTab = 4;

    private readonly CardAlbum album;
    // Of the last games of Pokémon that were played: each one has its pack.
    private readonly IReadOnlyList<string> games;
    // What was played, for the errands.
    private readonly Func<IReadOnlyList<PlayTime.Session>> sessions;
    private readonly CombatsView combats;
    private readonly Task gamesReady;
    private readonly DockPanel page;
    private readonly Grid all = new();
    private readonly StackPanel body = new() { Margin = new Thickness(0, 0, 10, 10) };
    private readonly Border side = new() { Width = SideWidth, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
    private readonly WrapPanel purse = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly List<Button> tabs = [];
    private readonly StackPanel content = new();
    private readonly CardsPanel cells = new() { MinimumCard = 104, MaximumCard = 132, Margin = new Thickness(0, 4, 0, 0) };
    // Of the album: everything, only what is had or only what is missing.
    private readonly List<Button> filters = [];
    private int filter;
    private readonly List<Button> chips = [];
    private readonly Dictionary<int, Button> shown = [];
    private Button? first;
    private CardFace? picture;
    private CardAlbum.State now = new();
    private int tab, region, filling, chosen;
    private bool busy;
    private PackTheme theme = PackThemes.Classic;
    // The kind of the packs that are shown to choose from.
    private PackKind kind;
    private bool themed;
    // Which of the explanations under the packs is open; none to begin with.
    private static int told = -1;
    private string machine = CardAlbum.Machines[0].Id;
    private TokenKind token;
    // The prizes that are shown.
    private AspectKind shelf;

    public CardsPage(CardAlbum album, IReadOnlyList<string> games, Func<IReadOnlyList<PlayTime.Session>> sessions, int start = 0)
    {
        (this.album, this.games, this.sessions) = (album, games, sessions);
        combats = new CombatsView(album, Try);
        combats.Fight += Fight;
        // The first time it takes a moment to know what each game has.
        gamesReady = Task.Run(() => { foreach (var game in games) PackThemes.OfGame(game); });
        AutomationProperties.SetName(this, "Cromos y cápsulas");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        (page, var back) = Pieces.Page("Cromos y cápsulas", Color.FromRgb(0x4A, 0x36, 0x9E), body, purse);
        DockPanel.SetDock(side, Dock.Right);
        page.Children.Insert(1, side);
        all.Children.Add(page);
        Content = all;
        back.Click += (_, _) => BackRequested?.Invoke();
        var row = new WrapPanel { Margin = new Thickness(4, 0, 0, 6) };
        foreach (var words in new[] { "_Sobres", "_Álbum", "Tus _partidas", "_Cápsulas", "C_ombates" })
        {
            var at = tabs.Count;
            var button = new Button { Content = words, Padding = new Thickness(18, 8, 18, 9), Margin = new Thickness(0, 0, 7, 0), FontWeight = FontWeights.SemiBold };
            button.Click += (_, _) => { Sounds.Play(Sounds.Kind.Choose); Show(at); };
            tabs.Add(button);
            row.Children.Add(button);
        }
        body.Children.Add(row);
        body.Children.Add(content);
        foreach (var words in new[] { "Todos", "Solo los que tengo", "Solo los que me faltan" })
        {
            var at = filters.Count;
            filters.Add(Chip(words, at == 0, () =>
            {
                filter = at;
                for (var i = 0; i < filters.Count; i++) Light(filters[i], i == filter);
                FillCells();
            }));
        }
        SizeChanged += (_, e) =>
        {
            purse.MaxWidth = Math.Max(170, e.NewSize.Width - 390);
            side.Width = e.NewSize.Width < 860 ? 200 : SideWidth;
            FitChosen();
        };
        Loaded += (_, _) =>
        {
            if (content.Children.Count > 0) return;
            back.Focus();
            Try(() => { now = album.Now; machine = CardAlbum.MachineOf(now.Maquina).Id; Show(start); });
            Remembered();
        };
    }

    // The pack chosen the last time.
    private async void Remembered()
    {
        if (now.Sobre is not { } id || id == PackThemes.Classic.Id) return;
        try { theme = await Task.Run(() => PackThemes.Of(id)); }
        catch (Exception error) when (error is IOException or InvalidOperationException or ArgumentException) { System.Diagnostics.Trace.TraceWarning(error.Message); }
        if (!themed) (themed, kind) = (true, theme.Kind);
        if (IsLoaded && tab == 0 && !busy && all.Children.Count == 1) Show(0);
    }

    public event Action? BackRequested;

    // The colours of the app, that belong to the window.
    public event Action<string>? ThemeRequested;

    // Something was won or spent, or changed place.
    public event Action? Changed;

    // More was won while it was open. What is being opened is not disturbed.
    public void Refresh()
    {
        if (busy || content.Children.Count == 0 || all.Children.Count > 1) return;
        Try(() => { now = album.Now; if (tab is 1 or CombatsTab) Tell(); else Show(tab); });
    }

    // Only what there is to spend: an achievement has just paid.
    public void Recount() => Try(() => { now = album.Now; Tell(); });

    private bool Try(Action what)
    {
        try
        {
            what();
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            (busy, side.Visibility) = (false, Visibility.Collapsed);
            content.Children.Clear();
            content.Children.Add(Empty(error.Message));
            return false;
        }
    }

    private void Tell()
    {
        purse.Children.Clear();
        foreach (var (count, one, many) in new[] { (now.Sobres, "sobre", "sobres"), (now.Dorados, "sobre dorado", "sobres dorados"), (now.Fichas, "ficha", "fichas"), (now.FichasPlata, "de plata", "de plata"), (now.FichasOro, "de oro", "de oro"), (now.Polvos, "polvo", "polvos") })
        {
            // The rarest, only when there are any.
            if (count == 0 && one is ("sobre dorado" or "de plata" or "de oro")) continue;
            var label = new StackPanel { Orientation = Orientation.Horizontal };
            label.Children.Add(PrizeLook.Icon(one switch { "sobre" => PrizeLook.Kind.Sobre, "sobre dorado" => PrizeLook.Kind.Dorado, "de plata" => PrizeLook.Kind.Plata, "de oro" => PrizeLook.Kind.Oro, "polvo" => PrizeLook.Kind.Polvo, _ => PrizeLook.Kind.Ficha }));
            label.Children.Add(Text($"{count.ToString("N0", Spanish)} {(count == 1 ? one : many)}", 13, "TextBrush", FontWeights.SemiBold));
            var pill = new Border { CornerRadius = new CornerRadius(14), Background = new SolidColorBrush(Color.FromArgb(78,12,12,35)),
                Padding = new Thickness(10,5,10,5), Margin = new Thickness(6,2,0,2), Child = label };
            purse.Children.Add(pill);
        }
    }

    private void Show(int which)
    {
        var change = tab != which;
        tab = which;
        filling++;
        Tell();
        for (var i = 0; i < tabs.Count; i++)
        {
            tabs[i].SetResourceReference(BackgroundProperty, i == tab ? "MintBrush" : "SurfaceBrush");
            tabs[i].SetResourceReference(ForegroundProperty, i == tab ? "AccentTextBrush" : "TextBrush");
            AutomationProperties.SetItemStatus(tabs[i], i == tab ? "Abierta" : "");
        }
        content.Children.Clear();
        side.Visibility = tab == 1 ? Visibility.Visible : Visibility.Collapsed;
        switch (tab)
        {
            case 0: Packs(); break;
            case AlbumTab: Album(); break;
            case RunsTab: Runs(); break;
            case CombatsTab:
                combats.Show(now);
                content.Children.Add(combats);
                break;
            default: Capsules(); break;
        }
        if (!change) return;
        Motion.Unfold(content);
        if (IsLoaded) Motion.Pop(tabs[tab], .92);
    }

    private static Button Primary(string words, bool on, Action press)
    {
        var button = new Button { Content = words, IsEnabled = on, MinHeight = 40, Padding = new Thickness(18, 8, 18, 9), Margin = new Thickness(0, 8, 9, 0), Style = (Style)Application.Current.FindResource("PrimaryButton") };
        button.Click += (_, _) => press();
        return button;
    }

    private static string Times(int count, string one, string many) => $"{count.ToString("N0", Spanish)} {(count == 1 ? one : many)}";

    // ---- The packs

    private static Border Spotlight(FrameworkElement art, FrameworkElement words, Color tone)
    {
        var inner = new DockPanel { Children = { art,words } };
        if (SystemParameters.HighContrast) return Panel(inner);
        var glow = new RadialGradientBrush(Color.FromArgb(106,tone.R,tone.G,tone.B),Color.FromArgb(0,tone.R,tone.G,tone.B))
            { Center = new Point(.10,.48), GradientOrigin = new Point(.10,.48), RadiusX = .42, RadiusY = 1.4 };
        var panel = Panel(new Grid { Children = { new Border { Background = glow, CornerRadius = new CornerRadius(11) }, inner } });
        inner.Margin = panel.Padding;
        panel.Padding = new Thickness(0);
        return panel;
    }

    private void Packs()
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(22, 0, 0, 0) };
        words.Children.Add(Text(now.Sobres == 0 ? "No te quedan sobres" : now.Sobres == 1 ? "Tienes 1 sobre" : $"Tienes {now.Sobres.ToString("N0", Spanish)} sobres", 27, "TextBrush", FontWeights.SemiBold));
        if (theme.Kind != PackKind.Clasico) words.Children.Add(Text(theme.Kind switch { PackKind.Region => $"Solo con Pokémon de {theme.Name}", PackKind.Tipo => $"Solo con Pokémon de tipo {theme.Name}", PackKind.Color => $"Solo con Pokémon de color {theme.Name.ToLowerInvariant()}", PackKind.Especial => theme.About, _ => $"Solo con Pokémon que salen en {theme.Name}" }, 15, "MintBrush", FontWeights.SemiBold));
        words.Children.Add(Text("Cinco cromos en cada uno, y el mejor es el último. Los repetidos se vuelven polvos, con los que fabricas en el álbum el que te falte.", 13.5, "MutedBrush", margin: new Thickness(0, 3, 0, 4)));
        var actions = new WrapPanel();
        actions.Children.Add(first = Primary("_Abrir un sobre", now.Sobres > 0, () => Open(1)));
        if (now.Sobres > 1) actions.Children.Add(Primary($"Abrir _{Math.Min(AtOnce, now.Sobres)} de golpe", true, () => Open(AtOnce)));
        if (now.Dorados > 0) actions.Children.Add(Primary(now.Dorados == 1 ? "Abrir el _dorado" : $"Abrir un _dorado ({now.Dorados})", true, () => Open(1, true)));
        words.Children.Add(actions);
        var left = CardAlbum.Patience - now.SinLegendario;
        words.Children.Add(Text(left <= 1 ? "En el siguiente te toca un legendario seguro." : $"Legendario seguro en {left} sobres, como mucho.", 13, "MintBrush", FontWeights.SemiBold, new Thickness(0, 10, 0, 0)));
        var guarantee = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, MaxWidth = 270, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0,8,0,4) };
        for (int i = 0; i < CardAlbum.Patience; i++)
            guarantee.Children.Add(new Border { Background = i < now.SinLegendario ? (Brush)FindResource("MintBrush") : Glass(0x2B),
                MinWidth = 12, Height = 5, CornerRadius = new CornerRadius(2.5), Margin = new Thickness(0,0,3,0) });
        words.Children.Add(guarantee);
        var wrapper = PackLook.Of(theme);
        var pack = new PackArt(wrapper) { Height = 210, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 4, 0, 4), Opacity = now.Sobres > 0 ? 1 : 0.35 };
        DockPanel.SetDock(pack, Dock.Left);
        Motion.Rise(pack,0,16);
        var spot = Spotlight(pack,words,wrapper.Colors[0]);
        // With the pointer near, the pack asks to be opened.
        if (now.Sobres > 0) spot.MouseEnter += (_, _) => Motion.Wobble(pack);
        content.Children.Add(spot);
        if (Errands() is { } errands) content.Children.Add(errands);
        content.Children.Add(Panel(Themes()));

        content.Children.Add(Panel(More()));
    }

    // The three of the week. Paid: the one that has just been collected.
    private Grid? Errands(string? paid = null)
    {
        var all = CardMissions.Of(now, sessions());
        if (all.Count == 0) return null;
        var box = new StackPanel();
        var left = now.Semana!.Lunes.AddDays(7).DayNumber - DateOnly.FromDateTime(DateTime.Now).DayNumber;
        var head = new DockPanel { Margin = new Thickness(4, 0, 0, 6) };
        var days = Text(left > 1 ? $"Quedan {left} días" : "Último día", 12.5, "MutedBrush");
        days.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(days, Dock.Right);
        head.Children.Add(days);
        head.Children.Add(Text("Encargos de la semana", 16, "TextBrush", FontWeights.SemiBold));
        box.Children.Add(head);
        var row = new CardsPanel { MinimumCard = 225, MaximumCard = 900, MaximumColumns = 3 };
        var sparks = new Sparks();
        var panel = new Grid { Children = { Panel(box), sparks } };
        foreach (var (mission, value, was) in all)
        {
            var medal = new MedalFace(mission.Species, CardFace.ColorOf(was || value >= mission.Goal ? CardRarity.Legendario : CardRarity.Raro), SpeciesPage.TypeColors(CardAlbum.TypeOf(mission.Species)).Color.Color, true) { Width = 54, Height = 54, Margin = new Thickness(0, 0, 11, 0), Opacity = was ? .55 : 1 };
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(Text(mission.Name, 13.5, was ? "MutedBrush" : "TextBrush", FontWeights.SemiBold));
            string Number(double number) => (mission.Hours ? Math.Floor(number * 10) / 10 : Math.Floor(number)).ToString("0.#", Spanish);
            var told = $"{Number(value)} de {Number(mission.Goal)}{(mission.Hours ? " horas" : "")}";
            if (was) words.Children.Add(Text("✓ Cobrado", 12.5, "MintBrush", FontWeights.SemiBold, new Thickness(0, 3, 0, 0)));
            else if (value >= mission.Goal)
            {
                var take = new Button { Content = "_Recoger", HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(14, 4, 14, 5), MinHeight = 0, Margin = new Thickness(0, 5, 0, 0), Style = (Style)Application.Current.FindResource("PrimaryButton") };
                AutomationProperties.SetName(take, $"Recoger {PrizeLook.Words(mission.Prize)} por «{mission.Name}»");
                take.Click += (_, _) => Collect(mission);
                words.Children.Add(new WrapPanel { Children = { take, new Border { Margin = new Thickness(11, 9, 0, 0), Child = PrizeLook.Row(mission.Prize) } } });
            }
            else
            {
                var bar = Track(value, mission.Goal);
                bar.Margin = new Thickness(0, 6, 0, 5);
                words.Children.Add(bar);
                var line = new DockPanel();
                var prize = PrizeLook.Row(mission.Prize, 12);
                DockPanel.SetDock(prize, Dock.Right);
                line.Children.Add(prize);
                line.Children.Add(Text(told, 12, "MutedBrush"));
                words.Children.Add(line);
            }
            DockPanel.SetDock(medal, Dock.Left);
            var place = new DockPanel { Margin = new Thickness(4, 5, 16, 5), Children = { medal, words } };
            AutomationProperties.SetName(place, $"{mission.Name}: {(was ? "cobrado" : told)}");
            row.Children.Add(place);
            if (mission.Id == paid) place.Loaded += (_, _) =>
            {
                Motion.Pop(medal, .4);
                var at = medal.TranslatePoint(new(medal.ActualWidth / 2, medal.ActualHeight / 2), sparks);
                sparks.Burst(at, CardFace.ColorOf(CardRarity.Legendario), 60, 330);
                sparks.Ring(at, CardFace.ColorOf(CardRarity.Legendario), 90);
            };
        }
        box.Children.Add(row);
        return panel;
    }

    private void Collect(CardMissions.Mission mission)
    {
        ProfileBalance? prize = null;
        if (!Try(() => { prize = album.Claim(mission.Id, sessions()); now = album.Now; }) || prize is null) return;
        Sounds.Play(Sounds.Kind.Coin);
        Changed?.Invoke();
        Show(0);
        var at = content.Children.OfType<Grid>().First();
        var place = content.Children.IndexOf(at);
        content.Children.Remove(at);
        content.Children.Insert(place, Errands(mission.Id)!);
        // The button that was pressed is gone.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => (first is { IsEnabled: true } ? first : tabs[0]).Focus());
    }

    // ---- The combats

    private void Fight(CardBattle battle)
    {
        if (busy) return;
        Sounds.Play(Sounds.Kind.Launch);
        var stage = new BattleStage(battle, () =>
        {
            ProfileBalance? prize = null;
            if (!Try(() => { prize = album.Win(battle.Foe, DateOnly.FromDateTime(DateTime.Now)); now = album.Now; })) return null;
            Changed?.Invoke();
            return prize;
        });
        var over = Cover();
        over.Children.Add(stage);
        Motion.Enter(stage, 0, 260);
        stage.Closed += next =>
        {
            Uncover(CombatsTab);
            if (tab != CombatsTab || !content.Children.Contains(combats)) return;
            if (next is not null) combats.Show(now, next);
            combats.FocusFirst();
        };
    }

    // What is left for the next pack, and the rest only when it is asked for.
    private StackPanel More()
    {
        var gone = now.Segundos % 3600;
        var box = new StackPanel();
        var line = new DockPanel { Margin = new Thickness(4, 0, 0, 7) };
        var had = Text($"{now.Cromos.Count.ToString("N0", Spanish)} de {PersonalDex.LastOfAll.ToString("N0", Spanish)} cromos", 13, "MutedBrush");
        DockPanel.SetDock(had, Dock.Right);
        line.Children.Add(had);
        line.Children.Add(Text($"Siguiente sobre en {Times(Math.Max(1, (int)Math.Ceiling((3600 - gone) / 60)), "minuto", "minutos")} de juego", 14, "TextBrush", FontWeights.SemiBold));
        box.Children.Add(line);
        var track = Track(gone, 3600);
        track.Margin = new Thickness(4, 0, 0, 12);
        box.Children.Add(track);
        var row = new WrapPanel { Margin = new Thickness(4, 0, 0, 0) };
        var place = new StackPanel();
        var chips = new List<Button>();
        foreach (var (words, tell) in new (string, Func<UIElement[]>)[] { ("Cómo se ganan", Ways), ("Tu colección", Collection), ("Qué puede salir", Odds) })
        {
            var which = chips.Count;
            // Pressed again, it closes.
            var chip = Chip(words, false, () => { told = told == which ? -1 : which; Tell(); Motion.Unfold(place); if (told >= 0) Dispatcher.BeginInvoke(DispatcherPriority.Background, () => place.BringIntoView()); });
            chip.Tag = tell;
            chips.Add(chip);
            row.Children.Add(chip);
        }
        box.Children.Add(row);
        box.Children.Add(place);
        Tell();
        return box;

        void Tell()
        {
            place.Children.Clear();
            for (var i = 0; i < chips.Count; i++) Light(chips[i], i == told);
            if (told < 0) return;
            foreach (var part in ((Func<UIElement[]>)chips[told].Tag)()) place.Children.Add(part);
        }
    }

    private static CardsPanel Facts() => new() { MinimumCard = 235, MaximumCard = 900, MaximumColumns = 4, Margin = new Thickness(-4, 4, 0, 0) };

    private static UIElement[] Ways()
    {
        var ways = Facts();
        Fact(ways, "Cada hora jugada", "1 sobre");
        Fact(ways, $"Cada {CardAlbum.HoursPerToken} horas", "1 ficha");
        Fact(ways, $"Cada {CardAlbum.HoursPerSilver} horas", "1 ficha de plata");
        Fact(ways, "Cada medalla", "1 sobre y 1 ficha");
        Fact(ways, $"Cada {CardAlbum.BadgesPerSilver} medallas", "1 ficha de plata", tip: "De una misma partida");
        Fact(ways, "Cada Liga", $"{CardAlbum.PacksPerLeague} sobres, {CardAlbum.TokensPerLeague} fichas y 1 de oro");
        Fact(ways, "Cada conjunto", "1 sobre dorado", tip: "De los premios de las cápsulas");
        return [ways, Text("Se cuentan al cerrar el juego. También dan premios los encargos, los combates y los logros.", 12.5, "MutedBrush", margin: new Thickness(4, 6, 0, 0))];
    }

    private UIElement[] Collection()
    {
        var got = Facts();
        foreach (var rarity in Enum.GetValues<CardRarity>())
        {
            var whole = Enumerable.Range(1, PersonalDex.LastOfAll).Count(species => CardAlbum.RarityOf(species) == rarity);
            var had = now.Cromos.Keys.Count(species => CardAlbum.RarityOf(species) == rarity);
            var bar = Track(had, whole);
            var both = new StackPanel { Margin = new Thickness(8, 0, 12, 4) };
            Fact(both, CardFace.NameOf(rarity), $"{had} de {whole}", CardFace.ColorOf(rarity));
            both.Children.Add(bar);
            got.Children.Add(both);
        }
        Fact(got, "Variocolores", now.Cromos.Count(card => card.Value).ToString("N0", Spanish), CardFace.ColorOf(default, CardVersion.Variocolor));
        Fact(got, "Arte completo", Special(CardVersion.Completa), CardFace.ColorOf(default, CardVersion.Completa));
        Fact(got, "Doradas", Special(CardVersion.Dorada), CardFace.ColorOf(default, CardVersion.Dorada));
        return [got];
        string Special(CardVersion version) => now.Versiones.Count(own => own.Value.Contains(version)).ToString("N0", Spanish);
    }

    private static UIElement[] Odds()
    {
        var odds = Facts();
        string Chance(double part) => part <= 0 ? "–" : (part * 100).ToString("0.#", Spanish) + " %";
        void Odd(string label, double early, double final, Color color) => Fact(odds, label, $"{Chance(early)}  ·  {Chance(final)}", color);
        var (a, z) = (CardAlbum.Early, CardAlbum.Final);
        Odd("Común", a.Common, z.Common, CardFace.ColorOf(CardRarity.Comun));
        Odd("Raro", a.Rare, z.Rare, CardFace.ColorOf(CardRarity.Raro));
        Odd("Épico", a.Epic, z.Epic, CardFace.ColorOf(CardRarity.Epico));
        Odd("Legendario", 1 - a.Common - a.Rare - a.Epic, 1 - z.Common - z.Rare - z.Epic, CardFace.ColorOf(CardRarity.Legendario));
        Fact(odds, "Arte completo", $"1 de cada {CardAlbum.FullOneIn}", CardFace.ColorOf(default, CardVersion.Completa));
        Fact(odds, "Variocolor", $"1 de cada {CardAlbum.ShinyOneIn}", CardFace.ColorOf(default, CardVersion.Variocolor));
        Fact(odds, "Dorada", $"1 de cada {CardAlbum.GoldOneIn}", CardFace.ColorOf(default, CardVersion.Dorada));
        Fact(odds, "Sobre dorado", $"1 de cada {CardAlbum.GoldenPackOneIn}", CardFace.ColorOf(CardRarity.Legendario), "Todo épico o mejor, y el último, legendario");
        return [odds, Text("Los porcentajes: en los cuatro primeros cromos y en el último.", 12.5, "MutedBrush", margin: new Thickness(4, 6, 0, 0))];
    }

    // Which pack to open. All of them cost the same.
    private StackPanel Themes()
    {
        var box = new StackPanel { Children = { Heading("Elige el sobre") } };
        var row = new WrapPanel { Margin = new Thickness(4, 0, 0, 6) };
        var list = new CardsPanel { MinimumCard = 96, MaximumCard = 128 };
        var kinds = new List<Button>();
        foreach (var (one, label) in new[] { (PackKind.Clasico, "Clásico"), (PackKind.Juego, "Tus juegos"), (PackKind.Region, "Regiones"), (PackKind.Tipo, "Tipos"), (PackKind.Color, "Colores"), (PackKind.Especial, "Especiales") })
        {
            if (one == PackKind.Juego && games.Count == 0 && theme.Kind != PackKind.Juego) continue;
            var chip = Chip(label, false, () => { (kind, themed) = (one, true); Fill(); });
            chip.Tag = one;
            kinds.Add(chip);
            row.Children.Add(chip);
        }
        box.Children.Add(row);
        box.Children.Add(list);
        Fill();
        return box;

        async void Fill()
        {
            foreach (var chip in kinds) Light(chip, (PackKind)chip.Tag == kind);
            list.Children.Clear();
            var wanted = kind;
            if (kind == PackKind.Juego && !gamesReady.IsCompleted)
            {
                await gamesReady;
                if (kind != wanted || !list.IsLoaded) return;
                list.Children.Clear();
            }
            IEnumerable<PackTheme> packs = kind switch
            {
                PackKind.Clasico => [PackThemes.Classic], PackKind.Region => PackThemes.Regions, PackKind.Tipo => PackThemes.Types, PackKind.Color => PackThemes.Colors, PackKind.Especial => PackThemes.Specials,
                _ => games.Select(PackThemes.OfGame).OfType<PackTheme>().Concat(theme.Kind == PackKind.Juego ? [theme] : []).Distinct(),
            };
            foreach (var pack in packs)
            {
                var sample = Sample(pack);
                Motion.Rise(sample, list.Children.Count,10);
                list.Children.Add(sample);
            }
        }
    }

    private Button Sample(PackTheme pack)
    {
        var own = pack == theme;
        var had = pack.Species.Count(now.Cromos.ContainsKey);
        var name = Text((own ? "✓ " : "") + pack.Name, 12.5, "TextBrush", FontWeights.SemiBold, new Thickness(0, 5, 0, 0), TextAlignment.Center);
        var art = new PackArt(PackLook.Of(pack)) { Height = 118, HorizontalAlignment = HorizontalAlignment.Center };
        var inside = new StackPanel { Children = { art, name, Text($"{had}/{pack.Count}", 11.5, "MutedBrush", align: TextAlignment.Center) } };
        var button = new Button { Style = (Style)Application.Current.FindResource("QuietButton"), Padding = new Thickness(4, 7, 4, 6), Margin = new Thickness(3), BorderThickness = new Thickness(2), HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = inside, Tag = pack.Id, ToolTip = pack.About.Length > 0 ? pack.About : null };
        if (own) button.SetResourceReference(BorderBrushProperty, "MintBrush");
        else button.BorderBrush = Brushes.Transparent;
        AutomationProperties.SetName(button, $"Sobre {pack.Name}. Tienes {had} de {pack.Count}{(own ? ". Elegido" : "")}");
        button.SizeChanged += (_, e) => inside.Width = Math.Max(0, e.NewSize.Width - 14);
        button.Click += (_, _) =>
        {
            (theme, themed) = (pack, true);
            Sounds.Play(Sounds.Kind.Choose);
            Show(0);
            // Ready to open it.
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => { if (first is { IsEnabled: true }) first.Focus(); });
        };
        return button;
    }

    private static void Fact(System.Windows.Controls.Panel into, string label, string value, Color? dot = null, string? tip = null)
    {
        var told = Text(value, 13, "TextBrush", FontWeights.SemiBold, new Thickness(8, 0, 0, 0));
        DockPanel.SetDock(told, Dock.Right);
        var line = new DockPanel { Margin = into is CardsPanel ? new Thickness(8, 4, 12, 3) : new Thickness(0, 4, 0, 3), Children = { told }, ToolTip = tip, Background = Brushes.Transparent };
        if (dot is { } color) line.Children.Add(new System.Windows.Shapes.Rectangle { Width = 8, Height = 8, Fill = new SolidColorBrush(color), Margin = new Thickness(2, 0, 9, 0), RenderTransformOrigin = new(0.5, 0.5), RenderTransform = new RotateTransform(45) });
        line.Children.Add(Text(label, 13, "MutedBrush"));
        into.Children.Add(line);
    }

    // Over the whole page, which stops being reachable until it is closed.
    private Grid Cover()
    {
        busy = true;
        page.Visibility = Visibility.Hidden;
        var over = new Grid { Background = new RadialGradientBrush(Color.FromRgb(0x33, 0x2C, 0x66), Color.FromRgb(0x10, 0x0F, 0x20)) { RadiusX = 0.7, RadiusY = 0.8 } };
        while (all.Children.Count > 1) all.Children.RemoveAt(1);
        all.Children.Add(over);
        return over;
    }

    private void Uncover(int which)
    {
        while (all.Children.Count > 1) all.Children.RemoveAt(1);
        page.Visibility = Visibility.Visible;
        busy = false;
        if (!Try(() => { now = album.Now; Show(which); })) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => ((tab == 1 ? null : first) is { IsEnabled: true } go ? go : tabs[tab]).Focus());
    }

    // They are already kept when they are shown: closing in the middle loses nothing.
    private async void Open(int packs, bool sure = false)
    {
        IReadOnlyList<CardAlbum.Pack> opened = [];
        if (!Try(() => { opened = album.Open(packs, theme, sure); now = album.Now; }) || opened.Count == 0) return;
        Changed?.Invoke();
        var over = Cover();
        Sparks behind = new(), front = new();
        var cutter = new PackCutter(PackLook.Of(theme), opened.Count > 1, opened.Any(pack => pack.Golden), front);
        var stage = new Grid { Children = { cutter } };
        var hint = Text(opened.Count > 1 ? "Arrastra por la línea de puntos para cortarlos todos" : "Arrastra por la línea de puntos para cortar el sobre", 16, "TextBrush", FontWeights.SemiBold, new Thickness(20, 0, 20, 10), TextAlignment.Center);
        hint.Foreground = Brushes.White;
        // The same button does by itself what each moment asks for.
        var help = new Button { Content = "_Cortar por mí", HorizontalAlignment = HorizontalAlignment.Center, Padding = new Thickness(18, 8, 18, 9), Background = Glass(0x24), Foreground = Brushes.White, BorderThickness = new Thickness(0), IsCancel = true };
        var foot = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 20), Children = { hint, help } };
        foreach (var layer in new UIElement[] { behind, stage, front, foot }) over.Children.Add(layer);
        cutter.Golden += () =>
        {
            over.Background = new RadialGradientBrush(Color.FromRgb(0x7A, 0x55, 0x1C), Color.FromRgb(0x17, 0x10, 0x0A)) { RadiusX = 0.7, RadiusY = 0.8 };
            var golden = opened.Count(pack => pack.Golden);
            hint.Text = opened.Count == 1 ? "¡Un sobre dorado! Todo épico o mejor" : golden == 1 ? "¡Uno de los sobres es dorado!" : $"¡{golden} de los sobres son dorados!";
        };
        void Cutting(object sender, RoutedEventArgs e) => cutter.CutAll();
        help.Click += Cutting;
        cutter.Started += () => foot.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(Motion.Enabled ? 180 : 0)));
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => cutter.Focus());
        await cutter.Done;
        if (!IsLoaded || !all.Children.Contains(over)) return;

        help.Click -= Cutting;
        help.Content = "_Descubrir todas";
        help.IsEnabled = false;
        var turning = opened.Count > 1 ? Many(stage, opened, front, behind) : await Deal(stage, cutter, opened[0].Cards, front, behind);
        stage.Children.Remove(cutter);
        if (!IsLoaded) return;
        hint.Text = opened.Count > 1 ? "Los mejores siguen boca abajo: haz clic encima para descubrirlos" : "Haz clic encima de cada carta para descubrirla";
        help.IsEnabled = true;
        foot.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(Motion.Enabled ? 220 : 0)));
        help.Click += async (_, _) =>
        {
            help.IsEnabled = false;
            foreach (var card in turning.Where(card => !card.Turned).ToList())
            {
                _ = card.Turn(true);
                if (Motion.Enabled) await Task.Delay(opened.Count > 1 ? 90 : 170);
            }
        };
        foreach (var card in turning)
        {
            card.Landed += () => Quake(stage);
            card.Click += (_, _) =>
            {
                // With the keys or the pad, on to the next one.
                if (TurnCard.ByKeys) turning.FirstOrDefault(other => !other.Turned)?.Focus();
            };
        }
        if (turning.Count > 0) turning[0].Focus();
        await Task.WhenAll(turning.Select(card => card.Done));
        if (!IsLoaded || !all.Children.Contains(over)) return;
        over.Children.Remove(foot);
        End(over, opened.Count > 1 ? AtOnce : 1);
    }

    // The whole table trembles.
    private static void Quake(Grid stage)
    {
        if (!Motion.Enabled) return;
        var move = new TranslateTransform();
        stage.RenderTransform = move;
        var shake = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(380), FillBehavior = FillBehavior.Stop };
        for (var i = 0; i <= 9; i++) shake.KeyFrames.Add(new LinearDoubleKeyFrame((i % 2 == 0 ? 1 : -1) * (9 - i), KeyTime.FromPercent(i / 9.0)));
        move.BeginAnimation(TranslateTransform.YProperty, shake);
    }

    private static TurnCard Hidden(CardAlbum.Card card, int at, int of, TextBlock said, Sparks front, Sparks behind) =>
        new(card, $"Carta {at} de {of}, boca abajo", $"{CardFace.SpeciesName(card.Species)}, {CardFace.NameOf(card.Rarity)}{(card.Version == CardVersion.Normal ? "" : $", {CardFace.NameOf(card.Version).ToLowerInvariant()}")}. {said.Text}", said, front, behind);

    // From the hand of cards that came out of the pack, each one to its place.
    private static async Task<List<TurnCard>> Deal(Grid stage, PackCutter cutter, IReadOnlyList<CardAlbum.Card> cards, Sparks front, Sparks behind)
    {
        var row = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, MaxWidth = 1040, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 10, 18, 84), IsHitTestVisible = false };
        var turning = new List<TurnCard>();
        foreach (var card in cards)
        {
            var said = Text(card.New ? card.Version == CardVersion.Normal ? "Nuevo" : $"¡{CardFace.NameOf(card.Version)}!" : $"Repetido · +{card.Dust} polvos", 13, card.New ? "MintBrush" : "MutedBrush", FontWeights.SemiBold, new Thickness(0, 9, 0, 0), TextAlignment.Center);
            var one = Hidden(card, turning.Count + 1, cards.Count, said, front, behind);
            turning.Add(one);
            row.Children.Add(new StackPanel { Margin = new Thickness(8, 0, 8, 0), Children = { one, said } });
        }
        stage.Children.Add(row);
        if (Motion.Enabled)
        {
            stage.UpdateLayout();
            for (var i = 0; i < turning.Count; i++)
            {
                var (middle, width, angle) = cutter.Spot(i);
                var from = middle - turning[i].TranslatePoint(new(turning[i].ActualWidth / 2, turning[i].ActualHeight / 2), stage);
                ScaleTransform size = new();
                RotateTransform tilt = new();
                TranslateTransform move = new();
                turning[i].RenderTransformOrigin = new(0.5, 0.5);
                turning[i].RenderTransform = new TransformGroup { Children = { size, tilt, move } };
                var start = TimeSpan.FromMilliseconds(i * 55);
                DoubleAnimation To(double one, double other) => new(one, other, TimeSpan.FromMilliseconds(520)) { BeginTime = start, EasingFunction = new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseOut } };
                // Where they start from also counts while they wait for their turn.
                (move.X, move.Y, tilt.Angle, size.ScaleX) = (from.X, from.Y, angle, width / turning[i].ActualWidth);
                size.ScaleY = size.ScaleX;
                move.BeginAnimation(TranslateTransform.XProperty, To(from.X, 0));
                move.BeginAnimation(TranslateTransform.YProperty, To(from.Y, 0));
                tilt.BeginAnimation(RotateTransform.AngleProperty, To(angle, 0));
                size.BeginAnimation(ScaleTransform.ScaleXProperty, To(size.ScaleX, 1));
                size.BeginAnimation(ScaleTransform.ScaleYProperty, To(size.ScaleX, 1));
            }
            stage.Children.Remove(cutter);
            await Task.Delay(780);
        }
        row.IsHitTestVisible = true;
        return turning;
    }

    // The buttons once everything has been seen.
    private void End(Grid over, int packs)
    {
        var line = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 20) };
        var left = Math.Min(packs, now.Sobres);
        Button? another = null;
        if (left > 0) line.Children.Add(another = Primary(left == 1 ? $"_Abrir otro ({now.Sobres})" : $"_Abrir otros {left} ({now.Sobres})", true, () => Open(packs)));
        Button Quiet(string words, int which, bool cancel)
        {
            var button = new Button { Content = words, IsCancel = cancel, MinHeight = 40, Padding = new Thickness(18, 8, 18, 9), Margin = new Thickness(0, 8, 9, 0), Background = Glass(0x24), Foreground = Brushes.White, BorderThickness = new Thickness(0) };
            button.Click += (_, _) => Uncover(which);
            line.Children.Add(button);
            return button;
        }
        Quiet("Ver el ál_bum", 1, false);
        var back = Quiet("_Listo", 0, true);
        over.Children.Add(line);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => (another ?? back).Focus());
    }

    // Several at once: the best ones wait face down, before the rest.
    private static List<TurnCard> Many(Grid stage, IReadOnlyList<CardAlbum.Pack> opened, Sparks front, Sparks behind)
    {
        static bool Best(CardAlbum.Card card) => card.Version != CardVersion.Normal || card.Rarity >= CardRarity.Epico;
        var all = opened.SelectMany(pack => pack.Cards).ToList();
        var best = all.Where(Best).OrderBy(card => card.Species).ToList();
        var fresh = all.Count(card => card.New);
        var list = new CardsPanel { MinimumCard = 104, MaximumCard = 150, Margin = new Thickness(24, 0, 20, 0) };
        var turning = new List<TurnCard>();
        foreach (var card in best.Concat(all.Where(card => !Best(card)).OrderByDescending(card => card.Rarity).ThenByDescending(card => card.New).ThenBy(card => card.Species)))
        {
            var said = Text(card.New ? "Nuevo" : $"+{card.Dust} polvos", 11.5, card.New ? "MintBrush" : "MutedBrush", FontWeights.SemiBold, new Thickness(0, 3, 0, 4), TextAlignment.Center);
            UIElement face;
            if (Best(card))
            {
                var one = Hidden(card, turning.Count + 1, best.Count, said, front, behind);
                turning.Add(one);
                face = one;
            }
            else face = new CardFace(card.Species, card.Version);
            var place = new StackPanel { Margin = new Thickness(5, 3, 5, 3), Children = { face, said } };
            if (!Best(card)) AutomationProperties.SetName(place, $"{CardFace.SpeciesName(card.Species)}, {CardFace.NameOf(card.Rarity)}. {said.Text}");
            list.Children.Add(place);
        }
        var title = Text($"{Times(opened.Count, "sobre", "sobres")}: {Times(fresh, "cromo nuevo", "cromos nuevos")}" + (all.Sum(card => card.Dust) is > 0 and var dust ? $" y {Times(dust, "polvo", "polvos")}" : ""), 22, "TextBrush", FontWeights.SemiBold, new Thickness(24, 18, 24, 14), TextAlignment.Center);
        title.Foreground = Brushes.White;
        // The title scrolls with them: over the first row there has to be room for the cards that jump.
        stage.Children.Add(new ScrollViewer { Content = new StackPanel { Children = { title, list } }, Margin = new Thickness(0, 0, 8, 96), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        Motion.Enter(list, 90, 480);
        return turning;
    }

    // ---- The album

    private void Album()
    {
        chips.Clear();
        var tools = new WrapPanel { Margin = new Thickness(4, 0, 0, 2) };
        for (var i = 0; i < Groups.Count; i++)
        {
            var at = i;
            var chip = new Button { Content = Text("", 13, "TextBrush", FontWeights.SemiBold), Padding = new Thickness(12, 6, 12, 7), MinHeight = 0, Margin = new Thickness(0, 0, 6, 6) };
            chip.Click += (_, _) => { if (region != at) Motion.Pop(chip, .9); region = at; FillCells(); };
            tools.Children.Add(chip);
            chips.Add(chip);
        }
        content.Children.Add(tools);
        // They are used again every time the album is opened.
        (filters[0].Parent as System.Windows.Controls.Panel)?.Children.Clear();
        var which = new WrapPanel { Margin = new Thickness(4, 2, 0, 2) };
        foreach (var chip in filters) which.Children.Add(chip);
        content.Children.Add(which);
        content.Children.Add(cells);
        if (chosen == 0) chosen = now.Cromos.Count > 0 ? now.Cromos.Keys.OrderByDescending(now.Seen).ThenByDescending(CardAlbum.RarityOf).First() : 1;
        Choose(chosen, again: true);
        FillCells();
    }

    private void Count()
    {
        for (var i = 0; i < chips.Count; i++)
        {
            var (name, from, to) = Groups[i];
            var had = now.Cromos.Keys.Count(species => species >= from && species <= to);
            var words = (TextBlock)chips[i].Content;
            words.Text = $"{name}  {had}/{to - from + 1}";
            AutomationProperties.SetName(chips[i], $"{name}: {had} de {to - from + 1}");
            chips[i].SetResourceReference(BackgroundProperty, i == region ? "MintBrush" : "SurfaceBrush");
            words.SetResourceReference(TextBlock.ForegroundProperty, i == region ? "AccentTextBrush" : "TextBrush");
        }
    }

    private async void FillCells()
    {
        Count();
        var (_, from, to) = Groups[region];
        var list = Enumerable.Range(from, to - from + 1).Where(species => filter == 0 || now.Cromos.ContainsKey(species) == (filter == 1)).ToList();
        cells.Children.Clear();
        shown.Clear();
        // Little by little, as in the Pokédex: all of them at once would stop the window.
        var turn = ++filling;
        for (var i = 0; i < list.Count; i++)
        {
            if (i == 60) Motion.Unfold(cells);
            if (i >= 60 && i % 30 == 0) await Dispatcher.Yield(DispatcherPriority.Background);
            if (turn != filling) return;
            cells.Children.Add(shown[list[i]] = Cell(list[i]));
        }
        if (list.Count <= 60) Motion.Unfold(cells);
        if (list.Count == 0) cells.Children.Add(Text(filter == 1 ? "Todavía no tienes ninguno de aquí." : "No te falta ninguno.", 13.5, "MutedBrush", margin: new Thickness(4, 8, 0, 0)));
    }

    private Button Cell(int species)
    {
        var cell = new Button { Style = (Style)Application.Current.FindResource("QuietButton"), Padding = new Thickness(3), Margin = new Thickness(1), HorizontalContentAlignment = HorizontalAlignment.Stretch };
        Paint(cell, species);
        cell.SizeChanged += (_, e) => ((FrameworkElement)cell.Content).Width = Math.Max(0, e.NewSize.Width - 8);
        cell.Click += (_, _) =>
        {
            Choose(species);
            if (now.Cromos.ContainsKey(species)) View(new(species, now.Seen(species)), cell);
        };
        cell.GotKeyboardFocus += (_, _) => Choose(species);
        return cell;
    }

    private void Paint(Button cell, int species)
    {
        var had = now.Cromos.ContainsKey(species);
        var version = now.Seen(species);
        cell.Content = new CardFace(species, version, had) { Width = cell.ActualWidth > 8 ? cell.ActualWidth - 8 : double.NaN };
        AutomationProperties.SetName(cell, $"{CardFace.SpeciesName(species)}, {(!had ? "te falta" : version == CardVersion.Normal ? "lo tienes" : $"lo tienes: {CardFace.NameOf(version).ToLowerInvariant()}")}");
    }

    private void Choose(int species, bool again = false)
    {
        if (species == chosen && !again) return;
        chosen = species;
        var had = now.Cromos.ContainsKey(species);
        var rarity = CardAlbum.RarityOf(species);
        var seen = now.Seen(species);
        picture = new CardFace(species, seen, had, alive: true);
        var told = new StackPanel { Children = { picture } };
        FitChosen();
        if (had)
        {
            var bigger = new Button { Content = "Verlo en _grande", Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch, Style = (Style)Application.Current.FindResource("PrimaryButton") };
            bigger.Click += (_, _) => View(new(species, now.Seen(species)), shown.GetValueOrDefault(species));
            told.Children.Add(bigger);
        }
        else told.Children.Add(Text("Todavía no lo tienes.", 13, "MutedBrush", margin: new Thickness(0, 11, 0, 4), align: TextAlignment.Center));
        // What is had is chosen; what is not, made.
        told.Children.Add(Text(had ? "Pulsa una versión para verla en el álbum o, si te falta, fabricarla." : "Pulsa una versión para fabricarla.", 12, "MutedBrush", margin: new Thickness(0, 8, 0, 0), align: TextAlignment.Center));
        foreach (var version in Enum.GetValues<CardVersion>())
        {
            var own = now.Has(species, version);
            var price = CardAlbum.PriceOf(rarity, version);
            var name = CardFace.NameOf(version);
            var words = new DockPanel();
            var cost = Text(own ? version == seen ? "✓ En el álbum" : "Lo tienes" : Times(price, "polvo", "polvos"), 12, own ? version == seen ? "MintBrush" : "MutedBrush" : "TextBrush");
            cost.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(cost, Dock.Right);
            words.Children.Add(cost);
            words.Children.Add(Text(name, 12.5, "TextBrush", FontWeights.SemiBold));
            var button = new Button { IsEnabled = own || now.Polvos >= price, Margin = new Thickness(0, 6, 0, 0), Padding = new Thickness(9, 6, 9, 7), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Style = (Style)Application.Current.FindResource("QuietButton"), Background = Glass(0x24), Content = words };
            button.SizeChanged += (_, e) =>
            {
                words.Width = Math.Max(0, e.NewSize.Width - 20);
                // In a narrow window the price goes under the name.
                DockPanel.SetDock(cost, e.NewSize.Width < 180 ? Dock.Bottom : Dock.Right);
            };
            AutomationProperties.SetName(button, own ? $"{name}, {(version == seen ? "es la que se ve en el álbum" : "ponerla en el álbum")}" : $"Fabricar {name.ToLowerInvariant()} por {price} polvos");
            button.Click += (_, _) => { if (own) Wear(species, version); else Craft(species, version); };
            told.Children.Add(button);
        }
        told.Children.Add(Text($"Tienes {Times(now.Polvos, "polvo", "polvos")}. Salen de los cromos repetidos.", 12, "MutedBrush", margin: new Thickness(0, 9, 0, 0), align: TextAlignment.Center));
        side.Child = new ScrollViewer { Content = Panel(told), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    }

    private void Wear(int species, CardVersion version)
    {
        if (!Try(() => { album.Choose(species, version); now = album.Now; })) return;
        Sounds.Play(Sounds.Kind.Choose);
        Repaint(species);
    }

    private void Repaint(int species)
    {
        if (shown.GetValueOrDefault(species) is { } cell)
        {
            Paint(cell, species);
            // The button that was pressed is gone.
            cell.Focus();
        }
        Choose(species, again: true);
    }

    // In the hand, over the page. From: what had the focus.
    private void View(CardAlbum.Shown card, Button? from)
    {
        if (busy) return;
        var over = Cover();
        var viewer = new CardViewer(album, card);
        viewer.Changed += () => Changed?.Invoke();
        viewer.Closed += () =>
        {
            all.Children.Remove(over);
            page.Visibility = Visibility.Visible;
            busy = false;
            if (!Try(() => now = album.Now)) return;
            if (card.Recuerdo is null) Repaint(card.Especie);
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => from?.Focus());
        };
        over.Children.Add(viewer);
        Sounds.Play(Sounds.Kind.Flip);
        Motion.Enter(viewer, 0, 180);
    }

    // In a short window, what can be made has to be seen without looking for it.
    private void FitChosen()
    {
        if (picture is not null) picture.MaxWidth = Math.Clamp((ActualHeight - 330) * 0.7, 74, 210);
    }

    private void Craft(int species, CardVersion version)
    {
        var made = false;
        if (!Try(() => { made = album.Make(species, version); now = album.Now; }) || !made) return;
        Sounds.Play(Sounds.Kind.Medal);
        Changed?.Invoke();
        Tell();
        Count();
        Repaint(species);
        Motion.Enter(side, 14, 260);
    }

    // ---- The cards of the runs

    private void Runs()
    {
        if (now.Recuerdos.Count == 0)
        {
            var words = new StackPanel { Children = { Heading("Aquí vivirán tus Pokémon de verdad") } };
            words.Children.Add(Text("Al ganar la Liga, tu equipo se convierte en seis cromos únicos, con su mote y su nivel. Y los que caigan en tus partidas, como en un Nuzlocke, tendrán su cromo de recuerdo. No salen en ningún sobre.", 13.5, "MutedBrush", margin: new Thickness(4, 0, 0, 8)));
            var row = new WrapPanel { Opacity = 0.75 };
            foreach (var (kind, species, name, level) in new[] { (MemoryKind.Campeon, 6, "Tu campeón", 62), (MemoryKind.Caido, 16, "Tu caído", 14) })
                row.Children.Add(new CardFace(new CardAlbum.Memory("", kind, species, name, level, null, "", "", "", "Tu partida", default)) { Width = 130, Margin = new Thickness(4) });
            words.Children.Add(row);
            content.Children.Add(Panel(words));
            return;
        }
        content.Children.Add(Text("Tus campeones y tus caídos, con su nombre. No hay otros iguales ni salen en ningún sobre.", 13.5, "MutedBrush", margin: new Thickness(4, 2, 0, 2)));
        foreach (var run in now.Recuerdos.GroupBy(memory => (memory.Clave, memory.Juego)).OrderByDescending(run => run.Max(memory => memory.Fecha)))
        {
            var last = run.MaxBy(memory => memory.Fecha)!;
            var box = new StackPanel { Children = { Heading(last.Partida.Length > 0 ? last.Partida : last.Juego) } };
            if (last.Partida.Length > 0 && last.Partida != last.Juego) box.Children.Add(Text(last.Juego, 12.5, "MutedBrush", margin: new Thickness(4, -4, 0, 2)));
            foreach (var teams in run.Where(memory => memory.Tipo == MemoryKind.Campeon).GroupBy(memory => memory.Fecha).OrderByDescending(team => team.Key))
                Row($"Ganaron la Liga · {teams.Key.ToString("d 'de' MMMM 'de' yyyy", Spanish)}", teams);
            Row("En recuerdo", run.Where(memory => memory.Tipo == MemoryKind.Caido));
            content.Children.Add(Panel(box));

            void Row(string title, IEnumerable<CardAlbum.Memory> memories)
            {
                var list = new CardsPanel { MinimumCard = 104, MaximumCard = 146 };
                foreach (var memory in memories) list.Children.Add(Cell(memory));
                if (list.Children.Count == 0) return;
                box.Children.Add(Text(title, 13, "TextBrush", FontWeights.SemiBold, new Thickness(4, 8, 0, 3)));
                box.Children.Add(list);
            }
        }
    }

    private Button Cell(CardAlbum.Memory memory)
    {
        var face = new CardFace(memory);
        var cell = new Button { Style = (Style)Application.Current.FindResource("QuietButton"), Padding = new Thickness(3), Margin = new Thickness(1), HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = face };
        cell.SizeChanged += (_, e) => face.Width = Math.Max(0, e.NewSize.Width - 8);
        cell.Click += (_, _) => View(new(memory.Especie, CardVersion.Normal, memory.Id), cell);
        AutomationProperties.SetName(cell, $"{memory.Nombre}, {CardFace.SpeciesName(memory.Especie)}{(memory.Nivel > 0 ? $", nivel {memory.Nivel}" : "")}, {(memory.Tipo == MemoryKind.Campeon ? "campeón de la Liga" : "en recuerdo")}");
        return cell;
    }

    // ---- The capsules

    private static readonly IReadOnlyList<(AspectKind Kind, string Title, string One, string About)> Shelves =
    [
        (AspectKind.Fondo, "Fondos", "Fondo", "Se mueven despacio detrás de tu biblioteca y del inicio."), (AspectKind.Marco, "Marcos", "Marco", "Alrededor de tus carátulas. Cada juego puede llevar el suyo: clic derecho en él › Personalizar."),
        (AspectKind.Paseo, "Pokémon de paseo", "Paseo", "Camina por Inicio, encima de tu último juego. Hazle clic."), (AspectKind.Color, "Colores", "Color", "Para todo el launcher. También están en Ajustes."),
        (AspectKind.Toque, "Toques", "Toque", "Lo que salta cada vez que haces clic en el launcher."), (AspectKind.Dorso, "Dorsos", "Dorso", "La espalda de tus cartas al abrir sobres y en el visor."),
        (AspectKind.Sobre, "Diseños de sobre", "Sobre", "El dibujo de los sobres. Los dorados conservan el suyo."), (AspectKind.Sonido, "Sonidos", "Sonido", "La voz de los menús, los sobres y las cápsulas."),
        (AspectKind.Pegatinas, "Pokémon de la barra", "Barra", "En la barra de la izquierda, en todas las consolas."), (AspectKind.Arranque, "Arranques", "Arranque", "Lo que se ve al abrir un juego, en lugar de la animación de su consola. Cada juego puede llevar la suya: clic derecho en él › Personalizar."),
    ];

    private static string Metal(TokenKind kind) => kind switch { TokenKind.Plata => " de plata", TokenKind.Oro => " de oro", _ => "" };

    private void Capsules()
    {
        var finished = CardAlbum.Aspects.All(aspect => now.Aspectos.Contains(aspect.Id));
        var from = CardAlbum.MachineOf(machine);
        // One that there is, and the plain one first: the best are not spent without wanting to.
        if (now.Tokens(token) == 0) token = Enum.GetValues<TokenKind>().FirstOrDefault(kind => now.Tokens(kind) > 0);
        var left = CardAlbum.Inside(now, from, token);
        var machineArt = new CapsuleMachine(from.Id);
        machineArt.Settle();
        var box = new Viewbox { Child = machineArt, Height = 310, Margin = new Thickness(8, 0, 0, 0) };
        DockPanel.SetDock(box, Dock.Left);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(26, 0, 0, 0) };
        var whole = now.Fichas + now.FichasPlata + now.FichasOro;
        words.Children.Add(Text(whole == 0 ? "No te quedan fichas" : $"Tienes {Times(whole, "ficha", "fichas")}", 27, "TextBrush", FontWeights.SemiBold));
        words.Children.Add(Text(finished ? $"Ya tienes todas las cápsulas. Desde ahora, cada ficha vale por un sobre; la de plata, por {CardAlbum.WorthOf(TokenKind.Plata)}, y la de oro, por {CardAlbum.WorthOf(TokenKind.Oro)}." : "Elige la máquina y la ficha. Giras tú la palanca y abres tú la cápsula. No sale ninguna repetida.", 13.5, "MutedBrush", margin: new Thickness(0, 3, 0, 8)));
        if (finished)
            words.Children.Add(first = Primary("Cambiar las _fichas por sobres", whole > 0, () =>
            {
                if (!Try(() => { album.Exchange(); now = album.Now; Show(0); })) return;
                Sounds.Play(Sounds.Kind.Medal);
                Changed?.Invoke();
            }));
        else
        {
            var tokens = new WrapPanel();
            foreach (var kind in Enum.GetValues<TokenKind>()) tokens.Children.Add(Coin(kind));
            words.Children.Add(tokens);
            words.Children.Add(first = Primary($"_Meter una ficha{Metal(token)}", now.Tokens(token) > 0 && left.Count > 0, Spin));
            words.Children.Add(Text(left.Count == 0 ? $"La máquina «{from.Name}» está vacía: ya tienes todo lo suyo." : Odds(left), 12.5, "MutedBrush", margin: new Thickness(0, 9, 0, 0)));
        }
        first.HorizontalAlignment = HorizontalAlignment.Left;
        words.Children.Add(Text($"{now.Aspectos.Count} de {CardAlbum.Aspects.Count} conseguidas", 13, "MintBrush", FontWeights.SemiBold, new Thickness(0, 6, 0, 0)));
        var progress = Track(now.Aspectos.Count, CardAlbum.Aspects.Count);
        progress.Margin = new Thickness(0,8,0,0);
        progress.MaxWidth = 280;
        progress.HorizontalAlignment = HorizontalAlignment.Left;
        progress.MinWidth = 180;
        words.SizeChanged += (_, e) => progress.Width = Math.Min(280, e.NewSize.Width);
        words.Children.Add(progress);
        content.Children.Add(Spotlight(box,words,machineArt.Accent));

        content.Children.Add(Heading("Las máquinas"));
        var row = new CardsPanel { MinimumCard = 150, MaximumCard = 260 };
        foreach (var one in CardAlbum.Machines)
        {
            var sample = Sample(one);
            Motion.Rise(sample,row.Children.Count);
            row.Children.Add(sample);
        }
        content.Children.Add(row);

        content.Children.Add(Heading($"Conjuntos  {CardAlbum.Sets.Count(set => now.Conjuntos.Contains(set.Id))}/{CardAlbum.Sets.Count}"));
        content.Children.Add(Text("Completa uno y te llevas un sobre dorado. Púlsalo para ver qué le falta.", 12.5, "MutedBrush", margin: new Thickness(4, 0, 0, 3)));
        var sets = new CardsPanel { MinimumCard = 190, MaximumCard = 420 };
        foreach (var set in CardAlbum.Sets) sets.Children.Add(Sample(set));
        content.Children.Add(sets);
        if (CardAlbum.Sets.FirstOrDefault(set => set.Id == openSet) is { } open) content.Children.Add(Told(open));

        content.Children.Add(Heading("Tus premios"));
        var chips = new WrapPanel { Margin = new Thickness(4, 0, 0, 4) };
        foreach (var (kind, title, _, _) in Shelves)
            chips.Children.Add(Chip($"{title}  {CardAlbum.Aspects.Count(aspect => aspect.Kind == kind && now.Aspectos.Contains(aspect.Id))}/{CardAlbum.Aspects.Count(aspect => aspect.Kind == kind)}", kind == shelf, () =>
            {
                shelf = kind;
                Sounds.Play(Sounds.Kind.Choose);
                Show(CapsulesTab);
                content.UpdateLayout();
                content.Children.OfType<WrapPanel>().Last().Children.OfType<Button>().FirstOrDefault(chip => AutomationProperties.GetItemStatus(chip).Length > 0)?.Focus();
            }));
        content.Children.Add(chips);
        content.Children.Add(Text(Shelves.First(one => one.Kind == shelf).About, 12.5, "MutedBrush", margin: new Thickness(4, 0, 0, 3)));
        var list = new CardsPanel { MinimumCard = 146, MaximumCard = 230 };
        foreach (var aspect in CardAlbum.Aspects.Where(aspect => aspect.Kind == shelf).OrderBy(aspect => aspect.Rarity)) list.Children.Add(Sample(aspect));
        content.Children.Add(list);
    }

    // What can come out, and how often.
    private static string Odds(IReadOnlyList<CardAlbum.Aspect> left)
    {
        double all = left.Sum(aspect => CardAlbum.WeightOf(aspect.Rarity));
        return "Ahora mismo: " + string.Join(" · ", left.GroupBy(aspect => aspect.Rarity).OrderBy(group => group.Key).Select(group => $"{CardFace.NameOf(group.Key).ToLowerInvariant()} {(group.Sum(aspect => CardAlbum.WeightOf(aspect.Rarity)) / all * 100).ToString("0", Spanish)} %"));
    }

    // Which token goes in.
    private Button Coin(TokenKind kind)
    {
        var (name, about) = kind switch { TokenKind.Plata => ("De plata", "Raro o mejor"), TokenKind.Oro => ("De oro", "Épico o mejor"), _ => ("Normal", "Cualquiera") };
        var count = now.Tokens(kind);
        var told = new StackPanel { Margin = new Thickness(9, 0, 4, 0), Children = { Text($"{name}  ×{count.ToString("N0", Spanish)}", 13, "TextBrush", FontWeights.SemiBold), Text(about, 11.5, "MutedBrush") } };
        var button = new Button { Style = (Style)Application.Current.FindResource("QuietButton"), Padding = new Thickness(9, 7, 9, 8), Margin = new Thickness(0, 0, 8, 6), BorderThickness = new Thickness(2), IsEnabled = count > 0, Background = Glass(0x14),
            Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { new CoinPicture(kind), told } } };
        if (kind == token && count > 0) button.SetResourceReference(BorderBrushProperty, "MintBrush");
        else button.BorderBrush = Brushes.Transparent;
        AutomationProperties.SetName(button, $"Ficha{(kind == TokenKind.Normal ? " normal" : Metal(kind))}: tienes {count}. {about}{(kind == token && count > 0 ? ". Elegida" : "")}");
        button.Click += (_, _) =>
        {
            token = kind;
            Sounds.Play(Sounds.Kind.Choose);
            Show(CapsulesTab);
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => { if (first is { IsEnabled: true }) first.Focus(); });
        };
        return button;
    }

    private Button Sample(CardAlbum.Machine one)
    {
        var own = one.Id == machine;
        int had = one.Prizes.Count(aspect => now.Aspectos.Contains(aspect.Id)), whole = one.Prizes.Count();
        var inside = new StackPanel { Children = { new Viewbox { Child = new CapsuleMachine(one.Id), Height = 150 }, Text((own ? "✓ " : "") + one.Name, 14, "TextBrush", FontWeights.SemiBold, new Thickness(0, 7, 0, 0), TextAlignment.Center),
            Text(one.About, 11.5, "MutedBrush", align: TextAlignment.Center), Text($"{had}/{whole}", 12, "MintBrush", FontWeights.SemiBold, new Thickness(0, 2, 0, 0), TextAlignment.Center) } };
        var button = new Button { Style = (Style)Application.Current.FindResource("QuietButton"), Padding = new Thickness(6, 9, 6, 8), Margin = new Thickness(4), BorderThickness = new Thickness(2), HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Top, Content = inside, Tag = one.Id };
        button.SetResourceReference(BackgroundProperty, "SurfaceBrush");
        if (own) button.SetResourceReference(BorderBrushProperty, "MintBrush");
        else button.BorderBrush = Brushes.Transparent;
        AutomationProperties.SetName(button, $"Máquina {one.Name}. {one.About}. Tienes {had} de {whole}{(own ? ". Elegida" : "")}");
        button.SizeChanged += (_, e) => inside.Width = Math.Max(0, e.NewSize.Width - 18);
        button.Click += (_, _) =>
        {
            machine = one.Id;
            Sounds.Play(Sounds.Kind.Choose);
            Show(CapsulesTab);
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => { if (first is { IsEnabled: true }) first.Focus(); });
        };
        return button;
    }

    // The set whose pieces are shown under all of them.
    private string? openSet;

    private Button Sample(CardAlbum.Set set)
    {
        var had = set.Prizes.Count(now.Aspectos.Contains);
        var done = now.Conjuntos.Contains(set.Id) || had == set.Prizes.Count;
        var open = set.Id == openSet;
        var inside = new StackPanel();
        Fact(inside, set.Name, done ? "✓" : $"{had}/{set.Prizes.Count}", done ? CardFace.ColorOf(CardRarity.Legendario) : null);
        inside.Children.Add(Track(had, set.Prizes.Count));
        var button = new Button { Style = (Style)Application.Current.FindResource("QuietButton"), Padding = new Thickness(12, 7, 12, 11), Margin = new Thickness(4), BorderThickness = new Thickness(2), HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = inside, Tag = "conjunto-" + set.Id };
        button.SetResourceReference(BackgroundProperty, "SurfaceBrush");
        if (open) button.SetResourceReference(BorderBrushProperty, "MintBrush");
        else button.BorderBrush = Brushes.Transparent;
        AutomationProperties.SetName(button, $"Conjunto {set.Name}. {(done ? "Completo" : $"Tienes {had} de {set.Prizes.Count}")}{(open ? ". Abierto" : "")}");
        button.SizeChanged += (_, e) => inside.Width = Math.Max(0, e.NewSize.Width - 28);
        button.Click += (_, _) =>
        {
            openSet = open ? null : set.Id;
            Sounds.Play(open ? Sounds.Kind.Back : Sounds.Kind.Choose);
            Again("conjunto-" + set.Id);
            content.Children.OfType<Border>().FirstOrDefault(panel => panel.Tag is CardAlbum.Set)?.BringIntoView();
        };
        return button;
    }

    // What is missing of a set, and what is had.
    private Border Told(CardAlbum.Set set)
    {
        var box = new StackPanel { Children = { Text(set.Name, 14, "TextBrush", FontWeights.SemiBold) } };
        foreach (var (title, own) in new[] { ("Te falta", false), ("Ya tienes", true) })
        {
            var names = set.Prizes.Where(id => now.Aspectos.Contains(id) == own).Select(id => CardAlbum.Aspects.First(aspect => aspect.Id == id))
                .Select(aspect => $"{Shelves.First(one => one.Kind == aspect.Kind).One} {aspect.Name}").ToList();
            if (names.Count > 0) box.Children.Add(Text($"{title}: {string.Join(" · ", names)}", 12.5, own ? "MutedBrush" : "TextBrush", margin: new Thickness(0, 4, 0, 0)));
        }
        var panel = Panel(box);
        panel.Tag = set;
        return panel;
    }

    private sealed class CoinPicture : FrameworkElement
    {
        private readonly TokenKind kind;
        public CoinPicture(TokenKind kind) => (this.kind, Width, Height, VerticalAlignment) = (kind, 34, 34, VerticalAlignment.Center);
        protected override void OnRender(DrawingContext on) => CapsuleMachine.Token(on, new(17, 17), 15.5, kind);
    }

    private Button Sample(CardAlbum.Aspect aspect)
    {
        var had = now.Aspectos.Contains(aspect.Id);
        var worn = aspect.Kind == AspectKind.Color ? Theme.Chosen == aspect.Id : now.Puestos.GetValueOrDefault(aspect.Kind) == aspect.Id;
        var name = Line((worn ? "✓ " : "") + (had ? aspect.Name : "Sin conseguir"), 13, had ? "TextBrush" : "MutedBrush", FontWeights.SemiBold);
        name.Margin = new Thickness(2, 6, 0, 0);
        var picture = had ? new AspectPicture(aspect) { Height = 104 } : (FrameworkElement)new Border { Height = 104, CornerRadius = new CornerRadius(8), Background = Glass(0x12), Child = new TextBlock { Text = "?", FontSize = 40, FontWeight = FontWeights.Bold, Foreground = Glass(0x3A), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        var tag = Text(CardFace.NameOf(aspect.Rarity), 11.5, "MutedBrush", margin: new Thickness(2, 0, 0, 0));
        tag.Foreground = new SolidColorBrush(CardFace.ColorOf(aspect.Rarity));
        var inside = new StackPanel { Children = { picture, name, tag } };
        var card = new Button { Style = (Style)Application.Current.FindResource("QuietButton"), Padding = new Thickness(7), Margin = new Thickness(4), BorderThickness = new Thickness(2), HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = inside, IsEnabled = had, Tag = aspect.Id,
            ToolTip = had ? worn ? "Púlsalo para quitarlo" : "Púlsalo para ponerlo" : null };
        card.SetResourceReference(BackgroundProperty, "SurfaceBrush");
        if (worn) card.SetResourceReference(BorderBrushProperty, "MintBrush");
        else card.BorderBrush = Brushes.Transparent;
        AutomationProperties.SetName(card, had ? $"{aspect.Name}, {CardFace.NameOf(aspect.Rarity)}{(worn ? ", puesto" : "")}" : $"Sin conseguir, {CardFace.NameOf(aspect.Rarity)}");
        card.SizeChanged += (_, e) => inside.Width = Math.Max(0, e.NewSize.Width - 18);
        if (picture is AspectPicture alive)
        {
            void Move() => alive.Live = card.IsMouseOver || card.IsKeyboardFocused;
            card.MouseEnter += (_, _) => Move();
            card.MouseLeave += (_, _) => Move();
            card.IsKeyboardFocusedChanged += (_, _) => Move();
        }
        card.Click += (_, _) =>
        {
            if (Wear(aspect, !worn)) Again(aspect.Id);
        };
        return card;
    }

    private bool Wear(CardAlbum.Aspect aspect, bool on)
    {
        if (aspect.Kind == AspectKind.Color) ThemeRequested?.Invoke(on ? aspect.Id : Theme.All[0].Id);
        else if (!Try(() => { album.Wear(aspect.Kind, on ? aspect.Id : null); now = album.Now; })) return false;
        // With the start of the consoles turned off, it would never be seen.
        if (on && aspect.Kind == AspectKind.Arranque && !ConsoleIntro.Enabled) ConsoleIntro.Turn(true);
        // First the change: a new voice is heard at once.
        Changed?.Invoke();
        if (on && aspect.Kind == AspectKind.Paseo) Sounds.Cry(int.Parse(aspect.Id["paseo-".Length..], System.Globalization.CultureInfo.InvariantCulture));
        else Sounds.Play(on ? aspect.Kind == AspectKind.Sonido ? Sounds.Kind.Medal : Sounds.Kind.Choose : Sounds.Kind.Back);
        return true;
    }

    // Draws the tab again without moving from the one that was pressed.
    private void Again(string id)
    {
        Show(CapsulesTab);
        content.UpdateLayout();
        content.Children.OfType<CardsPanel>().SelectMany(list => list.Children.OfType<Button>()).FirstOrDefault(card => (string)card.Tag == id)?.Focus();
    }

    // What came out is already kept when it is shown: closing in the middle loses nothing.
    private async void Spin()
    {
        CardAlbum.Prize? prize = null;
        if (!Try(() => { prize = album.Spin(machine, token); now = album.Now; }) || prize is null) return;
        var won = prize.Aspect;
        Changed?.Invoke();
        Tell();
        var over = Cover();
        if (Motion.Enabled)
        {
            var sparks = new Sparks();
            var play = new CapsulePlay(won.Rarity, machine, token, sparks);
            var hint = Text("Gira la palanca: arrástrala en círculo", 16, "TextBrush", FontWeights.SemiBold, new Thickness(20, 0, 20, 10), TextAlignment.Center);
            hint.Foreground = Brushes.White;
            // The same button does by itself what each moment asks for.
            var help = new Button { Content = "_Girar por mí", HorizontalAlignment = HorizontalAlignment.Center, Padding = new Thickness(18, 8, 18, 9), Background = Glass(0x24), Foreground = Brushes.White, BorderThickness = new Thickness(0), IsCancel = true };
            help.Click += (_, _) => play.Help();
            var foot = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 20), Children = { hint, help } };
            foreach (var layer in new UIElement[] { play, sparks, foot }) over.Children.Add(layer);
            play.Came += moment =>
            {
                if (moment == CapsulePlay.Moment.Capsule)
                {
                    hint.Text = $"{(won.Rarity >= CardRarity.Epico ? "¡" : "")}Cápsula {won.Rarity switch { CardRarity.Comun => "común", CardRarity.Raro => "rara", CardRarity.Epico => "épica", _ => "legendaria" }}{(won.Rarity >= CardRarity.Epico ? "!" : ".")} Tira de sus dos mitades";
                    help.Content = "_Abrir por mí";
                }
                var asks = moment is CapsulePlay.Moment.Handle or CapsulePlay.Moment.Capsule;
                help.IsEnabled = asks;
                foot.BeginAnimation(OpacityProperty, new DoubleAnimation(asks ? 1 : 0, TimeSpan.FromMilliseconds(180)));
                // The button that was pressed has gone off: the keys go back to the machine.
                if (!help.IsEnabled || !help.IsKeyboardFocused) play.Focus();
            };
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => play.Focus());
            await play.Done;
            if (!IsLoaded || !all.Children.Contains(over)) return;
            over.Children.Remove(play);
            over.Children.Remove(foot);
        }
        Reveal(over, prize);
    }

    private void Reveal(Grid over, CardAlbum.Prize prize)
    {
        var won = prize.Aspect;
        shelf = won.Kind;
        // A voice introduces itself.
        Sounds.Play(Sounds.Kind.Medal, won.Kind == AspectKind.Sonido ? won.Id : null);
        var picture = new AspectPicture(won) { Width = 380, Height = 214, Live = true };
        var name = Text(won.Name, 30, "TextBrush", FontWeights.SemiBold, new Thickness(0, 14, 0, 0), TextAlignment.Center);
        name.Foreground = Brushes.White;
        var tag = Text($"{CardFace.NameOf(won.Rarity)} · {won.Kind switch { AspectKind.Fondo => "Fondo", AspectKind.Marco => "Marco para las carátulas", AspectKind.Pegatinas => "Pokémon de la barra", AspectKind.Color => "Colores para el launcher", AspectKind.Dorso => "Dorso para las cartas", AspectKind.Sobre => "Diseño para los sobres", AspectKind.Sonido => "Sonidos del launcher", AspectKind.Paseo => "Pasea por Inicio", AspectKind.Toque => "Al hacer clic", _ => "Animación al abrir un juego" }}", 14, "TextBrush", FontWeights.SemiBold, new Thickness(0, 2, 0, 12), TextAlignment.Center);
        tag.Foreground = new SolidColorBrush(CardFace.ColorOf(won.Rarity));
        var line = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var wear = Primary("_Ponerlo ahora", true, () => { if (Wear(won, true)) Uncover(CapsulesTab); });
        var keep = new Button { Content = "_Guardar", IsCancel = true, MinHeight = 40, Padding = new Thickness(18, 8, 18, 9), Margin = new Thickness(0, 8, 0, 0), Background = Glass(0x24), Foreground = Brushes.White, BorderThickness = new Thickness(0) };
        keep.Click += (_, _) => Uncover(CapsulesTab);
        line.Children.Add(wear);
        if (now.Tokens(token) > 0 && CardAlbum.Inside(now, CardAlbum.MachineOf(machine), token).Count > 0)
        {
            var another = new Button { Content = $"_Otra ficha{Metal(token)} ({now.Tokens(token)})", MinHeight = 40, Padding = new Thickness(18, 8, 18, 9), Margin = new Thickness(0, 8, 9, 0), Background = Glass(0x24), Foreground = Brushes.White, BorderThickness = new Thickness(0) };
            another.Click += (_, _) => Spin();
            line.Children.Add(another);
        }
        line.Children.Add(keep);
        var glow = CardFace.ColorOf(won.Rarity);
        // Under the sparks that are still falling.
        over.Children.Insert(0, new System.Windows.Shapes.Ellipse { Width = 820, Height = 620, IsHitTestVisible = false, Fill = new RadialGradientBrush(Color.FromArgb(0x80, glow.R, glow.G, glow.B), Color.FromArgb(0, glow.R, glow.G, glow.B)) });
        var told = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { picture, name, tag } };
        foreach (var set in prize.Sets)
        {
            var whole = Text($"¡Conjunto «{set.Name}» completo! Te llevas un sobre dorado.", 15, "TextBrush", FontWeights.SemiBold, new Thickness(0, 0, 0, 8), TextAlignment.Center);
            whole.Foreground = new SolidColorBrush(CardFace.ColorOf(CardRarity.Legendario));
            told.Children.Add(whole);
        }
        told.Children.Add(line);
        over.Children.Insert(1, told);
        Motion.Enter(told, 46, 340);
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => wear.Focus());
    }
}

// A sample of what comes in the capsules.
internal sealed class AspectPicture : Border
{
    private readonly LivingBackdrop? backdrop;
    private readonly IntroSample? intro;
    private readonly Walker? walker;
    private readonly TouchSample? touch;

    public AspectPicture(CardAlbum.Aspect aspect)
    {
        CornerRadius = new CornerRadius(8);
        IsHitTestVisible = false;
        Background = CoverRing.Fade(60, Color.FromRgb(0x34, 0x3A, 0x68), Color.FromRgb(0x1C, 0x1E, 0x38));
        SizeChanged += (_, e) => Clip = new RectangleGeometry(new Rect(e.NewSize), 8, 8);
        switch (aspect.Kind)
        {
            case AspectKind.Fondo: Child = backdrop = new LivingBackdrop { Look = aspect.Id, Unit = 0.5 }; break;
            case AspectKind.Arranque: Child = intro = new IntroSample(aspect.Id); break;
            case AspectKind.Marco:
                Child = new Grid { Width = 78, Height = 78, Children = { new Border { CornerRadius = new CornerRadius(7), Background = CoverRing.Fade(60, Color.FromRgb(0x5D, 0x86, 0xC9), Color.FromRgb(0x37, 0x4A, 0x92)) },
                    new Image { Source = EvolutionPage.Sprite(25), Width = 58, Height = 58 }, new CoverRing { Sample = aspect.Id } } };
                break;
            case AspectKind.Paseo: Child = walker = new Walker(aspect.Id) { Margin = new Thickness(12, 8, 12, 12) }; break;
            case AspectKind.Color:
                Background = null;
                Child = new Viewbox { Stretch = Stretch.UniformToFill, Child = ThemePicker.Drawing(Theme.Of(aspect.Id)) };
                break;
            case AspectKind.Dorso: Child = new Viewbox { Margin = new Thickness(0, 7, 0, 7), Child = new CardFace(1, CardVersion.Normal) { Back = true, Reversed = aspect.Id, Width = CardFace.Wide, RenderTransformOrigin = new(0.5, 0.5), RenderTransform = new RotateTransform(5) } }; break;
            case AspectKind.Sobre: Child = new Viewbox { Margin = new Thickness(0, 5, 0, 5), Child = new PackArt(PackLook.Sample(aspect.Id)) { Width = PackArt.Wide, RenderTransformOrigin = new(0.5, 0.5), RenderTransform = new RotateTransform(-4) } }; break;
            case AspectKind.Sonido: Child = new VoicePicture(aspect.Id); break;
            case AspectKind.Toque: Child = touch = new TouchSample(aspect.Id); break;
            default:
                var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                foreach (var species in Worn.Trio(aspect.Id))
                {
                    var sprite = new Image { Source = EvolutionPage.Sprite(species), Width = 58, Height = 58, Margin = new Thickness(-5, 0, -5, 0) };
                    RenderOptions.SetBitmapScalingMode(sprite, BitmapScalingMode.HighQuality);
                    row.Children.Add(sprite);
                }
                Child = row;
                break;
        }
        // Bigger where there is more room.
        SizeChanged += (_, e) =>
        {
            if (Child is not (Grid or StackPanel) || e.NewSize.Height <= 0) return;
            Child.RenderTransformOrigin = new(0.5, 0.5);
            var scale = e.NewSize.Height / 104;
            Child.RenderTransform = new ScaleTransform(scale, scale);
        };
    }

    public bool Live
    {
        set
        {
            if (backdrop is not null) backdrop.Live = value;
            if (intro is not null) intro.Live = value;
            if (walker is not null) walker.Live = value;
            if (touch is not null) touch.Live = value;
        }
    }

    // The wave that its voice really has.
    private sealed class VoicePicture(string id) : FrameworkElement
    {
        protected override void OnRender(DrawingContext on)
        {
            double wide = ActualWidth, tall = ActualHeight;
            if (wide < 20 || tall < 20) return;
            var color = CardFace.Rgb(id switch { "sonido-8bits" => 0xA8E05F, "sonido-xilofono" => 0xFFB35C, "sonido-burbujas" => 0x6CD3FF, "sonido-caja" => 0xFF9BD0, "sonido-campanas" => 0xFFDC73, "sonido-guitarra" => 0xE8A36B, "sonido-flauta" => 0xA9F0D0, "sonido-robot" => 0xAFC0D8, "sonido-organo" => 0xFF8A7A, "sonido-coro" => 0xFFF2B8, _ => 0xB79BFFu });
            const int points = 220;
            var top = Enumerable.Range(0, points + 1).Max(i => Math.Abs(At(i)));
            var wave = new StreamGeometry();
            using (var line = wave.Open())
                for (var i = 0; i <= points; i++)
                {
                    var at = new Point(wide * (0.1 + 0.8 * i / points), tall * (0.5 - At(i) / top * 0.32));
                    if (i == 0) line.BeginFigure(at, false, false);
                    else line.LineTo(at, true, true);
                }
            wave.Freeze();
            on.DrawGeometry(null, ConsoleIntro.Line(color, 0.22, tall * 0.1), wave);
            on.DrawGeometry(null, ConsoleIntro.Line(color, 1, tall * 0.032), wave);
        }

        private double At(int i) => Sounds.Shape(id, 5, i / 220.0, i / 220.0) * Math.Pow(1 - i / 220.0, 0.8);
    }

    // A click over and over; quiet, in the middle of it.
    private sealed class TouchSample : FrameworkElement
    {
        private const double Every = 1.1, Still = 0.42;
        private readonly string id;
        private readonly FrameClock clock;
        private double time = Still * 0.75;
        private bool live;

        public TouchSample(string id)
        {
            this.id = id;
            ClipToBounds = true;
            clock = new FrameClock(60, 30, gone => { time += gone; InvalidateVisual(); });
            Loaded += (_, _) => Move();
            Unloaded += (_, _) => clock.Stop();
        }

        public bool Live
        {
            set
            {
                if (live == value) return;
                (live, time) = (value, value ? 0 : Still * 0.75);
                Move();
                InvalidateVisual();
            }
        }

        private void Move()
        {
            if (live && IsLoaded && Motion.Enabled) clock.Start();
            else clock.Stop();
        }

        protected override void OnRender(DrawingContext on)
        {
            if (ActualHeight <= 0) return;
            var at = new Point(ActualWidth / 2, ActualHeight * 0.54);
            Touch.Paint(on, id, at, 3 + (int)(time / Every), time % Every / 0.75, ActualHeight / 150);
            // The pointer that has clicked.
            var hand = new StreamGeometry();
            using (var line = hand.Open())
            {
                line.BeginFigure(at, true, true);
                line.PolyLineTo([at + new Vector(0, 17), at + new Vector(4, 13.4), at + new Vector(6.8, 19.4), at + new Vector(9.6, 18.2), at + new Vector(6.9, 12.4), at + new Vector(12, 12)], true, true);
            }
            hand.Freeze();
            on.DrawGeometry(Brushes.White, ConsoleIntro.Line(Color.FromRgb(0x1C, 0x1E, 0x38), 1, 1.4), hand);
        }
    }

    // The animation over and over; quiet, at the moment that tells the most.
    private sealed class IntroSample : FrameworkElement
    {
        private readonly ConsoleIntro intro;
        private readonly FrameClock clock;
        private readonly double still;
        private double time;
        private bool live;

        public IntroSample(string id)
        {
            intro = new ConsoleIntro("gba", Color.FromRgb(0x8F, 0x86, 0xFF), id);
            time = still = id switch { "arranque-ball" => 0.36, "arranque-confeti" => 0.42, "arranque-combate" => 0.9, "arranque-evolucion" => 0.2, "arranque-telon" => 0.42, "arranque-bloques" => 0.66, "arranque-ola" => 0.7, "arranque-rayo" => 0.5, _ => 0.5 };
            ClipToBounds = true;
            clock = new FrameClock(60, 30, gone =>
            {
                // A pause at the end before starting again.
                time = (time + gone / ConsoleIntro.Seconds) % 1.5;
                InvalidateVisual();
            });
            Loaded += (_, _) => Move();
            Unloaded += (_, _) => clock.Stop();
        }

        public bool Live
        {
            set
            {
                if (live == value) return;
                live = value;
                time = value ? 0 : still;
                Move();
                InvalidateVisual();
            }
        }

        private void Move()
        {
            if (live && IsLoaded && Motion.Enabled) clock.Start();
            else
            {
                clock.Stop();
                time = still;
            }
        }

        protected override void OnRender(DrawingContext on)
        {
            if (ActualWidth > 0 && ActualHeight > 0) intro.Paint(on, new Size(ActualWidth, ActualHeight), Math.Min(1, time));
        }
    }
}
