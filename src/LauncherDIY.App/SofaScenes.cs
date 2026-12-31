using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// The whole screen in the colours of a game: the stage of its legend, or its cover out of focus.
internal sealed class SofaBackdrop : Grid
{
    private readonly GameStage? stage;
    private readonly LegendPlayer? player;
    private readonly GameLook? look;
    private bool live;

    // Centred, for the rest; otherwise the legend goes on the right, over the covers.
    public SofaBackdrop(GameRow row, BitmapSource? cover, bool centred = false)
    {
        Id = row.Entry.Id;
        ClipToBounds = true;
        IsHitTestVisible = false;
        Loaded += (_, _) => Move();
        Background = row.View.WorkspaceBrush;
        look = row.Game;
        if (look is not null)
        {
            stage = new GameStage { Look = look, Radius = new CornerRadius(0) };
            var art = new Image { Source = look.LegendFrame() };
            RenderOptions.SetBitmapScalingMode(art, look.IsPixelArt ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
            var legend = new LegendBox { Look = look, Child = art };
            Children.Add(stage);
            if (centred)
            {
                RowDefinitions.Add(new RowDefinition { Height = new GridLength(74, GridUnitType.Star) });
                RowDefinitions.Add(new RowDefinition { Height = new GridLength(26, GridUnitType.Star) });
                SetRowSpan(stage, 2);
            }
            else
            {
                foreach (var part in new[] { 46, 54 }) ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(part, GridUnitType.Star) });
                foreach (var part in new[] { 7, 45, 48 }) RowDefinitions.Add(new RowDefinition { Height = new GridLength(part, GridUnitType.Star) });
                SetRowSpan(stage, 3);
                SetColumnSpan(stage, 2);
                SetColumn(legend, 1);
                SetRow(legend, 1);
            }
            Children.Add(legend);
            player = new LegendPlayer(art);
        }
        else if (cover is not null)
        {
            var blurred = new Rectangle { Fill = new ImageBrush(Blur(cover)) { Stretch = Stretch.UniformToFill }, Opacity = 0.6 };
            Children.Add(blurred);
            if (centred)
            {
                var whole = new Image { Source = cover, MaxHeight = 560, MaxWidth = 900, Margin = new Thickness(0, 0, 0, 170), Effect = new DropShadowEffect { BlurRadius = 60, ShadowDepth = 0, Opacity = 0.6 } };
                RenderOptions.SetBitmapScalingMode(whole, BitmapScalingMode.HighQuality);
                Children.Add(whole);
            }
        }
        if (!centred)
        {
            // Darker under the words and under the covers.
            foreach (var (from, to, alpha) in new[] { (new Point(0, 0), new Point(0.62, 0), 0xC4), (new Point(0, 1), new Point(0, 0.28), 0xD8) })
            {
                var shade = new Rectangle { Fill = new LinearGradientBrush(Color.FromArgb((byte)alpha, 0x0E, 0x0F, 0x1D), Color.FromArgb(0, 0x0E, 0x0F, 0x1D), from, to) };
                if (ColumnDefinitions.Count > 0) SetColumnSpan(shade, ColumnDefinitions.Count);
                if (RowDefinitions.Count > 0) SetRowSpan(shade, RowDefinitions.Count);
                Children.Add(shade);
            }
        }
    }

    public Guid Id { get; }

    public bool Live
    {
        set
        {
            if (live == value) return;
            live = value;
            if (IsLoaded) Move();
        }
    }

    private void Move()
    {
        if (stage is null) return;
        stage.Live = live;
        if (live && look is { IsPixelArt: false }) player!.Play(look);
        else player!.Stop();
    }

    // Small, and out of focus only once: as an effect of the whole screen it would be made again in every frame.
    public static RenderTargetBitmap Blur(BitmapSource cover)
    {
        const int width = 320;
        var height = Math.Max(1, (int)(width * cover.Height / cover.Width));
        var visual = new DrawingVisual { Effect = new BlurEffect { Radius = 22 } };
        using (var context = visual.RenderOpen()) context.DrawImage(cover, new Rect(-24, -24, width + 48, height + 48));
        var small = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        small.Render(visual);
        small.Freeze();
        return small;
    }
}

