using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// The end of a run that was won, over the whole screen: the team parades, the fallen are remembered and the numbers stay.
internal sealed class Finale : Grid, IPadScreen
{
    private const int MostFallen = 24;
    private readonly RunHall.Entry run;
    private readonly GameLook? look;
    private readonly GameStage stage = new() { Radius = new CornerRadius(0) };
    private readonly Image legendArt = new();
    private readonly LegendBox legend;
    private readonly LegendPlayer player;
    private readonly Confetti confetti;
    private readonly TextBlock title = Text("", 44, "TextBrush", FontWeights.Bold, align: TextAlignment.Center);
    private readonly TextBlock subtitle = Text("", 20, "TextBrush", align: TextAlignment.Center);
    private readonly StackPanel heading = new() { Margin = new Thickness(40, 40, 40, 0) };
    // The one who walks in now.
    private readonly Image walker = new() { Stretch = Stretch.Uniform };
    private readonly TextBlock walkerName = Text("", 34, "TextBrush", FontWeights.SemiBold, align: TextAlignment.Center);
    private readonly TextBlock walkerLevel = Text("", 18, "TextBrush", align: TextAlignment.Center);
    private readonly StackPanel named = new() { Margin = new Thickness(0, 0, 0, 12) };
    private readonly DockPanel spot = new() { Opacity = 0 };
    private readonly WrapPanel fallen = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0, Margin = new Thickness(60, 0, 60, 0) };
    private readonly StackPanel team = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly StackPanel end = new() { Margin = new Thickness(40, 6, 40, 34), Visibility = Visibility.Hidden };
    private readonly Button close = new() { Content = "_Continuar", MinWidth = 130, Style = (Style)Application.Current.FindResource("PrimaryButton") };
    private CancellationTokenSource showing = new();

    public Finale(RunHall.Entry run)
    {
        this.run = run;
        look = GameLook.ByTitle(run.Juego);
        Background = new SolidColorBrush(RunView.PageColor(look));
        Focusable = true;
        FocusVisualStyle = null;
        TextElement.SetFontFamily(this, new FontFamily("Segoe UI Variable Display, Segoe UI"));
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
        AutomationProperties.SetName(this, $"Final de {run.Nombre}");
        AutomationProperties.SetLiveSetting(title, AutomationLiveSetting.Assertive);
        stage.Look = look;
        RunView.ShowArt(legendArt, look);
        legend = new LegendBox { Look = look, Child = legendArt, Margin = new Thickness(40, 10, 40, 10), Opacity = 0 };
        player = new LegendPlayer(legendArt);
        confetti = new Confetti(RunView.AccentOf(look));

        foreach (var words in new[] { title, subtitle, walkerName, walkerLevel })
            words.Effect = new System.Windows.Media.Effects.DropShadowEffect { ShadowDepth = 0, BlurRadius = 12, Opacity = 0.75 };
        heading.Children.Add(title);
        heading.Children.Add(subtitle);
        RenderOptions.SetBitmapScalingMode(walker, BitmapScalingMode.NearestNeighbor);
        named.Children.Add(walkerName);
        named.Children.Add(walkerLevel);
        DockPanel.SetDock(named, Dock.Bottom);
        spot.Children.Add(named);
        spot.Children.Add(walker);

        foreach (var member in run.Equipo.Take(6))
        {
            var sprite = new Image { Source = EvolutionPage.Sprite(member.Especie), Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(sprite, BitmapScalingMode.HighQuality);
            var card = new DockPanel { Margin = new Thickness(6, 0, 6, 0), Opacity = 0, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1) };
            var words = new StackPanel { Children = { Line(member.Nombre, 15, "TextBrush", FontWeights.SemiBold), Text($"Nv. {member.Nivel}", 13, "MutedBrush", align: TextAlignment.Center) } };
            ((TextBlock)words.Children[0]).TextAlignment = TextAlignment.Center;
            DockPanel.SetDock(words, Dock.Bottom);
            card.Children.Add(words);
            card.Children.Add(sprite);
            team.Children.Add(card);
        }
        foreach (var gone in (run.Muertos ?? []).Take(MostFallen))
        {
            var one = new StackPanel { Width = 104, Margin = new Thickness(4) };
            one.Children.Add(new Image { Source = RunView.Grey(gone.Especie), Width = 76, Height = 76 });
            var name = Line(gone.Nombre, 14, "TextBrush");
            name.TextAlignment = TextAlignment.Center;
            one.Children.Add(name);
            fallen.Children.Add(one);
        }

        var facts = new List<string>();
        if (run.Segundos >= 60) facts.Add(AzaharRun.Duration(run.Segundos));
        if (run.Huecos > 0) facts.Add($"{run.Medallas} de {run.Huecos} {ArceusStory.Marks(run.Huecos, run.Juego.Contains("Arceus"))}");
        facts.Add(run.Caidos switch { 0 => "Sin perder a nadie", 1 => "1 caído", _ => $"{run.Caidos} caídos" });
        end.Children.Add(Text(string.Join("   ·   ", facts), 21, "TextBrush", FontWeights.SemiBold, align: TextAlignment.Center));
        if (run.Retos is { Count: > 0 } rules)
            end.Children.Add(Text(string.Join("     ", rules.Select(rule => (rule.Cumplido ? "✓ " : "✕ ") + rule.Nombre)), 15, "TextBrush", margin: new Thickness(0, 6, 0, 0), align: TextAlignment.Center));
        var again = new Button { Content = "_Verlo otra vez", Background = Glass(0x2B), BorderThickness = new Thickness(0), Margin = new Thickness(10, 0, 0, 0) };
        again.Click += (_, _) => Start();
        close.Click += (_, _) => Closed?.Invoke();
        end.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 0), Children = { close, again } });

        foreach (var height in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto }) RowDefinitions.Add(new RowDefinition { Height = height });
        SetRowSpan(stage, 4);
        SetRowSpan(confetti, 4);
        foreach (var middle in new UIElement[] { legend, spot, fallen }) SetRow(middle, 1);
        SetRow(team, 2);
        SetRow(end, 3);
        foreach (var part in new UIElement[] { stage, legend, fallen, spot, heading, team, confetti, end }) Children.Add(part);

        PreviewKeyDown += (_, e) =>
        {
            if (!Ended) { e.Handled = true; if (!e.IsRepeat) End(); }
            else if (e.Key == Key.Escape) { e.Handled = true; Closed?.Invoke(); }
        };
        MouseLeftButtonDown += (_, _) => { if (!Ended) End(); };
        SizeChanged += (_, _) => Fit();
        Loaded += (_, _) =>
        {
            stage.Live = true;
            Focus();
            Start();
        };
        Unloaded += (_, _) =>
        {
            showing.Cancel();
            player.Stop();
            confetti.Live = false;
        };
    }

    public event Action? Closed;

    public bool Ended { get; private set; }

    public void PadPressed(PadButton button, PadKind kind)
    {
        if (!Ended) End();
        else if (button is PadButton.Accept or PadButton.Back) Closed?.Invoke();
    }

    private void Fit()
    {
        // Drawn for a screen some 900 high; everything grows or shrinks with the real one.
        var scale = Math.Clamp(Math.Min(ActualHeight / 900, ActualWidth / 1200), 0.6, 2.2);
        var zoom = new ScaleTransform(scale, scale);
        zoom.Freeze();
        foreach (var part in new FrameworkElement[] { heading, named, end, fallen }) part.LayoutTransform = zoom;
        confetti.Zoom = scale;
        var side = Math.Clamp(Math.Min(ActualHeight * 0.17, (ActualWidth - 60) / 6 - 12), 60, 330);
        foreach (FrameworkElement card in team.Children) (card.Width, card.Height, ((FrameworkElement)((DockPanel)card).Children[0]).LayoutTransform) = (side, side + 44 * scale, zoom);
    }

    private async void Start()
    {
        showing.Cancel();
        showing = new CancellationTokenSource();
        var stop = showing.Token;
        Ended = false;
        end.Visibility = Visibility.Hidden;
        confetti.Live = false;
        foreach (UIElement card in team.Children) Go(card, OpacityProperty, 0, 0);
        foreach (var part in new UIElement[] { spot, fallen, legend }) Go(part, OpacityProperty, 0, 0);
        if (!Motion.Enabled)
        {
            End();
            return;
        }
        Focus();
        try
        {
            if (look is not null) player.Play(look);
            Say("¡Campeones!", run.Nombre);
            Go(legend, OpacityProperty, 1, 700);
            Sounds.Play(Sounds.Kind.Medal);
            await Task.Delay(2600, stop);

            Go(legend, OpacityProperty, 0.12, 500);
            var members = run.Equipo.Take(6).ToList();
            for (var i = 0; i < members.Count; i++)
            {
                Say("El equipo campeón", $"{i + 1} de {members.Count}");
                walker.Source = EvolutionPage.Sprite(members[i].Especie);
                (walkerName.Text, walkerLevel.Text) = (members[i].Nombre, $"Nivel {members[i].Nivel}");
                var slide = new TranslateTransform();
                spot.RenderTransform = slide;
                Go(slide, TranslateTransform.XProperty, 0, 420, from: ActualWidth * 0.32);
                Go(spot, OpacityProperty, 1, 260, from: 0);
                Sounds.Play(Sounds.Kind.Choose);
                await Task.Delay(1450, stop);
                Go(slide, TranslateTransform.XProperty, -ActualWidth * 0.2, 260);
                Go(spot, OpacityProperty, 0, 240);
                var size = (ScaleTransform)team.Children[i].RenderTransform;
                Go(team.Children[i], OpacityProperty, 1, 300);
                Go(size, ScaleTransform.ScaleXProperty, 1, 380, from: 1.5);
                Go(size, ScaleTransform.ScaleYProperty, 1, 380, from: 1.5);
                await Task.Delay(280, stop);
            }

            if (run.Caidos > 0)
            {
                Say("En su memoria", fallen.Children.Count == 0 ? run.Caidos == 1 ? "Uno cayó por el camino" : $"{run.Caidos} cayeron por el camino"
                    : run.Caidos > fallen.Children.Count ? $"Y {run.Caidos - fallen.Children.Count} más que cayeron por el camino" : "Cayeron por el camino");
                Go(fallen, OpacityProperty, 1, 700);
                await Task.Delay(fallen.Children.Count == 0 ? 2400 : 3600, stop);
                Go(fallen, OpacityProperty, 0, 400);
                await Task.Delay(400, stop);
            }
            End();
        }
        catch (OperationCanceledException) { }
    }

    // Everything in its place, whatever was going on.
    private void End()
    {
        showing.Cancel();
        Ended = true;
        Say("¡Campeones!", run.Nombre.Contains(run.Juego) ? run.Nombre : $"{run.Nombre} · {run.Juego}");
        Go(spot, OpacityProperty, 0, 0);
        Go(fallen, OpacityProperty, 0, 0);
        Go(legend, OpacityProperty, 1, 500);
        foreach (UIElement card in team.Children)
        {
            Go(card, OpacityProperty, 1, 300);
            foreach (var side in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Go((ScaleTransform)card.RenderTransform, side, 1, 0);
        }
        if (look is { IsPixelArt: false }) player.Play(look);
        end.Visibility = Visibility.Visible;
        confetti.Live = true;
        Sounds.Play(Sounds.Kind.Medal);
        close.Focus();
    }

    private void Say(string words, string note)
    {
        subtitle.Text = note;
        if (title.Text == words) return;
        title.Text = words;
        Go(heading, OpacityProperty, 1, 400, from: 0);
    }

    private static void Go(IAnimatable target, DependencyProperty property, double value, int milliseconds, double? from = null) =>
        target.BeginAnimation(property, new DoubleAnimation { From = Motion.Enabled ? from : null, To = value, Duration = TimeSpan.FromMilliseconds(Motion.Enabled ? milliseconds : 0),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });

    // Little papers of the colours of the game that keep falling.
    private sealed class Confetti : FrameworkElement
    {
        private const int Papers = 90;
        private readonly FrameClock clock;
        private double time;
        private readonly Brush[] colors;

        public Confetti(Color accent)
        {
            IsHitTestVisible = false;
            colors = new[] { accent, Color.FromRgb(0xF5, 0xCF, 0x5A), Colors.White, Color.FromRgb(0xBF, 0xEA, 0xA9), Color.FromRgb(0xFF, 0x9B, 0x94) }.Select(color =>
            {
                var brush = new SolidColorBrush(color);
                brush.Freeze();
                return (Brush)brush;
            }).ToArray();
            clock = new FrameClock(60, 30, gone =>
            {
                time += gone;
                InvalidateVisual();
            });
        }

        public double Zoom { private get; set; } = 1;

        public bool Live
        {
            set
            {
                time = 0;
                if (value && Motion.Enabled) clock.Start();
                else clock.Stop();
                InvalidateVisual();
            }
        }

        protected override void OnRender(DrawingContext context)
        {
            if (!clock.IsRunning) return;
            var random = new Random(11);
            for (var i = 0; i < Papers; i++)
            {
                double x = random.NextDouble(), wait = random.NextDouble() * 5, speed = 0.13 + random.NextDouble() * 0.12, turn = random.NextDouble() * Math.Tau, size = (6 + random.NextDouble() * 7) * Zoom;
                // They come in from above one after another.
                var way = (time - wait) * speed;
                if (way < 0) continue;
                context.PushTransform(new TranslateTransform(x * ActualWidth + Math.Sin(time * 1.4 + turn) * 26, (way % 1) * (ActualHeight + 40) - 20));
                context.PushTransform(new RotateTransform((time * 90 + turn * 57) % 360));
                // Seen from the side as it turns.
                context.PushTransform(new ScaleTransform(1, Math.Cos(time * 3.2 + turn)));
                context.DrawRectangle(colors[i % colors.Length], null, new Rect(-size / 2, -size / 4, size, size / 2));
                context.Pop();
                context.Pop();
                context.Pop();
            }
        }
    }
}
