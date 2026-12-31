using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// The library on the whole screen, to play from the sofa with a controller or the arrows: the game chosen fills it, and under it goes a wall of covers.
internal sealed class SofaPage : UserControl, IPadScreen
{
    public sealed record Shelf(string Title, Brush Accent, IReadOnlyList<GameRow> Games);

    // A row of the wall, as it is drawn.
    private sealed record Row(Grid Place, TextBlock Title, StackPanel Strip, TranslateTransform Slide)
    {
        public int Chosen { get; set; }
    }

    // Everything is drawn for a screen of this size, and scaled to the real one.
    private const double DesignWidth = 1920, DesignHeight = 1080, Side = 72, TitleRoom = 50, Gap = 14, Edge = 11;
    private static readonly TimeSpan RestAfter = TimeSpan.FromSeconds(double.TryParse(Environment.GetEnvironmentVariable("LAUNCHER_DIY_SOFA_REST"), out var seconds) && seconds > 0 ? seconds : 180);

    private readonly Func<IReadOnlyList<Shelf>> read;
    private readonly Func<GameRow, string> describe;
    private readonly Func<GameRow, Task<SofaRest.Slide>> look;
    private readonly DataTemplate card;
    private readonly DispatcherTimer idle = new() { Interval = RestAfter };
    private readonly DispatcherTimer minute = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly Grid scenes = new();
    private readonly Grid front = new();
    private readonly ScaleTransform fit = new(1, 1);
    private readonly StackPanel tabs = new() { Orientation = Orientation.Horizontal };
    private readonly TextBlock clock = Text("", 27, "TextBrush", FontWeights.SemiBold);
    private readonly StackPanel battery = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 20, 0) };
    private readonly StackPanel hero = new() { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(Side, 0, 0, 0) };
    private readonly StackPanel run = new();
    private readonly TextBlock name = Text("", 50, "TextBrush", FontWeights.SemiBold);
    private readonly TextBlock detail = Text("", 20, "MutedBrush", margin: new Thickness(2, 4, 0, 0));
    private readonly TextBlock message = Text("", 18, "WarningBrush", margin: new Thickness(2, 10, 0, 0));
    private readonly Canvas wall = new() { ClipToBounds = true };
    private readonly Canvas rows = new();
    private readonly TranslateTransform climb = new();
    private readonly Grid panels = new();
    private readonly ContentControl hintBar = new() { Focusable = false, Margin = new Thickness(0, 6, 0, 22) };
    private readonly Dictionary<int, Row> drawn = [];
    // Where each shelf was left.
    private readonly Dictionary<string, Guid> places = [];
    private readonly Dictionary<Guid, SofaRest.Slide> known = [];
    private readonly HashSet<TaskCompletionSource<int>> questions = [];
    private IReadOnlyList<(PadButton, string)>? shownHints;
    private PadKind kind = PadGuide.InUse ? PadGuide.Kind : PadKind.Keyboard;
    private PadKind shownKind;
    private IReadOnlyList<Shelf> shelves = [];
    private int shelf;
    private int game;
    private int revision;
    private GameRow? described;
    private bool resting;
    private Point? mouse;
    private Window? window;

    public SofaPage(Func<IReadOnlyList<Shelf>> read, Func<GameRow, string> describe, Func<GameRow, Task<SofaRest.Slide>> look, DataTemplate card, ResourceDictionary pieces)
    {
        (this.read, this.describe, this.look, this.card, PiecesOfRun) = (read, describe, look, card, pieces);
        Focusable = true;
        FocusVisualStyle = null;
        FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        AutomationProperties.SetName(this, "Modo sofá");
        AutomationProperties.SetLiveSetting(name, AutomationLiveSetting.Polite);
        AutomationProperties.SetLiveSetting(message, AutomationLiveSetting.Polite);
        (name.TextTrimming, name.MaxHeight) = (TextTrimming.CharacterEllipsis, 136);
        hero.Resources = pieces;
        hero.Effect = new DropShadowEffect { ShadowDepth = 0, BlurRadius = 14, Opacity = 0.55 };
        foreach (var part in new UIElement[] { name, detail, run, message }) hero.Children.Add(part);

        var side = new StackPanel { Orientation = Orientation.Horizontal, Children = { battery, clock } };
        DockPanel.SetDock(side, Dock.Right);
        var top = new DockPanel { Margin = new Thickness(Side - 4, 32, Side, 0) };
        top.Children.Add(side);
        top.Children.Add(new Viewbox { Child = tabs, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 40, 0) });

        // The next row is seen only in part, and vanishes at the edge. The one before goes away: over it is the legend of the game.
        var mask = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, GradientStops = { new(Colors.Transparent, 0), new(Colors.Black, 0.02), new(Colors.Black, 0.86), new(Color.FromArgb(0x20, 0, 0, 0), 1) } };
        wall.OpacityMask = mask;
        rows.RenderTransform = climb;
        wall.Children.Add(rows);
        foreach (var height in new[] { GridLength.Auto, new GridLength(48, GridUnitType.Star), new GridLength(52, GridUnitType.Star), GridLength.Auto }) front.RowDefinitions.Add(new RowDefinition { Height = height });
        foreach (var (part, row) in new (UIElement, int)[] { (top, 0), (hero, 1), (wall, 2), (panels, 0), (hintBar, 3) })
        {
            Grid.SetRow(part, row);
            front.Children.Add(part);
        }
        Grid.SetRowSpan(panels, 4);
        front.LayoutTransform = fit;
        Content = new Grid { Children = { scenes, front } };

        idle.Tick += (_, _) => Dream();
        minute.Tick += (_, _) => ShowSide();
        PreviewKeyDown += OnKey;
        PreviewMouseMove += OnMouse;
        PreviewMouseDown += (_, _) => idle.Stop();
        PreviewMouseUp += (_, _) => Awake();
        MouseRightButtonUp += (_, e) => { e.Handled = true; Press(PadButton.Back); };
        MouseWheel += (_, e) => { Awake(); if (Top is { } panel) panel.Press(e.Delta < 0 ? PadButton.Down : PadButton.Up); else Move(e.Delta < 0 ? 1 : -1); };
        SizeChanged += (_, _) =>
        {
            fit.ScaleX = fit.ScaleY = Math.Clamp(Math.Min(ActualHeight / DesignHeight, ActualWidth / DesignWidth), 0.4, 3);
            hero.MaxWidth = ActualWidth / fit.ScaleX * 0.5;
        };
        wall.SizeChanged += (_, _) =>
        {
            // In its own measures: relative to the wall, it would count the rows that are out of sight.
            mask.EndPoint = new(0, wall.ActualHeight);
            Build(false);
        };
        Loaded += (_, _) =>
        {
            window = Window.GetWindow(this);
            window!.Activated += Wake;
            window.Deactivated += Sleep;
            Refresh();
            ShowSide();
            Focus();
            Listen();
        };
        Unloaded += (_, _) =>
        {
            Stop();
            foreach (var question in questions.ToList()) question.TrySetResult(-1);
            if (window is null) return;
            window.Activated -= Wake;
            window.Deactivated -= Sleep;
            window = null;
        };
    }

    // Templates of the page of the run, with the colours of the game on the screen.
    public ResourceDictionary PiecesOfRun { get; }
    public GameRow? Current => shelf < shelves.Count && game < shelves[shelf].Games.Count ? shelves[shelf].Games[game] : null;
    public event Action<GameRow>? PlayRequested;
    public event Action<GameRow>? FavoriteRequested;
    public event Action<GameRow>? MenuRequested;
    public event Action? SearchRequested;
    public event Action? BackRequested;

    private SofaPanel? Top => panels.Children.Count > 0 ? (SofaPanel)panels.Children[^1] : null;
    private bool Listening => !resting && window?.IsActive == true;

    // The controller belongs to the game while the emulator is in front.
    private void Wake(object? sender, EventArgs e)
    {
        known.Clear();
        described = null;
        Refresh();
        ShowSide();
        Listen();
    }

    private void Sleep(object? sender, EventArgs e) => Stop();

    private void Listen()
    {
        Music.Wanted = minute.IsEnabled = Listening;
        Awake();
        Enliven();
    }

    private void Stop()
    {
        Music.Wanted = false;
        minute.Stop();
        idle.Stop();
        ShowMouse(true);
        foreach (var scene in scenes.Children.OfType<SofaBackdrop>()) scene.Live = false;
    }

    // While something else is over it.
    public void Rest(bool on)
    {
        resting = on;
        if (on) Stop();
        else
        {
            Listen();
            Focus();
        }
    }

    public void Say(string? text, bool error = true)
    {
        message.Text = text ?? "";
        message.SetResourceReference(TextBlock.ForegroundProperty, error ? "WarningBrush" : "TextBrush");
    }

    public void Refresh()
    {
        var kept = Current?.Entry.Id;
        var title = shelf < shelves.Count ? shelves[shelf].Title : null;
        shelves = read();
        shelf = Math.Max(0, shelves.ToList().FindIndex(other => other.Title == title));
        game = shelves.Count == 0 ? 0 : Math.Max(0, shelves[shelf].Games.ToList().FindIndex(row => row.Entry.Id == kept));
        Fill();
    }

    // What is known of the runs may have changed.
    public void Forget()
    {
        known.Clear();
        described = null;
    }

    // Goes to a game wherever it is: in its console.
    public void Go(GameRow wanted)
    {
        for (var i = shelves.Count - 1; i >= 0; i--)
        {
            var found = shelves[i].Games.ToList().FindIndex(row => row.Entry.Id == wanted.Entry.Id);
            if (found < 0) continue;
            (shelf, game) = (i, found);
            Fill();
            Motion.Enter(wall, 0, 260);
            return;
        }
    }

    public void Open(SofaPanel panel)
    {
        panel.Closed += () =>
        {
            panels.Children.Remove(panel);
            ShowHints();
            Enliven();
        };
        if (panel is SofaKeyboard letters) letters.HintsChanged += ShowHints;
        panels.Children.Add(panel);
        // A game launched from elsewhere may have the keyboard.
        if (Listening) Focus();
        Motion.Enter(panel, 0, 190);
        ShowHints();
        Enliven();
    }

    // A question to be answered with the controller: the position chosen, or -1.
    public Task<int> Choose(string title, string text, IReadOnlyList<SofaMenu.Option> options, int start = 0)
    {
        var answer = new TaskCompletionSource<int>();
        var menu = new SofaMenu(title, text, options, Current?.Accent ?? (Brush)FindResource("MintBrush"), start);
        questions.Add(answer);
        menu.Chosen += chosen => { questions.Remove(answer); answer.TrySetResult(chosen); };
        Open(menu);
        return answer.Task;
    }

    public void PadPressed(PadButton button, PadKind used)
    {
        if (!Listening) return;
        kind = used;
        Touched();
        Press(button);
    }

    // Any button counts: until the time passes again there is no rest.
    private void Awake()
    {
        idle.Stop();
        if (Listening) idle.Start();
    }

    private void Touched()
    {
        Awake();
        ShowMouse(false);
        ShowHints();
    }

    private void Dream()
    {
        idle.Stop();
        if (!Listening || Top is SofaRest) return;
        var games = shelves.SelectMany(one => one.Games).Where(row => row.Exists).DistinctBy(row => row.Entry.Id).OrderByDescending(row => row.Game is not null)
            .ThenByDescending(row => row.Entry.LastPlayed ?? default).Take(24).ToList();
        if (games.Count == 0) return;
        Open(new SofaRest(games, Look));
        ShowMouse(false);
    }

    private async Task<SofaRest.Slide> Look(GameRow row)
    {
        if (known.TryGetValue(row.Entry.Id, out var slide)) return slide;
        return known[row.Entry.Id] = await look(row);
    }

    // The pointer goes away with the first button, and what is under it no longer counts. It comes back when it really moves.
    private void ShowMouse(bool on)
    {
        if (on == front.IsHitTestVisible) return;
        front.IsHitTestVisible = on;
        (Cursor, ForceCursor) = (on ? null : Cursors.None, !on);
        mouse = null;
    }

    private void OnMouse(object sender, MouseEventArgs e)
    {
        var now = e.GetPosition(this);
        var moved = mouse is { } before && (now - before).Length > 3;
        if (front.IsHitTestVisible)
        {
            if (moved || mouse is null) Awake();
            mouse = now;
            return;
        }
        if (mouse is null) mouse = now;
        else if (moved)
        {
            ShowMouse(true);
            if (Top is SofaRest rest) rest.Press(PadButton.Back);
            Awake();
        }
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.System or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
        if (Keyboard.Modifiers is ModifierKeys.Control or ModifierKeys.Windows) return;
        PadButton? button = e.Key switch
        {
            Key.Left => PadButton.Left, Key.Right => PadButton.Right, Key.Up => PadButton.Up, Key.Down => PadButton.Down, Key.PageUp => PadButton.Previous, Key.PageDown or Key.Tab => PadButton.Next,
            Key.Enter or Key.Space => PadButton.Accept, Key.Escape or Key.F11 or Key.Back => PadButton.Back, Key.F => PadButton.Favorite, Key.X or Key.Apps => PadButton.Menu, Key.B => PadButton.Search, _ => null,
        };
        if (Top is null && button is null) return;
        e.Handled = true;
        kind = PadKind.Keyboard;
        Touched();
        if (Top?.Type(e.Key) == true || button is not { } pressed || e.IsRepeat && pressed > PadButton.Down) return;
        Press(pressed);
    }

    public void Press(PadButton button)
    {
        if (Top is { } panel)
        {
            panel.Press(button);
            ShowHints();
            return;
        }
        switch (button)
        {
            case PadButton.Left: Move(-1); break;
            case PadButton.Right: Move(1); break;
            case PadButton.Up or PadButton.Previous: Turn(-1); break;
            case PadButton.Down or PadButton.Next: Turn(1); break;
            case PadButton.Accept: if (Current is { } chosen) PlayRequested?.Invoke(chosen); break;
            case PadButton.Favorite: if (Current is { } liked) { FavoriteRequested?.Invoke(liked); Refresh(); } break;
            case PadButton.Menu: if (Current is { } asked) { Sounds.Play(Sounds.Kind.Choose); MenuRequested?.Invoke(asked); } break;
            case PadButton.Search: if (shelves.Count > 0) { Sounds.Play(Sounds.Kind.Choose); SearchRequested?.Invoke(); } break;
            default: BackRequested?.Invoke(); break;
        }
    }

    private void Move(int step)
    {
        if (shelves.Count == 0) return;
        var next = Math.Clamp(game + step, 0, shelves[shelf].Games.Count - 1);
        if (next == game) return;
        game = next;
        Sounds.Play(Sounds.Kind.Move);
        Arrange(shelf, true);
        Describe();
    }

    private void Turn(int step)
    {
        if (shelves.Count < 2) return;
        var next = (shelf + step + shelves.Count) % shelves.Count;
        var near = Math.Abs(next - shelf) == 1;
        shelf = next;
        game = PlaceIn(shelf);
        Sounds.Play(Sounds.Kind.Choose);
        ShowTabs();
        Build(near);
        // From one end to the other there is no way to walk.
        if (!near) Motion.Enter(wall, 24, 240);
        Describe();
    }

    private int PlaceIn(int index) => places.TryGetValue(shelves[index].Title, out var id) ? Math.Max(0, shelves[index].Games.ToList().FindIndex(row => row.Entry.Id == id)) : 0;

    private void Fill()
    {
        drawn.Clear();
        rows.Children.Clear();
        ShowTabs();
        Build(false);
        Describe();
        ShowHints();
    }

    private void ShowTabs()
    {
        tabs.Children.Clear();
        for (var i = 0; i < shelves.Count; i++)
        {
            var target = i;
            var tab = new Border { CornerRadius = new CornerRadius(20), Padding = new Thickness(18, 8, 18, 9), Margin = new Thickness(0, 0, 8, 0), Cursor = Cursors.Hand, Background = i == shelf ? shelves[i].Accent : Glass(0x1C),
                Child = Text(shelves[i].Title, 17, i == shelf ? "AccentTextBrush" : "TextBrush", FontWeights.SemiBold) };
            tab.MouseLeftButtonUp += (_, _) => { if (target != shelf) Turn(target - shelf); };
            tabs.Children.Add(tab);
        }
    }

    private double CoverHeight => Math.Max(80, wall.ActualHeight * 0.56);
    private double WidthOf(GameRow row) => (CoverHeight - 2 * Edge) / row.TileRatio + 2 * Edge;
    private double Pitch => CoverHeight + TitleRoom + 22;

    // The current shelf in the middle of the wall, with the one before and the one after.
    private void Build(bool animate)
    {
        if (wall.ActualHeight < 1 || shelves.Count == 0) return;
        foreach (var far in drawn.Keys.Where(index => Math.Abs(index - shelf) > 2).ToList())
        {
            rows.Children.Remove(drawn[far].Place);
            drawn.Remove(far);
        }
        for (var index = Math.Max(0, shelf - 1); index <= Math.Min(shelves.Count - 1, shelf + 1); index++)
        {
            if (drawn.ContainsKey(index)) continue;
            var row = Draw(index);
            drawn[index] = row;
            rows.Children.Add(row.Place);
        }
        foreach (var index in drawn.Keys) Arrange(index, animate);
        Animate(climb, TranslateTransform.YProperty, 10 - shelf * Pitch, animate, 320);
    }

    private Row Draw(int index)
    {
        var strip = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
        var slide = new TranslateTransform();
        strip.RenderTransform = slide;
        foreach (var (row, position) in shelves[index].Games.Select((row, position) => (row, position)))
        {
            var cover = new Border { CornerRadius = new CornerRadius(16), Padding = new Thickness(Edge - 3), BorderThickness = new Thickness(3), Margin = new Thickness(0, 0, Gap, 0), Background = Glass(0x18), RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new ScaleTransform(1, 1), VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand, Child = new ContentControl { Focusable = false } };
            AutomationProperties.SetName(cover, row.Name);
            cover.MouseLeftButtonUp += (_, _) =>
            {
                if (index != shelf)
                {
                    places[shelves[index].Title] = row.Entry.Id;
                    Turn(index - shelf);
                }
                else if (position == game) Press(PadButton.Accept);
                else Move(position - game);
            };
            strip.Children.Add(cover);
        }
        var title = Text(shelves[index].Title, 23, "TextBrush", FontWeights.SemiBold, new Thickness(Side, 0, 0, 0));
        title.VerticalAlignment = VerticalAlignment.Top;
        // A canvas, so that a long row is not cut at the width of the screen.
        var room = new Canvas { Children = { strip }, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, TitleRoom, 0, 0) };
        return new(new Grid { Children = { title, room } }, title, strip, slide) { Chosen = PlaceIn(index) };
    }

    // The chosen one, bigger, and the row slid to have it in sight.
    private void Arrange(int index, bool animate)
    {
        var (row, here) = (drawn[index], index == shelf);
        if (here) row.Chosen = game;
        Canvas.SetTop(row.Place, index * Pitch);
        row.Place.IsHitTestVisible = index >= shelf;
        Animate(row.Place, OpacityProperty, index < shelf ? 0 : 1, animate, 200);
        row.Strip.Height = CoverHeight;
        double left = 0, centre = 0;
        // Covers further than a whole wall from the chosen one are drawn when it gets closer.
        var chosenLeft = shelves[index].Games.Take(row.Chosen).Sum(entry => WidthOf(entry) + Gap);
        for (var i = 0; i < row.Strip.Children.Count; i++)
        {
            var cover = (Border)row.Strip.Children[i];
            var entry = shelves[index].Games[i];
            cover.Width = WidthOf(entry);
            if (cover.Child is ContentControl { Content: null } empty && Math.Abs(left - chosenLeft) < 1.5 * wall.ActualWidth)
                (empty.ContentTemplate, empty.Content) = (card, entry);
            if (i == row.Chosen) centre = left + cover.Width / 2;
            left += cover.Width + Gap;
            var chosen = here && i == game;
            cover.BorderBrush = chosen ? entry.Accent : Brushes.Transparent;
            System.Windows.Controls.Panel.SetZIndex(cover, chosen ? 1 : 0);
            Animate(cover, OpacityProperty, chosen ? 1 : here ? 0.72 : 0.42, animate);
            var size = (ScaleTransform)cover.RenderTransform;
            Animate(size, ScaleTransform.ScaleXProperty, chosen ? 1.1 : 0.96, animate);
            Animate(size, ScaleTransform.ScaleYProperty, chosen ? 1.1 : 0.96, animate);
        }
        Animate(row.Title, OpacityProperty, here ? 1 : 0.55, animate);
        // Neither end of the row goes further in than the margin.
        var width = wall.ActualWidth;
        Animate(row.Slide, TranslateTransform.XProperty, left - Gap <= width - 2 * Side ? Side : Math.Clamp(width * 0.34 - centre, width - Side - left + Gap, Side), animate);
    }

    // The words of the game at once; its run and its scene, when the player stops on it.
    private async void Describe()
    {
        var turn = ++revision;
        if (Current is not { } row)
        {
            (name.Text, detail.Text) = ("Aún no hay juegos", "Sal del modo sofá y añádelos a la biblioteca.");
            run.Children.Clear();
            scenes.Children.Clear();
            described = null;
            return;
        }
        places[shelves[shelf].Title] = row.Entry.Id;
        name.Text = (row.Favorite ? "★ " : "") + row.Name;
        detail.Text = describe(row);
        if (described?.Entry.Id == row.Entry.Id) return;
        described = row;
        Say(row.Exists ? null : "El archivo de este juego ha cambiado de sitio. Localízalo desde la biblioteca.");
        run.Children.Clear();
        if (!known.ContainsKey(row.Entry.Id)) await Task.Delay(170);
        if (turn != revision) return;
        var slide = await Look(row);
        if (turn != revision || !IsLoaded) return;
        if (slide.Progress is { } progress) ShowRun(row, progress);
        ShowScene(row, slide);
    }

    private void ShowRun(GameRow row, PokemonProgress progress)
    {
        run.Children.Clear();
        RunView.Paint(PiecesOfRun, row.Game);
        run.Children.Add(Text(Facts(progress), 21, "TextBrush", FontWeights.SemiBold, new Thickness(2, 10, 0, 0)));
        if (progress.BadgeSlots > 0)
            run.Children.Add(new ItemsControl { ItemsSource = Enumerable.Range(0, progress.BadgeSlots).Select(badge => new RunView.Badge((progress.BadgeFlags >> badge & 1) != 0, false)).ToList(), ItemTemplate = (DataTemplate)PiecesOfRun["BadgePip"],
                ItemsPanel = (ItemsPanelTemplate)PiecesOfRun["WrapRow"], Focusable = false, LayoutTransform = new ScaleTransform(1.6, 1.6), Margin = new Thickness(0, 5, 0, 0), HorizontalAlignment = HorizontalAlignment.Left });
        var team = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-10, 2, 0, 0) };
        foreach (var member in progress.Team.Take(6))
        {
            var sprite = new Image { Source = EvolutionPage.Sprite(member.Species), Width = 96, Height = 96 };
            RenderOptions.SetBitmapScalingMode(sprite, BitmapScalingMode.HighQuality);
            AutomationProperties.SetName(sprite, $"{member.Name}, nivel {member.Level}");
            team.Children.Add(new StackPanel { Children = { sprite, Text($"Nv. {member.Level}", 15.5, "TextBrush", FontWeights.SemiBold, new Thickness(0, -7, 0, 0), TextAlignment.Center) } });
        }
        run.Children.Add(team);
        Motion.Enter(run, 8, 240);
    }

    public static string Facts(PokemonProgress progress)
    {
        var facts = new List<string>();
        if (progress.BadgeSlots > 0) facts.Add($"{progress.Badges} de {progress.BadgeSlots} medallas");
        if (progress.Seconds >= 60) facts.Add(AzaharRun.Duration(progress.Seconds));
        if (progress.Deaths > 0) facts.Add(progress.Deaths == 1 ? "1 caído" : $"{progress.Deaths} caídos");
        return string.Join("  ·  ", facts);
    }

    private void ShowScene(GameRow row, SofaRest.Slide slide)
    {
        if (scenes.Children.OfType<SofaBackdrop>().LastOrDefault() is { } shown && shown.Id == row.Entry.Id) return;
        var old = scenes.Children.OfType<SofaBackdrop>().ToList();
        var scene = new SofaBackdrop(row, slide.Cover);
        scenes.Children.Add(scene);
        Enliven();
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(Motion.Enabled && old.Count > 0 ? 450 : 0));
        fade.Completed += (_, _) => { foreach (var one in old) { one.Live = false; scenes.Children.Remove(one); } };
        scene.BeginAnimation(OpacityProperty, fade);
    }

    // Only the last scene moves, and none while another thing covers it.
    private void Enliven()
    {
        var last = scenes.Children.OfType<SofaBackdrop>().LastOrDefault();
        foreach (var scene in scenes.Children.OfType<SofaBackdrop>()) scene.Live = scene == last && Listening && Top is not SofaRest;
    }

    private void ShowHints()
    {
        IReadOnlyList<(PadButton, string)> hints = (kind == PadKind.Keyboard ? Top?.KeyHints : Top?.Hints) ?? (shelves.Count == 0 ? [(PadButton.Back, "Salir")]
            : [(PadButton.Accept, "Jugar"), (PadButton.Menu, "Opciones"), (PadButton.Favorite, "Favorito"), (PadButton.Down, "Cambiar de fila"), (PadButton.Search, "Buscar"), (PadButton.Back, "Salir")]);
        if (kind == shownKind && shownHints is not null && hints.SequenceEqual(shownHints)) return;
        (shownHints, shownKind) = (hints, kind);
        hintBar.Content = SofaGlyphs.Line(hints, kind);
    }

    private void ShowSide()
    {
        clock.Text = DateTime.Now.ToString("HH:mm", Spanish);
        battery.Children.Clear();
        if (GamePad.Battery() is not { } level) return;
        var low = level == 0;
        var bars = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(3) };
        for (var i = 0; i < 3; i++)
            bars.Children.Add(new Border { Width = 9, Height = 12, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(1), Background = i < Math.Max(1, level) ? low ? (Brush)FindResource("WarningBrush") : Brushes.White : Glass(0x22) });
        var pad = Text("Mando", 17, low ? "WarningBrush" : "TextBrush", margin: new Thickness(0, 0, 9, 1));
        battery.Children.Add(pad);
        battery.Children.Add(new Border { BorderBrush = Glass(0xB0), BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(4), Child = bars, VerticalAlignment = VerticalAlignment.Center });
        battery.Children.Add(new Rectangle { Width = 3, Height = 9, Fill = Glass(0xB0), RadiusX = 1, RadiusY = 1, Margin = new Thickness(1, 0, 0, 0) });
        AutomationProperties.SetName(battery, $"Batería del mando: {new[] { "casi vacía", "baja", "media", "llena" }[level]}");
    }

    private static void Animate(IAnimatable target, DependencyProperty property, double value, bool animate, int milliseconds = 230) =>
        target.BeginAnimation(property, new DoubleAnimation(value, TimeSpan.FromMilliseconds(animate && Motion.Enabled ? milliseconds : 0)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
}
