using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// What comes after each Gym Badge, over the paused game: the wheel, the cards, who rests and who enters. It stays until it is answered.
internal sealed class GymWindow : Window
{
    private const double Wide = 1120, High = 720;
    private static readonly Color Lucky = GymLook.Lucky;
    private static readonly Color[] Kind = [Color.FromRgb(0x2C, 0x86, 0x72), Color.FromRgb(0x37, 0x6F, 0xB5), Color.FromRgb(0x55, 0x86, 0x38), Color.FromRgb(0x6E, 0x57, 0xB3)];
    private static readonly Color[] Cruel = [Color.FromRgb(0x96, 0x32, 0x47), Color.FromRgb(0x74, 0x2A, 0x33), Color.FromRgb(0x86, 0x3B, 0x2A)];
    private readonly Border place = new() { Width = Wide, Height = High, Padding = new Thickness(40, 28, 40, 28) };
    private bool leaving;

    // Of the game over which it is.
    private static bool hisui;
    private static string Said(string words) => hisui ? AzaharGymRun.InHisui(words) : words;
    private static TextBlock Text(string words, double size, string brush, FontWeight? weight = null, Thickness margin = default, TextAlignment align = TextAlignment.Left) => Pieces.Text(Said(words), size, brush, weight, margin, align);

    public GymWindow(bool inHisui = false)
    {
        hisui = inHisui;
        Title = "Medalla de gimnasio";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        (Width, Height) = (Wide, High);
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        Content = new Viewbox { Child = place, Stretch = Stretch.Uniform };
        // It is in front before there is anything to ask: empty, it looks like a black screen.
        var soon = Text("Un momento…", 26, "MutedBrush", align: TextAlignment.Center);
        soon.VerticalAlignment = VerticalAlignment.Center;
        place.Child = soon;
        KeyboardNavigation.SetDirectionalNavigation(place, KeyboardNavigationMode.Contained);
        // It cannot be left without an answer, except when the game closes.
        Closing += (_, e) => e.Cancel = !leaving;
        SourceInitialized += (_, _) =>
        {
            // Out of Alt+Tab, with the round corners of Windows 11.
            var window = new WindowInteropHelper(this).Handle;
            SetWindowLong(window, -20, GetWindowLong(window, -20) | 0x80);
            var round = 2;
            _ = DwmSetWindowAttribute(window, 33, ref round, 4);
        };
    }

    // In the middle of the screen of the game, as big as it lets, and with the keyboard and the controller.
    public void ShowOver(IntPtr game)
    {
        if (!IsVisible) OverGame.Show(this, game, 0.86, Wide / High, always: true);
    }

    public void Leave()
    {
        leaving = true;
        Close();
    }

