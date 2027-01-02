using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// While the emulator opens: the legend and the colours of the game over the whole window.
internal sealed class LaunchCurtain : Grid
{
    private readonly LegendPlayer player;
    private readonly GameStage stage;
    private readonly GameLook? look;
    private readonly DateTime shown = DateTime.UtcNow;
    private readonly TimeSpan least = TimeSpan.FromMilliseconds(1700);

    public LaunchCurtain(GameRow game, string emulator, ImageSource art, Core.EmulatorSpeed? speed = null)
    {
        look = game.Game;
        Background = game.View.WorkspaceBrush;
        AutomationProperties.SetName(this, $"Abriendo {game.Name}");
        stage = new GameStage { Look = look, Radius = new CornerRadius(0) };
        var picture = new Image { Source = look?.LegendFrame() ?? art };
        RenderOptions.SetBitmapScalingMode(picture, look?.IsPixelArt == true ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        var grow = new ScaleTransform(0.86, 0.86);
        var legend = new LegendBox { Look = look, Child = picture, MaxWidth = 900, MaxHeight = 540, Margin = new Thickness(30, 30, 30, 0),
            RenderTransform = grow, RenderTransformOrigin = new Point(0.5, 0.7) };
        var name = new TextBlock { Text = game.Name, FontSize = 34, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        var note = new TextBlock { Text = game.View.Platform.RunsAlone ? "Abriendo…" : $"Abriendo en {emulator}…", FontSize = 15, Foreground = new SolidColorBrush(Color.FromArgb(0xD0, 255, 255, 255)), TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 5, 0, 0) };
        var words = new StackPanel { Margin = new Thickness(24, 8, 24, 44) };
        words.Children.Add(name);
        words.Children.Add(note);
        // How to come back, for whoever plays with the controller.
        if (GameBreak.Enabled && PadGuide.Kind != PadKind.Keyboard) Hint("Para consultar algo sin salir, mantén", PadButton.Sofa);
        if (GameExit.Enabled && PadGuide.Kind != PadKind.Keyboard) Hint("Para salir del juego, mantén", PadButton.Sofa, PadButton.Search);
        if (speed is not null && PadGuide.Kind != PadKind.Keyboard)
        {
            Hint("Más lento o más rápido:" + (speed.Triggers ? PadGuide.Kind == PadKind.PlayStation ? " L2 y R2" : " LT y RT" : ""), speed.Triggers ? [] : [PadButton.Previous, PadButton.Next]);
        }
        void Hint(string what, params PadButton[] buttons)
        {
            var leave = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 16, 0, 0) };
            TextBlock Say(string text) => new() { Text = text, FontSize = 15, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) };
            leave.Children.Add(Say(what));
            foreach (var button in buttons)
            {
                if (button != buttons[0]) leave.Children.Add(Say(button == PadButton.Next ? "/" : "+"));
                leave.Children.Add(SofaGlyphs.Of(button, PadGuide.Kind));
            }
            words.Children.Add(leave);
        }
        RowDefinitions.Add(new RowDefinition());
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        SetRowSpan(stage, 2);
        SetRow(words, 1);
        Children.Add(stage);
        Children.Add(legend);
        Children.Add(words);
        // Before the game, its console.
        ConsoleIntro? intro = null;
        var wait = TimeSpan.Zero;
        if (ConsoleIntro.Enabled)
        {
            intro = new ConsoleIntro(game.View.Platform.Id, ((SolidColorBrush)game.View.Accent).Color, Worn.Of(AspectKind.Arranque, game.Entry.Id));
            SetRowSpan(intro, 2);
            Children.Add(intro);
            wait = TimeSpan.FromSeconds(ConsoleIntro.Seconds);
            least = wait + TimeSpan.FromMilliseconds(1050);
        }
        player = new LegendPlayer(picture);
        Loaded += (_, _) =>
        {
            stage.Live = true;
            if (look is { IsPixelArt: false }) player.Play(look);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(intro is null ? 180 : 110)));
            if (intro is not null)
            {
                var goes = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(280)) { BeginTime = wait };
                goes.Completed += (_, _) => Children.Remove(intro);
                intro.BeginAnimation(OpacityProperty, goes);
            }
            foreach (var side in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
                grow.BeginAnimation(side, new DoubleAnimation(0.86, 1, TimeSpan.FromMilliseconds(900)) { EasingFunction = ease, BeginTime = wait });
        };
    }

    // Goes away once it has been seen for a moment, at once if the game did not open.
    public async Task Leave(Panel parent, bool opened)
    {
        var left = least - (DateTime.UtcNow - shown);
        if (opened && left > TimeSpan.Zero) await Task.Delay(left);
        player.Stop();
        stage.Live = false;
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(opened ? 260 : 90)));
        await Task.Delay(opened ? 270 : 100);
        parent.Children.Remove(this);
    }
}
