using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// The combat, over the whole page: the rival shows a card, the player answers with one of theirs, and the strongest stays.
internal sealed class BattleStage : Grid
{
    private readonly CardBattle battle;
    private readonly CardBattle.Rival rival;
    // Keeps the victory. Null: it could not be kept.
    private readonly Func<ProfileBalance?> win;
    private readonly Sparks behind = new(), front = new();
    private readonly Grid arena = new() { ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = new GridLength(150) }, new ColumnDefinition() } };
    private readonly Border left = new() { HorizontalAlignment = HorizontalAlignment.Right }, right = new() { HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock hint, mine, its;
    private readonly StackPanel numbers = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly List<Border> myPips = [], itsPips = [];
    private readonly List<Button> hand = [];
    private readonly System.Windows.Controls.Primitives.UniformGrid row = new() { Rows = 1, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly StackPanel foot = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly DockPanel table = new() { Margin = new Thickness(20, 16, 20, 16) };
    private bool busy = true;

    public BattleStage(CardBattle battle, Func<ProfileBalance?> win)
    {
        (this.battle, this.win, rival) = (battle, win, battle.Foe);
        var tone = CombatsView.ToneOf(rival);
        Background = new RadialGradientBrush(ConsoleIntro.Mix(tone, Color.FromRgb(0x16, 0x14, 0x2A), .62), Color.FromRgb(0x10, 0x0F, 0x20)) { RadiusX = .8, RadiusY = .85 };
        AutomationProperties.SetName(this, $"Combate contra {rival.Name}");

        var leave = new Button { Content = "_Dejarlo", IsCancel = true, Background = Glass(0x24), Foreground = Brushes.White, BorderThickness = new Thickness(0), VerticalAlignment = VerticalAlignment.Top };
        leave.Click += (_, _) => Closed?.Invoke(null);
        var score = new Grid { ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = new GridLength(44) }, new ColumnDefinition() } };
        var medal = new MedalFace(rival.Star, CardFace.ColorOf(rival.Champion ? CardRarity.Legendario : CardRarity.Epico), tone, true, rival.Champion) { Width = 44, Height = 44, Margin = new Thickness(0, 0, 10, 0) };
        score.Children.Add(Side("Tú", myPips, HorizontalAlignment.Right, null));
        var other = Side(rival.Name, itsPips, HorizontalAlignment.Left, medal);
        SetColumn(other, 2);
        score.Children.Add(other);
        var top = new Grid { Children = { score, leave } };
        leave.HorizontalAlignment = HorizontalAlignment.Left;
        DockPanel.SetDock(top, Dock.Top);
        table.Children.Add(top);

        hint = White("", 16);
        hint.TextAlignment = TextAlignment.Center;
        hint.Margin = new Thickness(0, 6, 0, 8);
        AutomationProperties.SetLiveSetting(hint, AutomationLiveSetting.Assertive);
        foot.Children.Add(hint);
        foot.Children.Add(row);
        DockPanel.SetDock(foot, Dock.Bottom);
        table.Children.Add(foot);

        (mine, its) = (White("", 34), White("", 34));
        var against = White("contra", 13);
        against.Opacity = .6;
        foreach (var word in new[] { mine, against, its }) { word.TextAlignment = TextAlignment.Center; numbers.Children.Add(word); }
        SetColumn(numbers, 1);
        SetColumn(right, 2);
        foreach (var part in new UIElement[] { left, numbers, right }) arena.Children.Add(part);
        table.Children.Add(arena);
        foreach (var layer in new UIElement[] { behind, table, front }) Children.Add(layer);

        for (var i = 0; i < battle.Mine.Count; i++)
        {
            var at = i;
            var card = battle.Mine[at];
            var force = White("", 13.5);
            force.TextAlignment = TextAlignment.Center;
            var pill = new Border { CornerRadius = new CornerRadius(9), Margin = new Thickness(6, 5, 6, 0), Padding = new Thickness(6, 2, 6, 3), Child = force };
            var inside = new StackPanel { Children = { new CardFace(card.Especie, card.Version, alive: true), pill } };
            var one = new Button { Style = (Style)Application.Current.FindResource("QuietButton"), Padding = new Thickness(5), Margin = new Thickness(3, 0, 3, 0), HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = inside, Tag = pill };
            one.SizeChanged += (_, e) => inside.Width = Math.Max(0, e.NewSize.Width - 12);
            one.Click += async (_, _) => await Answer(at);
            hand.Add(one);
            row.Children.Add(one);
        }
        SizeChanged += (_, _) => Fit();
        Loaded += async (_, _) =>
        {
            Fit();
            for (var i = 0; i < hand.Count; i++) Motion.Rise(hand[i], i, 40);
            await Next();
        };
    }

    // The rival: to go on with it. Null: back to the leaders. Won tells which one is the next.
    public event Action<CardBattle.Rival?>? Closed;

    private static TextBlock White(string words, double size)
    {
        var text = Text(words, size, "TextBrush", FontWeights.SemiBold);
        text.Foreground = Brushes.White;
        return text;
    }

    private static StackPanel Side(string name, List<Border> pips, HorizontalAlignment at, MedalFace? medal)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = at };
        var points = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = at, Margin = new Thickness(0, 4, 0, 0) };
        for (var i = 0; i < CardBattle.ToWin; i++)
        {
            var pip = new Border { Width = 15, Height = 15, CornerRadius = new CornerRadius(7.5), Margin = new Thickness(i == 0 ? 0 : 5, 0, 0, 0), Background = Glass(0x24) };
            pips.Add(pip);
            points.Children.Add(pip);
        }
        var words = new StackPanel { Children = { White(name, 18), points } };
        if (at == HorizontalAlignment.Right) ((TextBlock)words.Children[0]).TextAlignment = TextAlignment.Right;
        if (medal is not null) line.Children.Add(medal);
        line.Children.Add(words);
        return line;
    }

    // Everything has to be seen at once, whatever the window.
    private void Fit()
    {
        if (ActualHeight < 1) return;
        var wide = Math.Clamp(Math.Min((ActualWidth - 60) / CardBattle.Hand, (ActualHeight - 190) * .29), 60, 158);
        row.Width = wide * CardBattle.Hand;
        var tall = Math.Clamp(ActualHeight - 200 - wide * 1.4 - 62, 110, 330);
        foreach (var place in new[] { left, right }) (place.Height, place.Width) = (tall, tall * CardFace.Wide / CardFace.Tall);
    }

    private Point Middle(FrameworkElement of) => of.TranslatePoint(new(of.ActualWidth / 2, of.ActualHeight / 2), this);

    private static Task Wait(int milliseconds) => Task.Delay(Motion.Enabled ? milliseconds : Math.Min(milliseconds, 350));

    private void Say(string words)
    {
        hint.Text = words;
        UIElementAutomationPeer.CreatePeerForElement(hint)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    // The next card of the rival turns over, and each of the hand tells how it would do.
    private async Task Next()
    {
        busy = true;
        numbers.Opacity = 0;
        left.Child = null;
        var species = battle.Current;
        var face = new CardFace(species, CardVersion.Normal, alive: true) { Back = Motion.Enabled };
        var turn = new ScaleTransform();
        (face.RenderTransformOrigin, face.RenderTransform) = (new(.5, .5), turn);
        right.RenderTransform = null;
        right.Opacity = 1;
        right.Child = face;
        if (Motion.Enabled)
        {
            Motion.Enter(right, -70, 260);
            await Wait(320);
            if (!IsLoaded) return;
            turn.BeginAnimation(ScaleTransform.ScaleXProperty, Go(1, 0, 130, new SineEase { EasingMode = EasingMode.EaseIn }));
            await Wait(130);
            face.Back = false;
            Sounds.Play(Sounds.Kind.Flip);
            turn.BeginAnimation(ScaleTransform.ScaleXProperty, Go(0, 1, 260, new BackEase { Amplitude = .6, EasingMode = EasingMode.EaseOut }));
            behind.Ring(Middle(right), CardFace.ColorOf(CardAlbum.RarityOf(species)), right.ActualHeight * .7);
            await Wait(180);
        }
        if (!IsLoaded) return;
        for (var i = 0; i < hand.Count; i++)
        {
            if (battle.Used(i)) continue;
            var duel = battle.Look(i);
            var pill = (Border)hand[i].Tag;
            pill.Visibility = Visibility.Visible;
            var words = (TextBlock)pill.Child;
            words.Text = $"{duel.Mine}  ·  {duel.Its}";
            if (duel.Won) { pill.SetResourceReference(Border.BackgroundProperty, "MintBrush"); words.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextBrush"); }
            else (pill.Background, words.Foreground) = (Glass(0x26), Brushes.White);
            hand[i].ToolTip = Edge(duel.MyEdge);
            AutomationProperties.SetName(hand[i], $"{CardFace.SpeciesName(battle.Mine[i].Especie)}: {duel.Mine} contra {duel.Its}. {(duel.Won ? "Gana" : "Pierde")}");
        }
        Say($"{rival.Name} saca a {CardFace.SpeciesName(species)}. ¿Con quién respondes?");
        busy = false;
        hand.Where((_, i) => !battle.Used(i)).FirstOrDefault()?.Focus();
    }

    private static string Edge(double edge) => edge switch { >= 2 => "Es muy eficaz", 0 => "Su tipo no le afecta", < 1 => "Es poco eficaz", _ => "Eficacia normal" };

    private static DoubleAnimation Go(double from, double to, int milliseconds, IEasingFunction ease) => new(from, to, TimeSpan.FromMilliseconds(milliseconds)) { EasingFunction = ease };

    private async Task Answer(int at)
    {
        if (busy || battle.Used(at) || battle.Over) return;
        busy = true;
        var card = battle.Mine[at];
        var duel = battle.Play(at);
        // Its place stays, so that the others do not move.
        hand[at].IsEnabled = false;
        hand[at].Visibility = Visibility.Hidden;
        foreach (var one in hand) ((Border)one.Tag).Visibility = Visibility.Hidden;
        left.Opacity = 1;
        left.Child = new CardFace(card.Especie, card.Version, alive: true);
        Say(Edge(duel.MyEdge) + (duel.ItsEdge >= 2 ? ", y el suyo también te hace daño" : ""));
        Sounds.Play(Sounds.Kind.Flip);
        Motion.Enter(left, 150, 300);
        await Wait(380);
        if (!IsLoaded) return;
        numbers.Opacity = 1;
        mine.Text = its.Text = "";
        Motion.Count(mine, duel.Mine, value => $"{value:0}");
        Motion.Count(its, duel.Its, value => $"{value:0}");
        // Both numbers were already there: they count again from nothing.
        numbers.Children.Remove(mine);
        numbers.Children.Remove(its);
        numbers.Children.Insert(0, mine);
        numbers.Children.Add(its);
        await Wait(720);
        if (!IsLoaded) return;
        if (Motion.Enabled)
        {
            var (one, other) = (new TranslateTransform(), new TranslateTransform());
            (left.RenderTransform, right.RenderTransform) = (one, other);
            one.BeginAnimation(TranslateTransform.XProperty, Clash(62));
            other.BeginAnimation(TranslateTransform.XProperty, Clash(-62));
            await Wait(230);
            if (!IsLoaded) return;
            var middle = Middle(arena);
            var color = SpeciesPage.TypeColors(CardAlbum.TypeOf(duel.Won ? card.Especie : battle.Its[battle.Turn - 1])).Color.Color;
            var strong = (duel.Won ? duel.MyEdge : duel.ItsEdge) >= 2;
            front.Burst(middle, color, strong ? 90 : 46, strong ? 560 : 380);
            front.Ring(middle, color, strong ? 230 : 150);
            if (strong) front.Flash(color, .28);
        }
        Sounds.Play(duel.Won ? Sounds.Kind.Epic : Sounds.Kind.Rip);
        Fall(duel.Won ? right : left, duel.Won ? 1 : -1);
        var pip = duel.Won ? myPips[battle.Won - 1] : itsPips[battle.Lost - 1];
        if (duel.Won) pip.SetResourceReference(Border.BackgroundProperty, "MintBrush");
        else pip.Background = new SolidColorBrush(CardFace.Rgb(0xFF7B86));
        Motion.Pop(pip, .1);
        Say(duel.Won ? $"¡{CardFace.SpeciesName(card.Especie)} gana el duelo!" : $"{CardFace.SpeciesName(battle.Its[battle.Turn - 1])} ha sido más fuerte.");
        await Wait(battle.Over ? 900 : 1050);
        if (!IsLoaded) return;
        if (battle.Over) End();
        else await Next();
    }

    private static DoubleAnimationUsingKeyFrames Clash(double far) => new()
    {
        FillBehavior = FillBehavior.Stop,
        KeyFrames = { new LinearDoubleKeyFrame(0, TimeSpan.Zero), new EasingDoubleKeyFrame(-far * .5, TimeSpan.FromMilliseconds(130), new SineEase { EasingMode = EasingMode.EaseOut }),
            new EasingDoubleKeyFrame(far, TimeSpan.FromMilliseconds(230), new QuadraticEase { EasingMode = EasingMode.EaseIn }), new EasingDoubleKeyFrame(0, TimeSpan.FromMilliseconds(470), new CubicEase { EasingMode = EasingMode.EaseOut }) },
    };

    // The one that loses goes grey and drops.
    private static void Fall(Border who, int side)
    {
        if (!Motion.Enabled) { who.Opacity = .3; return; }
        var (turn, drop) = (new RotateTransform(), new TranslateTransform());
        who.RenderTransformOrigin = new(.5, .9);
        who.RenderTransform = new TransformGroup { Children = { turn, drop } };
        var ease = new QuadraticEase { EasingMode = EasingMode.EaseIn };
        turn.BeginAnimation(RotateTransform.AngleProperty, Go(0, side * 16, 520, ease));
        drop.BeginAnimation(TranslateTransform.YProperty, Go(0, 46, 520, ease));
        var fade = Go(1, .16, 560, ease);
        fade.FillBehavior = FillBehavior.Stop;
        who.Opacity = .16;
        who.BeginAnimation(OpacityProperty, fade);
    }

    private void End()
    {
        var prize = battle.Victory ? win() : ProfileBalance.Zero;
        // The page is already telling that it could not be kept.
        if (prize is null) { Closed?.Invoke(null); return; }
        table.Children.Clear();
        Children.Remove(table);
        var box = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(24) };
        var gold = CardFace.ColorOf(CardRarity.Legendario);
        var medal = new MedalFace(rival.Star, battle.Victory ? gold : CardFace.Rgb(0x8A92AA), CombatsView.ToneOf(rival), battle.Victory, true) { Width = 170, Height = 170 };
        box.Children.Add(medal);
        var title = White(battle.Victory ? rival.Champion ? $"¡Has vencido a {rival.Name}, campeón de {rival.Region}!" : $"¡Has vencido a {rival.Name}!" : $"{rival.Name} gana por {battle.Lost} a {battle.Won}", 28);
        (title.TextAlignment, title.Margin) = (TextAlignment.Center, new Thickness(0, 16, 0, 8));
        AutomationProperties.SetLiveSetting(title, AutomationLiveSetting.Assertive);
        box.Children.Add(title);
        if (prize != ProfileBalance.Zero)
        {
            var row = PrizeLook.Row(prize, 20);
            row.HorizontalAlignment = HorizontalAlignment.Center;
            foreach (var words in row.Children.OfType<StackPanel>().SelectMany(part => part.Children.OfType<TextBlock>())) words.Foreground = Brushes.White;
            box.Children.Add(row);
        }
        else
        {
            var words = White(battle.Victory ? "Ya has cobrado los premios de hoy. Esta cuenta para tus encargos y logros." : "Cambia algún cromo por otro con ventaja de tipo e inténtalo otra vez.", 14.5);
            (words.TextAlignment, words.Opacity, words.FontWeight) = (TextAlignment.Center, .75, FontWeights.Normal);
            box.Children.Add(words);
        }
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 0) };
        Button Add(string words, bool main, Action press)
        {
            var button = new Button { Content = words, MinHeight = 42, Padding = new Thickness(20, 8, 20, 9), Margin = new Thickness(5, 0, 5, 0) };
            if (main) button.Style = (Style)Application.Current.FindResource("PrimaryButton");
            else (button.Background, button.Foreground, button.BorderThickness) = (Glass(0x24), Brushes.White, new Thickness(0));
            button.Click += (_, _) => press();
            actions.Children.Add(button);
            return button;
        }
        var next = CardBattle.Rivals.FirstOrDefault(one => one.Region == rival.Region && one.Rung == rival.Rung + 1);
        var first = !battle.Victory ? Add("_Intentarlo otra vez", true, () => Closed?.Invoke(rival)) : next is null ? null : Add($"_Siguiente: {next.Name}", true, () => Closed?.Invoke(next));
        var done = Add("_Listo", first is null, () => Closed?.Invoke(null));
        done.IsCancel = true;
        box.Children.Add(actions);
        Children.Insert(1, box);
        Motion.Enter(box, 34, 320);
        Sounds.Play(battle.Victory ? rival.Champion ? Sounds.Kind.Gold : Sounds.Kind.Medal : Sounds.Kind.Back);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            (first ?? done).Focus();
            if (!battle.Victory) return;
            Motion.Pop(medal, .3);
            behind.Rays(Middle(medal), gold, 420, 5);
            front.Burst(Middle(medal), gold, 110, 620);
            front.Ring(Middle(medal), gold, 300);
        });
    }
}