    private void Turn(UIElement page, UIElement first)
    {
        place.Child = page;
        Motion.Enter(page, 14, 220);
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => first.Focus());
    }

    private static Button Big(string words) => new() { Content = Said(words), Style = (Style)Application.Current.FindResource("PrimaryButton"), FontSize = 20, MinHeight = 56, Padding = new Thickness(30, 10, 30, 12),
        HorizontalAlignment = HorizontalAlignment.Left, IsDefault = false };

    // --- The wheel ---

    // The one on the page: it is asked about first and turns later.
    private sealed record Shown(MedalWheel Wheel, StackPanel Answer);
    private Shown? shown;

    // The light behind everything, that changes with what comes out.
    private void Shine(double x, double y, params string[] colors) => place.Background = GymLook.Glow(new Point(x, y), 0.68, 1.05, colors);

    private Grid WheelPage(int number, IReadOnlyList<AzaharGymRun.Slice> slices)
    {
        var wheel = new MedalWheel(number, slices, Said("Medalla").ToUpperInvariant());
        var side = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(46, 0, 0, 0) };
        side.Children.Add(Text($"Medalla {number}", 19, "MutedBrush", FontWeights.SemiBold));
        side.Children.Add(Text("Ruleta de medallas", 38, "TextBrush", FontWeights.SemiBold, new Thickness(0, 2, 0, 12)));
        var answer = new StackPanel { MinHeight = 300 };
        side.Children.Add(answer);
        var page = new Grid();
        page.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        page.ColumnDefinitions.Add(new ColumnDefinition());
        page.Children.Add(wheel);
        Grid.SetColumn(side, 1);
        page.Children.Add(side);
        Shine(0.29, 0.5, "#3A3566", "#20213C", "#17182A");
        shown = new Shown(wheel, answer);
        return page;
    }

    // What each colour of the wheel means.
    private static StackPanel Key(IReadOnlyList<AzaharGymRun.Slice> slices)
    {
        var key = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 26) };
        foreach (var (words, color, there) in new[] { ("Premio", "#38A38B", slices.Any(slice => slice.Good)), ("Disgusto", "#A83A52", slices.Any(slice => !slice.Good)), ("El gordo", "#FFE08A", slices.Any(slice => slice.Prize == GymPrize.MasterBall)) })
            if (there)
            {
                key.Children.Add(new Border { Width = 15, Height = 15, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(GymLook.Of(color)), Margin = new Thickness(0, 2, 8, 0), VerticalAlignment = VerticalAlignment.Center });
                key.Children.Add(Text(words, 16, "TextBrush", margin: new Thickness(0, 0, 22, 0)));
            }
        return key;
    }

    // Whether to turn it or let it pass.
    public Task<bool> Offer(AzaharGymRun.Offer offer)
    {
        var done = new TaskCompletionSource<bool>();
        var page = WheelPage(offer.Number, offer.Slices);
        var words = offer.Pass ? "Puede tocarte un premio… o un disgusto. Tú decides si la giras o la dejas pasar."
            : "Ya la giraste con esta medalla: vuelve a salir lo mismo.";
        shown!.Answer.Children.Add(Text(words, 20, "MutedBrush", margin: new Thickness(0, 0, 0, 18)));
        shown.Answer.Children.Add(Key(offer.Slices));
        var go = Big("_Girar la ruleta");
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { go } };
        void Answer(bool turn)
        {
            buttons.IsEnabled = false;
            Sounds.Play(turn ? Sounds.Kind.Choose : Sounds.Kind.Back);
            done.TrySetResult(turn);
        }
        go.Click += (_, _) => Answer(true);
        if (offer.Pass)
        {
            var pass = new Button { Content = "_Pasar", Style = (Style)Application.Current.FindResource("QuietButton"), FontSize = 20, MinHeight = 56, Padding = new Thickness(30, 10, 30, 12), Margin = new Thickness(14, 0, 0, 0), Background = Glass(0x1C) };
            pass.Click += (_, _) => Answer(false);
            buttons.Children.Add(pass);
        }
        shown.Answer.Children.Add(buttons);
        Turn(page, go);
        return done.Task;
    }

    public async Task Spin(AzaharGymRun.Spin spin)
    {
        // Without a pause the window was closed after the question, and this is another one.
        if (shown is null || !shown.Wheel.Slices.SequenceEqual(spin.Slices)) place.Child = WheelPage(spin.Number, spin.Slices);
        var (wheel, answer) = shown!;
        shown = null;
        await wheel.Stop(spin.Slices.ToList().IndexOf(spin.Chosen));
        Shine(0.29, 0.5, spin.Chosen.Prize == GymPrize.MasterBall ? ["#7A5B1C", "#3A2F2C", "#17182A"] : spin.Outcome.Good ? ["#23695C", "#1D3140", "#17182A"] : ["#702A40", "#2F1F38", "#17182A"]);
        var done = new TaskCompletionSource();
        answer.Children.Clear();
        var next = Big(spin.Next switch { AzaharGymRun.Next.Cards => "_Ver las cartas", AzaharGymRun.Next.Team => "_Elegir el equipo", AzaharGymRun.Next.Medal => "_Siguiente medalla", _ => "_Seguir jugando" });
        next.Click += (_, _) => done.TrySetResult();
        answer.Children.Add(Result(spin));
        answer.Children.Add(next);
        Motion.Enter(answer, 12, 260);
        Sounds.Play(spin.Outcome.Good ? Sounds.Kind.Medal : Sounds.Kind.Back);
        next.Focus();
        await done.Task;
    }

    private static StackPanel Result(AzaharGymRun.Spin spin)
    {
        var outcome = spin.Outcome;
        var medal = GymLook.Medal(spin.Chosen.Prize, outcome, 128);
        (medal.HorizontalAlignment, medal.Margin) = (HorizontalAlignment.Left, new Thickness(4, 0, 0, 16));
        var kind = Text(spin.Chosen.Prize == GymPrize.MasterBall ? "¡El gordo!" : outcome.Good ? "Te ha tocado un premio" : "Te ha tocado un disgusto", 17, "TextBrush", FontWeights.Bold);
        kind.Foreground = new SolidColorBrush(spin.Chosen.Prize == GymPrize.MasterBall ? GymLook.Star : GymLook.Of(outcome.Good ? "#8FE6CB" : "#FF9DB0"));
        var words = Text(outcome.Title, 30, "TextBrush", FontWeights.SemiBold);
        AutomationProperties.SetLiveSetting(words, AutomationLiveSetting.Assertive);
        return new StackPanel { Margin = new Thickness(0, 0, 0, 24), Children = { medal, kind, words, Text(outcome.Detail, 19, "MutedBrush", margin: new Thickness(0, 6, 0, 0)) } };
    }

    // --- The cards ---

    // Those already face up, that stay so when the player comes back from choosing an ability.
    private (int Number, HashSet<GymPrize> Goods) seen = (0, []);

    // They come face down: the first press turns one over, the second one marks it and another button keeps it, so that a button pressed while walking chooses nothing. Null: they pass.
    public Task<int?> Deal(AzaharGymRun.Hand hand)
    {
        var done = new TaskCompletionSource<int?>();
        int? marked = null;
        if (seen.Number != hand.Number) seen = (hand.Number, []);
        var page = new Grid();
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition());
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var tip = Text("", 17.5, "MutedBrush", align: TextAlignment.Center);
        AutomationProperties.SetLiveSetting(tip, AutomationLiveSetting.Polite);
        page.Children.Add(new StackPanel
        {
            Children =
            {
                Text($"Medalla {hand.Number} · Cartas de medalla", 17, "MutedBrush", FontWeights.SemiBold, align: TextAlignment.Center),
                Text(hand.Cards.Count > 1 ? "Elige una carta" : "Solo hay una carta", 32, "TextBrush", FontWeights.SemiBold, new Thickness(0, 0, 0, 1), TextAlignment.Center), tip,
            },
        });

        var keep = Big("_Quedarme con esta");
        var pass = new Button { Content = hand.Cards.Count > 1 ? "_Dejarlas pasar" : "_Dejarla pasar", Style = (Style)Application.Current.FindResource("QuietButton"), FontSize = 20, MinHeight = 56, Padding = new Thickness(30, 10, 30, 12), Margin = new Thickness(14, 0, 0, 0), Background = Glass(0x1C) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { keep } };
        if (hand.Pass) buttons.Children.Add(pass);

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        var cards = hand.Cards.Select((card, index) => new MedalCard(index + 1, card, seen.Goods.Contains(card.Good), hand.Cards.Count)).ToList();
        void Refresh()
        {
            for (int i = 0; i < cards.Count; i++) cards[i].Mark(marked == i, marked is not null && marked != i);
            keep.IsEnabled = marked is not null;
            int hidden = cards.Count(card => !card.Seen);
            tip.Text = hidden == cards.Count ? (hidden > 1 ? "Pulsa una carta para darle la vuelta." : "Púlsala para darle la vuelta.")
                : hidden > 0 ? "Pulsa otra para descubrirla, o una ya descubierta para elegirla."
                : !hand.Pass ? "Esta vez no puedes dejarlas pasar: elige " + (hand.Cards.Count > 1 ? "una." : "la que hay.")
                : hand.Cards.All(card => card.Bad == GymPrize.Spared) ? "Tu Escudo te libra de los castigos: solo ganas."
                : "Ganas lo de arriba y pierdes lo de abajo. Más estrellas, más en juego.";
        }
        for (int i = 0; i < cards.Count; i++)
        {
            int which = i;
            cards[i].Click += (_, _) =>
            {
                if (!cards[which].Seen)
                {
                    cards[which].Uncover();
                    seen.Goods.Add(hand.Cards[which].Good);
                    Refresh();
                    return;
                }
                marked = which;
                Sounds.Play(Sounds.Kind.Choose);
                Refresh();
                keep.Focus();
            };
            row.Children.Add(cards[i]);
        }
        void Answer(int? which)
        {
            page.IsEnabled = false;
            Sounds.Play(which is null ? Sounds.Kind.Back : Sounds.Kind.Medal);
            done.TrySetResult(which);
        }
        keep.Click += (_, _) => { if (marked is not null) Answer(marked); };
        pass.Click += (_, _) => Answer(null);
        Refresh();
        Shine(0.5, 0.45, "#34305C", "#1F203A", "#17182A");
        // Five do not fit at their size.
        var table = new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = row };
        Grid.SetRow(table, 1);
        Grid.SetRow(buttons, 2);
        page.Children.Add(table);
        page.Children.Add(buttons);
        Turn(page, cards[0]);
        return done.Task;
    }

    // Everyone who can change, with what they have now and each ability of their species. Null: back to the cards.
    public Task<AzaharGymRun.Talent?> PickAbility(AzaharGymRun.Talents talents)
    {
        var done = new TaskCompletionSource<AzaharGymRun.Talent?>();
        AzaharGymRun.Talent? marked = null;
        var page = new Grid();
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition());
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.Children.Add(new StackPanel
        {
            Margin = new Thickness(0, 0, 0, 10),
            Children =
            {
                Text($"Medalla {talents.Number} · Cartas de medalla", 17, "MutedBrush", FontWeights.SemiBold),
                Text(talents.Good switch { GymPrize.AbilityCapsule => "Cápsula Habilidad: ¿para quién?", GymPrize.AbilityPatch => "Parche Habilidad: ¿para quién?", _ => "Elige una habilidad" }, 32, "TextBrush", FontWeights.SemiBold, new Thickness(0, 1, 0, 3)),
                Text("Solo cambia la de uno. Si vuelves a las cartas, no pasa nada.", 17.5, "MutedBrush"),
            },
        });

        var keep = Big("_Cambiar la habilidad");
        keep.IsEnabled = false;
        var back = new Button { Content = "_Volver a las cartas", Style = (Style)Application.Current.FindResource("QuietButton"), FontSize = 20, MinHeight = 56, Padding = new Thickness(30, 10, 30, 12), Margin = new Thickness(14, 0, 0, 0), Background = Glass(0x1C) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0), Children = { keep, back } };

        static string About(int ability) => EvolutionPage.AbilityTexts.GetValueOrDefault(ability, "");
        var options = new List<(Button Button, AzaharGymRun.Talent Talent, string Who)>();
        void Refresh()
        {
            foreach (var (button, talent, who) in options)
            {
                bool chosen = marked == talent;
                button.Background = chosen ? new SolidColorBrush(Color.FromArgb(0x78, Kind[0].R, Kind[0].G, Kind[0].B)) : Glass(0x12);
                button.BorderBrush = chosen ? new SolidColorBrush(Lucky) : Brushes.Transparent;
                AutomationProperties.SetName(button, $"{who}: {talent.Ability.Name}. {About(talent.Ability.Id)}" + (chosen ? " Elegida." : ""));
            }
            keep.IsEnabled = marked is not null;
        }
        var list = new StackPanel();
        foreach (var one in talents.Team)
        {
            var image = new Image { Source = EvolutionPage.Sprite(one.Member.Species), Width = 64, Height = 64, Margin = new Thickness(0, 0, 12, 0) };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            DockPanel.SetDock(image, Dock.Left);
            var now = Text(About(one.Now.Id), 13, "MutedBrush");
            var who = new DockPanel { Width = 390, Margin = new Thickness(6, 0, 10, 0), Children = { image, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Line(one.Member.Name, 18, "TextBrush", FontWeights.SemiBold), Text($"Ahora: {one.Now.Name}", 15, "TextBrush"), now } } } };
            DockPanel.SetDock(who, Dock.Left);
            var others = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Columns = talents.Team.Max(able => able.Others.Count) };
            foreach (var ability in one.Others)
            {
                var talent = new AzaharGymRun.Talent(one.Member.Constant, one.Member.Pid, ability);
                var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Line(ability.Name + (ability.Number == 4 ? " (oculta)" : ""), 17, "TextBrush", FontWeights.SemiBold), Text(About(ability.Id), 13, "MutedBrush") } };
                var button = new Button { Style = (Style)Application.Current.FindResource("QuietButton"), BorderThickness = new Thickness(2), Padding = new Thickness(12, 6, 12, 8), Margin = new Thickness(4, 0, 4, 0), MinHeight = 74, Content = words };
                button.SizeChanged += (_, e) => words.Width = Math.Max(0, e.NewSize.Width - 28);
                button.Click += (_, _) =>
                {
                    marked = talent;
                    Sounds.Play(Sounds.Kind.Choose);
                    Refresh();
                    keep.Focus();
                };
                options.Add((button, talent, one.Member.Name));
                others.Children.Add(button);
            }
            list.Children.Add(new DockPanel { Margin = new Thickness(0, 0, 8, 5), Children = { who, others } });
        }
        var view = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        void Answer(AzaharGymRun.Talent? talent)
        {
            page.IsEnabled = false;
            Sounds.Play(talent is null ? Sounds.Kind.Back : Sounds.Kind.Medal);
            done.TrySetResult(talent);
        }
        keep.Click += (_, _) => { if (marked is not null) Answer(marked); };
        back.Click += (_, _) => Answer(null);
        Refresh();
        Grid.SetRow(view, 1);
        Grid.SetRow(buttons, 2);
        page.Children.Add(view);
        page.Children.Add(buttons);
        Turn(page, options[0].Button);
        return done.Task;
    }

    // Whatever a card lets the player choose: somebody, an object, a move… Null: back.
    public Task<string?> Choose(AzaharGymRun.Question question)
    {
        var done = new TaskCompletionSource<string?>();
        AzaharGymRun.Tile? marked = null;
        var page = new Grid();
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition());
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.Children.Add(new StackPanel
        {
            Margin = new Thickness(0, 0, 0, 14),
            Children =
            {
                Text(question.Heading ?? $"Medalla {question.Number} · Cartas de medalla", 17, "MutedBrush", FontWeights.SemiBold),
                Text(question.Title, 32, "TextBrush", FontWeights.SemiBold, new Thickness(0, 1, 0, 3)), Text(question.Note, 17.5, "MutedBrush"),
            },
        });
        var keep = Big("_Elegir");
        var back = new Button { Content = question.Leave ?? (question.Step > 1 ? "_Volver" : "_Volver a las cartas"), Style = (Style)Application.Current.FindResource("QuietButton"), FontSize = 20, MinHeight = 56, Padding = new Thickness(30, 10, 30, 12), Margin = new Thickness(14, 0, 0, 0), Background = Glass(0x1C) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0), Children = { keep, back } };

        var tone = question.Prize == GymPrize.DeathPick ? Cruel[0] : Kind[0];
        var options = new List<(Button Button, AzaharGymRun.Tile Tile)>();
        void Refresh()
        {
            foreach (var (button, tile) in options)
            {
                bool chosen = marked == tile;
                button.Background = chosen ? new SolidColorBrush(Color.FromArgb(0x78, tone.R, tone.G, tone.B)) : Glass(0x12);
                button.BorderBrush = chosen ? new SolidColorBrush(Lucky) : Brushes.Transparent;
                AutomationProperties.SetName(button, $"{tile.Title}. {tile.Detail}" + (chosen ? " Elegido." : ""));
            }
            keep.IsEnabled = marked is not null;
        }
        var list = new System.Windows.Controls.Primitives.UniformGrid { Columns = question.Tiles.Count > 6 ? 3 : 2, VerticalAlignment = VerticalAlignment.Top };
        foreach (var tile in question.Tiles)
        {
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Text(tile.Title, 18, "TextBrush", FontWeights.SemiBold), Text(tile.Detail, 14, "MutedBrush") } };
            var inside = new DockPanel { Children = { words } };
            if (tile.Species > 0)
            {
                var image = new Image { Source = EvolutionPage.Sprite(tile.Species), Width = 72, Height = 72, Margin = new Thickness(0, 0, 12, 0) };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                DockPanel.SetDock(image, Dock.Left);
                inside.Children.Insert(0, image);
            }
            var button = new Button { Style = (Style)Application.Current.FindResource("QuietButton"), BorderThickness = new Thickness(2), Padding = new Thickness(14, 8, 14, 10), Margin = new Thickness(4), MinHeight = 78, HorizontalAlignment = HorizontalAlignment.Stretch, Content = inside };
            // The template of the buttons centres what they hold.
            button.SizeChanged += (_, e) => inside.Width = Math.Max(0, e.NewSize.Width - 32);
            button.Click += (_, _) =>
            {
                marked = tile;
                Sounds.Play(Sounds.Kind.Choose);
                Refresh();
                keep.Focus();
            };
            options.Add((button, tile));
            list.Children.Add(button);
        }
        var view = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        void Answer(string? key)
        {
            page.IsEnabled = false;
            Sounds.Play(key is null ? Sounds.Kind.Back : Sounds.Kind.Medal);
            done.TrySetResult(key);
        }
        keep.Click += (_, _) => { if (marked is not null) Answer(marked.Key); };
        back.Click += (_, _) => Answer(null);
        Refresh();
        Shine(0.5, 0.45, "#34305C", "#1F203A", "#17182A");
        Grid.SetRow(view, 1);
        Grid.SetRow(buttons, 2);
        page.Children.Add(view);
        page.Children.Add(buttons);
        Turn(page, options[0].Button);
        return done.Task;
    }

    // --- Who rests and who enters ---

    // How many of the boxes are put on the page each time.
    private const int Together = 20;

    // Somebody came back too early and nobody could take their place.
    public Task SentBack(IReadOnlyList<AzaharGymRun.Rest> gone)
    {
        var many = gone.Count > 1;
        return Tell("Descanso obligatorio", $"{string.Join(" y ", gone.Select(one => one.Name))} no puede{(many ? "n" : "")} luchar" + (gone.All(one => one.Dead) ? "" : " todavía"),
            [many ? "Han vuelto a las cajas." : "Ha vuelto a las cajas.", .. gone.Select(one => one.Dead ? $"{one.Name} murió y no puede volver." : $"{one.Name} podrá volver " + (one.Until > 8 ? "cuando seas Campeón." : $"con la medalla {one.Until}."))],
            [.. gone.Select(one => one.Species)]);
    }

    // Something that has happened, until the player has read it.
    public Task Tell(string title, string words, IReadOnlyList<int> species) => Tell("", title, [words], species);

    private Task Tell(string heading, string titled, IReadOnlyList<string> lines, IReadOnlyList<int> species)
    {
        var done = new TaskCompletionSource();
        var faces = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 14) };
        foreach (var one in species)
        {
            var image = new Image { Source = EvolutionPage.Sprite(one), Width = 128, Height = 128, Margin = new Thickness(6, 0, 6, 0) };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            faces.Children.Add(image);
        }
        var title = Text(titled, 34, "TextBrush", FontWeights.SemiBold, new Thickness(0, 2, 0, 8), TextAlignment.Center);
        AutomationProperties.SetLiveSetting(title, AutomationLiveSetting.Assertive);
        var go = Big("_Seguir jugando");
        (go.HorizontalAlignment, go.Margin) = (HorizontalAlignment.Center, new Thickness(0, 26, 0, 0));
        go.Click += (_, _) =>
        {
            go.IsEnabled = false;
            Sounds.Play(Sounds.Kind.Choose);
            done.TrySetResult();
        };
        var page = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { faces } };
        if (heading.Length > 0) page.Children.Add(Text(heading, 17, "MutedBrush", FontWeights.SemiBold, align: TextAlignment.Center));
        page.Children.Add(title);
        foreach (var line in lines) page.Children.Add(Text(line, 20, "MutedBrush", align: TextAlignment.Center));
        page.Children.Add(go);
        Shine(0.5, 0.4, "#34305C", "#1F203A", "#17182A");
        Turn(page, go);
        return done.Task;
    }

    public Task<IReadOnlyList<AzaharGymRun.Choice>> Rotate(AzaharGymRun.Plan plan)
    {
        var done = new TaskCompletionSource<IReadOnlyList<AzaharGymRun.Choice>>();
        var (leave, enter) = (new List<int>(plan.Forced), new List<int>());
        var (out1, in1) = (new Dictionary<int, Button>(), new Dictionary<int, Button>());
        var many = plan.Count > 1;

        var page = new Grid();
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition());
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(402) });
        page.ColumnDefinitions.Add(new ColumnDefinition());

        var until = plan.Until > 8 ? "hasta que seas Campeón" : $"hasta la medalla {plan.Until}";
        var back = plan.Forced.Select(slot => plan.Team.First(member => member.Index == slot).Name).ToList();
        var title = plan.OnlyForced ? "Todavía descansa" + (many ? "n" : "") : many ? "Cambia a dos de tu equipo" : "Cambia a uno de tu equipo";
        var words = back.Count > 0
            ? $"{string.Join(" y ", back)} no puede{(back.Count > 1 ? "n" : "")} luchar todavía. " + (plan.OnlyForced ? "Elige quién entra en su lugar." : "Elige también quién más sale y quiénes entran.")
            : $"{(many ? "Descansarán" : "Descansará")} {until}. Elige quién sale y quién entra en su lugar.";
        var head = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        head.Children.Add(Text(plan.Number > 0 ? $"Medalla {plan.Number} · Equipo rotatorio" : "Descanso obligatorio", 17, "MutedBrush", FontWeights.SemiBold));
        head.Children.Add(Text(title, 32, "TextBrush", FontWeights.SemiBold, new Thickness(0, 1, 0, 3)));
        head.Children.Add(Text(words, 17.5, "MutedBrush"));
        Grid.SetColumnSpan(head, 2);
        page.Children.Add(head);

        var outTitle = Text("", 18, "TextBrush", FontWeights.SemiBold, new Thickness(4, 0, 0, 8));
        var inTitle = Text("", 18, "TextBrush", FontWeights.SemiBold, new Thickness(4, 0, 0, 8));
        var summary = Text("", 17, "MutedBrush");
        summary.VerticalAlignment = VerticalAlignment.Center;
        var confirm = Big("_Confirmar el cambio");
        confirm.HorizontalAlignment = HorizontalAlignment.Right;

        void Refresh()
        {
            outTitle.Text = $"Salen: {leave.Count} de {plan.Count}";
            inTitle.Text = $"Entran: {enter.Count} de {plan.Count}";
            foreach (var (index, card) in out1) Mark(card, plan.Team.First(member => member.Index == index), leave.Contains(index), Cruel[0], plan.Forced.Contains(index) ? "Tiene que salir" : "Sale");
            foreach (var (index, card) in in1) Mark(card, plan.Entering[index], enter.Contains(index), Kind[0], "Entra");
            var ready = leave.Count == plan.Count && enter.Count == plan.Count;
            confirm.IsEnabled = ready;
            summary.Text = ready ? string.Join("     ", leave.Select((slot, i) => $"{plan.Team.First(member => member.Index == slot).Name}  →  {plan.Entering[enter[i]].Name}"))
                : Resting(plan);
        }

        // One more than what fits takes the place of the first that was chosen.
        void Pick(List<int> chosen, int index, int fixedOnes)
        {
            if (chosen.IndexOf(index) is >= 0 and var at)
            {
                if (at < fixedOnes) return;
                chosen.RemoveAt(at);
            }
            else
            {
                if (chosen.Count == plan.Count)
                {
                    if (fixedOnes == plan.Count) return;
                    chosen.RemoveAt(fixedOnes);
                }
                chosen.Add(index);
            }
            Sounds.Play(Sounds.Kind.Choose);
            Refresh();
        }

        var team = new StackPanel();
        foreach (var member in plan.Team)
        {
            var card = Card(member);
            card.IsEnabled = !plan.OnlyForced || plan.Forced.Contains(member.Index);
            card.Click += (_, _) => Pick(leave, member.Index, plan.Forced.Count);
            out1[member.Index] = card;
            team.Children.Add(card);
        }
        var boxes = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, VerticalAlignment = VerticalAlignment.Top };
        // Hundreds of them at once would leave the window blank for seconds: the first ones now and the rest while it is already in front.
        void Bring(int from)
        {
            foreach (var one in plan.Entering.Skip(from).Take(Together))
            {
                var card = Card(one);
                card.Click += (_, _) => Pick(enter, one.Index, 0);
                Mark(card, one, false, Kind[0], "Entra");
                in1[one.Index] = card;
                boxes.Children.Add(card);
            }
            if (from + Together < plan.Entering.Count)
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => { if (!done.Task.IsCompleted && !leaving) Bring(from + Together); });
        }
        Bring(0);
        UIElement Side(UIElement heading, UIElement body, double left)
        {
            var view = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
            DockPanel.SetDock(heading, Dock.Top);
            return new DockPanel { Margin = new Thickness(left, 0, 0, 0), Children = { heading, view } };
        }
        var leftSide = Side(outTitle, team, 0);
        var rightSide = Side(inTitle, boxes, 22);
        Grid.SetRow(leftSide, 1);
        Grid.SetRow(rightSide, 1);
        Grid.SetColumn(rightSide, 1);
        page.Children.Add(leftSide);
        page.Children.Add(rightSide);

        DockPanel.SetDock(confirm, Dock.Right);
        var foot = new DockPanel { Margin = new Thickness(0, 14, 0, 0), Children = { confirm, summary } };
        Grid.SetRow(foot, 2);
        Grid.SetColumnSpan(foot, 2);
        page.Children.Add(foot);
        confirm.Click += (_, _) =>
        {
            if (leave.Count != plan.Count || enter.Count != plan.Count) return;
            confirm.IsEnabled = false;
            Sounds.Play(Sounds.Kind.Launch);
            done.TrySetResult([.. leave.Select((slot, i) => new AzaharGymRun.Choice(slot, enter[i]))]);
        };
        Refresh();
        Turn(page, plan.OnlyForced ? in1[0] : out1.First(one => !plan.Forced.Contains(one.Key)).Value);
        return done.Task;
    }

    private static string Resting(AzaharGymRun.Plan plan)
    {
        var alive = plan.Resting.Where(rest => !rest.Dead).ToList();
        return alive.Count == 0 ? "" : Said("Ya descansan: " + string.Join(", ", alive.Select(rest => $"{rest.Name} ({(rest.Until > 8 ? "Campeón" : $"medalla {rest.Until}")})")) + ".");
    }

    private static Button Card(AzaharGymRun.Candidate one)
    {
        var image = new Image { Source = EvolutionPage.Sprite(one.Species), Width = 56, Height = 56, Margin = new Thickness(0, -3, 10, -3) };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        DockPanel.SetDock(image, Dock.Left);
        var name = Line(one.Name, 17, "TextBrush", FontWeights.SemiBold);
        var level = Text($"Nv. {one.Level}", 15, "MutedBrush", margin: new Thickness(8, 1, 0, 0));
        DockPanel.SetDock(level, Dock.Right);
        var sex = one.Gender switch { 0 => " ♂", 1 => " ♀", _ => "" } + (one.Shiny ? " ★" : "");
        var kind = Line((one.Name == one.SpeciesName ? "" : one.SpeciesName + " · ") + one.Place + sex + (one.Item.Length > 0 ? $" · {one.Item}" : ""), 13, "MutedBrush");
        var moves = Line(one.Moves, 13, "MutedBrush");
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new DockPanel { Children = { level, name } }, kind, moves } };
        var card = new Button { Style = (Style)Application.Current.FindResource("QuietButton"), BorderThickness = new Thickness(2), Padding = new Thickness(10, 3, 14, 5), Margin = new Thickness(4, 2, 4, 2), HorizontalAlignment = HorizontalAlignment.Stretch,
            Content = new DockPanel { Children = { image, words } } };
        // The template of the buttons centres what they hold.
        card.SizeChanged += (_, e) => ((FrameworkElement)card.Content).Width = Math.Max(0, e.NewSize.Width - 28);
        return card;
    }

    private static void Mark(Button card, AzaharGymRun.Candidate one, bool chosen, Color tone, string words)
    {
        card.Background = chosen ? new SolidColorBrush(Color.FromArgb(0x78, tone.R, tone.G, tone.B)) : Glass(0x12);
        card.BorderBrush = chosen ? new SolidColorBrush(Color.FromRgb((byte)Math.Min(255, tone.R * 1.5), (byte)Math.Min(255, tone.G * 1.5), (byte)Math.Min(255, tone.B * 1.5))) : Brushes.Transparent;
        AutomationProperties.SetName(card, $"{one.Name}, nivel {one.Level}" + (chosen ? ". " + words : ""));
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr window, int index, int value);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int what, ref int value, int size);
}