// When nobody touches anything: the games pass one after another, with the team of each run.
internal sealed class SofaRest : SofaPanel
{
    public sealed record Slide(GameRow Row, BitmapSource? Cover, PokemonProgress? Progress);

    private static readonly TimeSpan Each = TimeSpan.FromSeconds(14);
    private readonly Func<GameRow, Task<Slide>> read;
    private readonly IReadOnlyList<GameRow> games;
    private readonly System.Windows.Threading.DispatcherTimer timer = new() { Interval = Each };
    private readonly Grid scenes = new();
    private readonly TextBlock clock = Text("", 60, "TextBrush", FontWeights.Light);
    private int next;

    public SofaRest(IReadOnlyList<GameRow> games, Func<GameRow, Task<Slide>> read) : base(1)
    {
        (this.games, this.read) = (games, read);
        System.Windows.Automation.AutomationProperties.SetName(this, "Reposo");
        clock.HorizontalAlignment = HorizontalAlignment.Right;
        clock.VerticalAlignment = VerticalAlignment.Top;
        clock.Margin = new Thickness(0, 44, 70, 0);
        Children.Add(scenes);
        Children.Add(clock);
        timer.Tick += (_, _) => Turn();
        Loaded += (_, _) => { Turn(); timer.Start(); };
        Unloaded += (_, _) => timer.Stop();
    }

    public override IReadOnlyList<(PadButton, string)> Hints => [];
    public override void Press(PadButton button) => Close();
    public override bool Type(System.Windows.Input.Key key) { Close(); return true; }

    private async void Turn()
    {
        clock.Text = DateTime.Now.ToString("HH:mm", Spanish);
        if (games.Count == 0 || games.Count == 1 && scenes.Children.Count > 0) return;
        var slide = await read(games[next++ % games.Count]);
        if (!IsLoaded) return;
        var scene = new Grid();
        var backdrop = new SofaBackdrop(slide.Row, slide.Cover, centred: true);
        scene.Children.Add(backdrop);
        scene.Children.Add(new Rectangle { Fill = new LinearGradientBrush(Color.FromArgb(0xD0, 0x0E, 0x0F, 0x1D), Color.FromArgb(0, 0x0E, 0x0F, 0x1D), new Point(0, 1), new Point(0, 0.55)) });
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(80, 0, 80, 58) };
        if (slide.Progress is { Team.Count: > 0 } progress)
        {
            var team = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var (member, index) in progress.Team.Take(6).Select((member, index) => (member, index)))
            {
                var sprite = new Image { Source = EvolutionPage.Sprite(member.Species), Width = 124, Height = 124 };
                RenderOptions.SetBitmapScalingMode(sprite, BitmapScalingMode.HighQuality);
                team.Children.Add(sprite);
                if (!Motion.Enabled) continue;
                var hop = new TranslateTransform();
                sprite.RenderTransform = hop;
                hop.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -12, TimeSpan.FromMilliseconds(900)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromMilliseconds(230 * index), EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
            }
            words.Children.Add(team);
        }
        words.Children.Add(Text(slide.Row.Name, 40, "TextBrush", FontWeights.SemiBold, align: TextAlignment.Center));
        if (slide.Progress is { } run) words.Children.Add(Text(SofaPage.Facts(run), 21, "TextBrush", margin: new Thickness(0, 4, 0, 0), align: TextAlignment.Center));
        scene.Children.Add(words);
        backdrop.Live = true;
        var old = scenes.Children.OfType<Grid>().ToList();
        scenes.Children.Add(scene);
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(Motion.Enabled ? 1400 : 0));
        fade.Completed += (_, _) =>
        {
            foreach (var one in old)
            {
                ((SofaBackdrop)one.Children[0]).Live = false;
                scenes.Children.Remove(one);
            }
        };
        scene.BeginAnimation(OpacityProperty, fade);
    }
}
