using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// Where the app opens: the last game, how its run goes, the week, and the other games played lately.
internal sealed class HomePage : UserControl
{
    internal Button? PlayLast { get; private set; }

    // Last: the game played last. Run and View: of the last Pokémon game (Playing), which may be another one.
    public sealed record Data(GameRow Last, string Played, double Hours, GameRow? Playing, AzaharRun? Run, RunView? View, IReadOnlyList<PlayTime.Session> Sessions, IReadOnlyList<GameRow> Recent)
    {
        // Null: the cards could not be read, or there is nothing yet to show.
        public CardAlbum.State? Cards { get; init; }
    }

    private const int FewPlaces = 9;
    private readonly DataTemplate cover;
    private readonly bool canChange;
    private readonly StackPanel body = new() { Margin = new Thickness(0, 0, 8, 6) };
    private readonly LegendBox legend = new() { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 8, 0) };
    private readonly Image art = new();
    private readonly LegendPlayer player;
    private GameStage? stage;
    private GameLook? look;
    private Border? hero;
    private Horizon? skyline;
    private Walker? walker;
    private bool live;
    private Grid? overview;

    public HomePage(ResourceDictionary templates, DataTemplate cover, bool canChange)
    {
        (this.cover, this.canChange) = (cover, canChange);
        Resources = templates;
        AutomationProperties.SetName(this, "Inicio");
        legend.Child = art;
        player = new LegendPlayer(art);
        Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        SizeChanged += (_, _) => Fit();
    }

    public event Action<GameRow>? PlayRequested;
    public event Action<GameRow>? RunRequested;
    public event Action<GameRow>? GameRequested;
    // Out of "Seguir jugando".
    public event Action<GameRow>? AsideRequested;
    // The game, and the highest level of its team.
    public event Action<GameRow, int?>? CatchRequested;
    public event Action? HallRequested;
    public event Action? StatisticsRequested;
    public event Action? DexRequested;
    public event Action? CardsRequested;
    public event Action? TournamentRequested;
    public event Action? AchievementsRequested;
    // One of the showcase, or the album to choose another.
    public event Action<CardAlbum.Shown>? CardRequested;
    public event Action? AlbumRequested;

    // Only while it can be seen.
    public bool Live
    {
        set
        {
            live = value;
            if (walker is not null) walker.Live = value;
            if (stage is not null) stage.Live = value && look is not null;
            if (skyline is not null) skyline.Live = value;
            if (value && look is { IsPixelArt: false }) player.Play(look);
            else player.Stop();
        }
    }

    public void Show(Data data, ImageSource picture)
    {
        look = data.Last.Game;
        RunView.Paint(Resources, look);
        body.Children.Clear();
        body.Children.Add(Greeting());
        hero = Hero(data, picture);
        walker = null;
        if (Worn.Of(AspectKind.Paseo) is { } friend)
        {
            // Over the edge of the hero.
            body.Children.Add(walker = new Walker(friend) { Calls = true, Height = 74, Margin = new Thickness(16, -20, 16, -hero.Margin.Top), Live = live });
            System.Windows.Controls.Panel.SetZIndex(walker, 1);
        }
        body.Children.Add(hero);

        var panels = new CardsPanel { MinimumCard = 270, MaximumCard = 900, MaximumColumns = 3, Margin = new Thickness(-4, 8, -4, 0) };
        var week = new StackPanel();
        week.Children.Add(Title("Tu semana"));
        if (data.Sessions.Count > 0) week.Children.Add(Week(data.Sessions, 122));
        else week.Children.Add(Text("La app cuenta el tiempo de cada juego que abras desde aquí. Aún no hay nada apuntado.", 13, "MutedBrush"));
        var activity = Panel(week);
        if (data is { Playing: { } playing, View: { } view, Run: { } run })
        {
            panels.Children.Add(activity);
            panels.Children.Add(Challenges(playing, view, data.Last));
            if (playing.Game?.IsArceus != true) panels.Children.Add(Places(playing, view, run, data.Last));
        }
        overview = null;
        if (panels.Children.Count > 0)
        {
            body.Children.Add(panels);
            if (data.Cards is { } cards)
            {
                var showcase = Showcase(cards);
                // In line with the hero and the panels.
                showcase.Margin = new Thickness(0, 4, 0, 4);
                body.Children.Add(showcase);
            }
        }
        else
        {
            overview = new Grid { Margin = new Thickness(-4,8,-4,0),
                ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition() },
                RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = GridLength.Auto } } };
            overview.Children.Add(activity);
            if (data.Cards is { } cards) overview.Children.Add(Showcase(cards));
            body.Children.Add(overview);
        }

        if (data.Recent.Count > 0)
        {
            body.Children.Add(Heading("Jugado hace poco", 16));
            var games = new CardsPanel { MinimumCard = 128, MaximumCard = 176, MaximumColumns = 6, Margin = new Thickness(-4, 0, -4, 0) };
            foreach (var row in data.Recent)
            {
                var item = Recent(row);
                Motion.Rise(item,games.Children.Count,14);
                games.Children.Add(item);
            }
            body.Children.Add(games);
        }
        Fit();
    }

    // The favourite cards of the player, and room for those that are still to be chosen.
    private Border Showcase(CardAlbum.State now)
    {
        var chosen = now.Showcase();
        var all = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        all.Children.Add(Title("Tu vitrina"));
        if (chosen.Count == 0) all.Children.Add(Text($"Elige hasta {CardAlbum.ShowcaseSize} cromos de tu álbum y se verán aquí.", 13, "MutedBrush", margin: new Thickness(0, 0, 0, 6)));
        var row = new CardsPanel { MinimumCard = 58, MaximumCard = 158, MaximumColumns = CardAlbum.ShowcaseSize };
        for (var i = 0; i < CardAlbum.ShowcaseSize; i++)
        {
            var card = i < chosen.Count ? chosen[i] : null;
            var place = new Button { Style = (Style)Application.Current.FindResource("QuietButton"), Padding = new Thickness(4), Margin = new Thickness(1), HorizontalContentAlignment = HorizontalAlignment.Stretch, Cursor = System.Windows.Input.Cursors.Hand };
            FrameworkElement inside;
            if (card is not null)
            {
                inside = CardFace.Of(card, now, alive: true)!;
                var memory = now.Recuerdos.FirstOrDefault(one => one.Id == card.Recuerdo);
                AutomationProperties.SetName(place, $"{(memory is { Nombre.Length: > 0 } ? $"{memory.Nombre}, " : "")}{CardFace.SpeciesName(card.Especie)}, en tu vitrina");
                place.Click += (_, _) => CardRequested?.Invoke(card);
            }
            else
            {
                inside = new Viewbox { Child = new Grid { Width = CardFace.Wide, Height = CardFace.Tall, Children =
                {
                    new System.Windows.Shapes.Rectangle { RadiusX = 11, RadiusY = 11, Margin = new Thickness(2), Stroke = Glass(0x40), StrokeThickness = 2, StrokeDashArray = [4, 3], Fill = Glass(0x0A) },
                    new TextBlock { Text = "+", FontSize = 44, Foreground = Glass(0x70), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                } } };
                place.ToolTip = "Elegir un cromo del álbum";
                AutomationProperties.SetName(place, "Hueco libre de tu vitrina. Elegir un cromo del álbum");
                place.Click += (_, _) => AlbumRequested?.Invoke();
            }
            place.Content = inside;
            // The template of the buttons centres what they hold.
            place.SizeChanged += (_, e) => inside.Width = Math.Max(0, e.NewSize.Width - 10);
            Motion.Rise(place,i);
            row.Children.Add(place);
        }
        all.Children.Add(row);
        row.Margin = new Thickness(-5,4,-5,8);
        var stats = new DockPanel { Margin = new Thickness(0,4,0,8) };
        var owned = Text($"{now.Cromos.Count.ToString("N0",Spanish)} / {PersonalDex.LastOfAll.ToString("N0",Spanish)}", 13, "MutedBrush", FontWeights.SemiBold);
        DockPanel.SetDock(owned,Dock.Right);
        stats.Children.Add(owned);
        stats.Children.Add(Text("Álbum", 13, "TextBrush", FontWeights.SemiBold));
        all.Children.Add(stats);
        all.Children.Add(Track(now.Cromos.Count,PersonalDex.LastOfAll));
        return Panel(all);
    }

    // Its cover, with a cross to take it out while the mouse is on it.
    private Grid Recent(GameRow row)
    {
        var card = Pieces.Cover(row, cover, game => GameRequested?.Invoke(game));
        var all = new Grid { VerticalAlignment = VerticalAlignment.Top, Children = { card } };
        if (!canChange) return all;
        card.ContextMenu = Menu(row);
        var cross = new Button { Content = "✕", FontSize = 12, Width = 28, Height = 28, MinWidth = 0, MinHeight = 0, Padding = new Thickness(0), Margin = new Thickness(0, 11, 11, 0), Focusable = false, Visibility = Visibility.Hidden,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x16, 0x17, 0x2A)), ToolTip = "Quitar de «Seguir jugando». El juego sigue en tu biblioteca." };
        AutomationProperties.SetName(cross, $"Quitar {row.Name} de «Seguir jugando»");
        cross.Click += (_, _) => AsideRequested?.Invoke(row);
        all.Children.Add(cross);
        all.MouseEnter += (_, _) => cross.Visibility = Visibility.Visible;
        all.MouseLeave += (_, _) => cross.Visibility = Visibility.Hidden;
        return all;
    }

    private ContextMenu Menu(GameRow row)
    {
        var menu = new ContextMenu { Style = (Style)Application.Current.FindResource("DarkMenu") };
        void Add(string words, Action<GameRow>? action)
        {
            var item = new MenuItem { Header = words };
            AutomationProperties.SetName(item, words.Replace("_", ""));
            item.Click += (_, _) => action?.Invoke(row);
            menu.Items.Add(item);
        }
        Add("_Ver en la biblioteca", game => GameRequested?.Invoke(game));
        Add("_Quitar de «Seguir jugando»", game => AsideRequested?.Invoke(game));
        menu.Opened += (_, _) => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => (menu.ItemContainerGenerator.ContainerFromIndex(0) as MenuItem)?.Focus());
        return menu;
    }

    // With the controller: that of the game that has the focus.
    public void OpenMenu()
    {
        for (var at = System.Windows.Input.Keyboard.FocusedElement as DependencyObject; at is not null && at != this; at = at is Visual ? VisualTreeHelper.GetParent(at) : null)
        {
            if (at is not FrameworkElement { ContextMenu: { } menu } place) continue;
            Sounds.Play(Sounds.Kind.Choose);
            (menu.PlacementTarget, menu.Placement) = (place, System.Windows.Controls.Primitives.PlacementMode.Bottom);
            menu.IsOpen = true;
            return;
        }
    }

    // The buttons, beside the greeting or below it when both do not fit.
    private WrapPanel? links;

    private Grid Greeting()
    {
        var hello = Text(DateTime.Now.Hour switch { >= 6 and < 13 => "Buenos días", >= 13 and < 21 => "Buenas tardes", _ => "Buenas noches" }, 27, "TextBrush", FontWeights.SemiBold);
        hello.FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");
        AutomationProperties.SetHeadingLevel(hello, AutomationHeadingLevel.Level1);
        Button Go(string words, string glyph, Action go)
        {
            var label = new StackPanel { Orientation = Orientation.Horizontal };
            label.Children.Add(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 14,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,0,7,0), Foreground = (Brush)Application.Current.FindResource("MintBrush") });
            label.Children.Add(new AccessText { Text = words, VerticalAlignment = VerticalAlignment.Center });
            var button = new Button { Content = label, Background = Glass(0x11), BorderBrush = Glass(0x20), Padding = new Thickness(10,6,10,6),
                Margin = new Thickness(6,3,0,3), VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(button, words.Replace("_",""));
            button.Click += (_, _) => go();
            return button;
        }
        links = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        if (canChange) links.Children.Add(Go("_Cromos", "\uE8B9", () => CardsRequested?.Invoke()));
        if (canChange) links.Children.Add(Go("_Logros", "\uEB95", () => AchievementsRequested?.Invoke()));
        links.Children.Add(Go("_Pokédex", "\uE82D", () => DexRequested?.Invoke()));
        links.Children.Add(Go("_Estadísticas", "\uE9D2", () => StatisticsRequested?.Invoke()));
        links.Children.Add(Go("_Salón de runs", "\uE735", () => HallRequested?.Invoke()));
        links.Children.Add(Go("_Torneo", "\uE7C1", () => TournamentRequested?.Invoke()));
        return new Grid { Margin = new Thickness(2, 0, 0, 12), RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = GridLength.Auto } }, Children = { hello, links } };
    }

    private Border Hero(Data data, ImageSource picture)
    {
        var last = data.Last;
        var own = ReferenceEquals(data.Playing, last);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(26, 20, 20, 20) };
        var resume = new StackPanel { Orientation = Orientation.Horizontal };
        resume.Children.Add(new System.Windows.Shapes.Path { Data = last.View.Icon, Fill = last.View.Accent, Stretch = Stretch.Uniform,
            Width = 21, Height = 17, Margin = new Thickness(0,0,8,0) });
        var caption = Text("SEGUIR JUGANDO", 12, "TextBrush", FontWeights.Bold);
        caption.Foreground = last.View.Accent;
        resume.Children.Add(caption);
        words.Children.Add(resume);
        var name = Text(last.Name, 34, "TextBrush", FontWeights.Bold, new Thickness(0, 5, 0, 4));
        name.FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI");
        words.Children.Add(name);
        words.Children.Add(Text(string.Join(" · ", new[] { last.View.Name, data.Played, data.Hours >= 60 ? $"{AzaharRun.Duration(data.Hours)} en la app" : "" }.Where(part => part.Length > 0)), 13, "TextBrush"));
        if (own && data is { Run: { Team.Count: > 0 } run, View: { } view })
        {
            if (view.Badges.Count > 0)
                words.Children.Add(new ItemsControl { ItemsSource = view.Badges, ItemTemplate = (DataTemplate)Resources["BadgePip"], ItemsPanel = (ItemsPanelTemplate)Resources["WrapRow"], Focusable = false, Margin = new Thickness(0, 11, 0, 0) });
            var facts = new[] { view.BadgeText, run.Seconds >= 60 ? AzaharRun.Duration(run.Seconds) : "", run.Deaths.Count switch { 0 => "", 1 => "1 caído", var dead => $"{dead} caídos" } }.Where(part => part.Length > 0);
            words.Children.Add(Text(string.Join(" · ", facts), 13, "TextBrush", FontWeights.SemiBold, new Thickness(0, 7, 0, 0)));
            var team = new WrapPanel { Margin = new Thickness(-6, 4, 0, 0) };
            foreach (var member in run.Team.Where(member => !member.Egg))
            {
                var label = $"{member.Name}, nivel {member.Level}";
                var sprite = new Image { Source = EvolutionPage.Sprite(member.Species), Width = 58, Height = 58, ToolTip = label };
                RenderOptions.SetBitmapScalingMode(sprite, BitmapScalingMode.HighQuality);
                AutomationProperties.SetName(sprite, label);
                Motion.Rise(sprite,team.Children.Count,9);
                team.Children.Add(sprite);
            }
            words.Children.Add(team);
        }
        var actions = new WrapPanel { Margin = new Thickness(0, 7, 0, 0) };
        var play = new Button { Content = "▶  _Jugar", FontSize = 15, MinHeight = 42, MinWidth = 120, Margin = new Thickness(0, 6, 9, 0), IsEnabled = last.Exists, Background = last.View.Accent, Style = (Style)Application.Current.FindResource("PrimaryButton") };
        AutomationProperties.SetName(play, $"Jugar a {last.Name}");
        PlayLast = play;
        play.Click += (_, _) => PlayRequested?.Invoke(last);
        actions.Children.Add(play);
        if (look is not null || last.HasPcRun)
        {
            var more = new Button { Content = "_Mi partida", MinHeight = 42, Background = Glass(0x2B), BorderThickness = new Thickness(0), Margin = new Thickness(0, 6, 9, 0) };
            more.Click += (_, _) => RunRequested?.Invoke(last);
            actions.Children.Add(more);
        }
        if (canChange)
        {
            var aside = new Button { Content = "_Quitar de aquí", MinHeight = 42, Background = Glass(0x2B), BorderThickness = new Thickness(0), Margin = new Thickness(0, 6, 0, 0), ToolTip = "Deja de salir en «Seguir jugando» hasta que lo vuelvas a jugar. No se borra nada." };
            AutomationProperties.SetName(aside, $"Quitar {last.Name} de «Seguir jugando»");
            aside.Click += (_, _) => AsideRequested?.Invoke(last);
            actions.Children.Add(aside);
        }
        words.Children.Add(actions);
        if (!last.Exists) words.Children.Add(Text("El archivo de este juego ha cambiado de sitio. Localízalo desde la biblioteca.", 12.5, "WarningBrush", margin: new Thickness(0, 7, 0, 0)));

        var scene = new Grid { MinHeight = 242, ClipToBounds = true, ContextMenu = canChange ? Menu(last) : null };
        skyline = new Horizon { Accent = look is null ? last.View.Accent : new SolidColorBrush(RunView.AccentOf(look)), Featured = true };
        scene.Children.Add(skyline);
        stage = look is null ? null : new GameStage { Look = look, AirOnly = true, Radius = new CornerRadius(16) };
        if (stage is not null) scene.Children.Add(stage);
        // Darker under the words.
        var shade = new LinearGradientBrush(Color.FromArgb(0xB0, 0x10, 0x11, 0x20), Color.FromArgb(0, 0x10, 0x11, 0x20), new Point(0, 0), new Point(0.72, 0));
        scene.Children.Add(new Border { CornerRadius = new CornerRadius(16), Background = shade });
        (legend.Parent as Panel)?.Children.Remove(legend);
        legend.Look = look;
        art.Source = picture;
        RenderOptions.SetBitmapScalingMode(art, look?.IsPixelArt == true ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        legend.Height = scene.MinHeight;
        // Without artwork the landscape fills the scene. The console already appears next to the title.
        if (picture is not DrawingImage || look is not null)
        {
            scene.Children.Add(legend);
        }
        // Without a limit the legend would decide how tall this is, instead of the words.
        words.SizeChanged += (_, e) => legend.Height = Math.Max(scene.MinHeight, e.NewSize.Height + words.Margin.Top + words.Margin.Bottom);
        scene.Children.Add(words);
        return new Border { CornerRadius = new CornerRadius(17), BorderThickness = new Thickness(1), BorderBrush = last.View.HeaderBorder,
            Background = last.View.HeaderBrush, ClipToBounds = true, Child = scene };
    }

    // The legend beside the words, while there is room for both.
    private void Fit()
    {
        if (hero is null || ActualWidth < 1) return;
        var width = ActualWidth - 8;
        if (links is not null)
        {
            var beside = width >= 880;
            Grid.SetRow(links, beside ? 0 : 1);
            (links.HorizontalAlignment, links.Margin) = beside ? (HorizontalAlignment.Right, default) : (HorizontalAlignment.Left, new Thickness(-8, 8, 0, 0));
        }
        if (overview is not null)
        {
            var split = width >= 715 && overview.Children.Count == 2;
            overview.ColumnDefinitions[0].Width = split ? new GridLength(.41,GridUnitType.Star) : new GridLength(1,GridUnitType.Star);
            overview.ColumnDefinitions[1].Width = split ? new GridLength(.59,GridUnitType.Star) : new GridLength(0);
            if (overview.Children.Count > 1)
            {
                Grid.SetColumn(overview.Children[1],split ? 1 : 0);
                Grid.SetRow(overview.Children[1],split ? 0 : 1);
            }
        }
        if (hero.Child is Grid deck && skyline is not null)
        {
            skyline.Opacity = width < 560 ? .32 : 1;
            deck.MinHeight = width < 560 ? 190 : 242;
        }
        legend.Visibility = width >= 560 ? Visibility.Visible : Visibility.Collapsed;
        legend.Width = Math.Clamp(width * 0.46, 200, 520);
        if (((Grid)hero.Child).Children[^1] is StackPanel words) words.MaxWidth = Math.Max(240, legend.Visibility == Visibility.Visible ? width - legend.Width - 20 : width - 50);
    }

    private Border Challenges(GameRow playing, RunView view, GameRow last)
    {
        var all = new StackPanel();
        all.Children.Add(Title("Retos en marcha", ReferenceEquals(playing, last) ? null : playing.Name));
        if (view.Challenges.Count == 0) all.Children.Add(Text("Esta partida no tiene retos. Puedes ponerle reglas, como Monotipo o Sin legendarios, y la app te avisa si las rompes.", 13, "MutedBrush"));
        foreach (var rule in view.Challenges)
        {
            var state = Text(rule.Broken ? rule.State : rule.ByHand ? "En pie, lo llevas tú" : "En pie", 12.5, rule.Broken ? "WarningBrush" : "MutedBrush");
            all.Children.Add(new StackPanel { Margin = new Thickness(0, 0, 0, 7), Children = { Text((rule.Broken ? "✕  " : "✓  ") + rule.Title, 14, "TextBrush", FontWeights.SemiBold), state } });
        }
        all.Children.Add(Open(view.Challenges.Count == 0 ? "Elegir retos" : "Ver en Mi partida", playing));
        return Panel(all);
    }

    private Border Places(GameRow playing, RunView view, AzaharRun run, GameRow last)
    {
        var all = new StackPanel();
        all.Children.Add(Title("Zonas pendientes", ReferenceEquals(playing, last) ? null : playing.Name));
        if (run.Pending.Count == 0) all.Children.Add(Text(run.Places.Count > 0 ? "Ya has gastado todas las zonas conocidas." : "Cuando guardes dentro del juego, aquí verás las zonas que aún te dan captura.", 13, "MutedBrush"));
        else
        {
            all.Children.Add(Text(run.Pending.Count == 1 ? "1 aún te da captura" : $"{run.Pending.Count} aún te dan captura", 14, "TextBrush", FontWeights.SemiBold, new Thickness(0, 0, 0, 6)));
            var names = new WrapPanel();
            foreach (var place in run.Pending.Take(FewPlaces))
                names.Children.Add(new Border { CornerRadius = new CornerRadius(7), Background = Glass(0x16), Padding = new Thickness(8, 3, 8, 4), Margin = new Thickness(0, 0, 6, 6), Child = Text(place.Name, 12.5, "TextBrush") });
            all.Children.Add(names);
        }
        var actions = new WrapPanel { Children = { Open(run.Pending.Count > FewPlaces ? "Verlas todas" : "Ver en Mi partida", playing) } };
        var ball = new Button { Content = "¿Qué _Ball lanzo?", Margin = new Thickness(0, 6, 0, 0), ToolTip = "Calculadora de captura" };
        ((Button)actions.Children[0]).Margin = new Thickness(0, 6, 8, 0);
        ((Button)actions.Children[0]).Padding = ball.Padding = new Thickness(9,7,9,7);
        ball.Click += (_, _) => CatchRequested?.Invoke(playing, run.Team.Where(member => !member.Egg).Select(member => (int?)member.Level).Max());
        actions.Children.Add(ball);
        all.Children.Add(actions);
        return Panel(all);
    }

    private static StackPanel Title(string words, string? game = null)
    {
        var title = Heading(words, 16);
        title.Margin = new Thickness(0, 0, 0, game is null ? 7 : 0);
        var symbol = words switch
        {
            "Tu semana" => "\uE787", "Tu vitrina" => "\uE8B9", "Retos en marcha" => "\uE7C1", _ => "\uE707"
        };
        var icon = new TextBlock { Text = symbol, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            Foreground = (Brush)Application.Current.FindResource("MintBrush"), FontSize = 15, Margin = new Thickness(0,4,8,0) };
        var all = new StackPanel { Children = { new StackPanel { Orientation = Orientation.Horizontal, Children = { icon,title } } } };
        if (game is not null)
        {
            var name = Line(game, 12, "MutedBrush");
            name.Margin = new Thickness(0, 0, 0, 7);
            all.Children.Add(name);
        }
        return all;
    }

    private Button Open(string words, GameRow game)
    {
        var open = new Button { Content = words, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) };
        open.Click += (_, _) => RunRequested?.Invoke(game);
        return open;
    }
}
