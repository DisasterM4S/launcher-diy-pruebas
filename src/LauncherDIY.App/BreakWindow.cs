using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// Launcher DIY over a game that is being played: what can be looked at about it, without leaving it.
// The menu is a list on the left, over the stage of the game; what the chosen line does is told on the right.
internal sealed class BreakWindow : Window
{
    // The drawing is a line in a square of 16.
    public sealed record Option(string Title, string Detail, string Icon, Action Open);

    public const string Swap = "M1,5 H13 M10,2 L13,5 L10,8 M15,11 H3 M6,8 L3,11 L6,14", Curve = "M1,13 L6,8 L9,11 L15,3 M10,3 H15 V8", Ball = "M8,1 A7,7 0 1 1 7.99,1 Z M1,8 H5.4 M10.6,8 H15 M8,5.4 A2.6,2.6 0 1 1 7.99,5.4 Z",
        Pin = "M8,15 C8,15 2.5,9.8 2.5,6.4 A5.5,5.5 0 1 1 13.5,6.4 C13.5,9.8 8,15 8,15 Z M8,4.4 A2,2 0 1 1 7.99,4.4 Z", Sheet = "M3,1.5 H13 V14.5 H3 Z M5.6,5 H10.4 M5.6,8 H10.4 M5.6,11 H8.4",
        Medal = "M4,1 H12 L10.4,5.6 H5.6 Z M8,5.8 A4.6,4.6 0 1 1 7.99,5.8 Z", Box = "M1.5,5 L8,1.5 L14.5,5 V11.5 L8,15 L1.5,11.5 Z M1.5,5 L8,8.5 L14.5,5 M8,8.5 V15", Tiles = "M1.5,1.5 H6.5 V6.5 H1.5 Z M9.5,1.5 H14.5 V6.5 H9.5 Z M1.5,9.5 H6.5 V14.5 H1.5 Z M9.5,9.5 H14.5 V14.5 H9.5 Z";

    // What was looked at the last time: most of the times it is the same again.
    private static string lastTitle = "";
    private readonly Grid place = new();
    private readonly FrameworkElement menu;
    private readonly List<Button> cards = [];
    private readonly TextBlock state = new() { FontSize = 13, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
    private readonly Path stateMark = new() { Width = 11, Height = 11, Stretch = Stretch.Uniform, Margin = new Thickness(0, 1, 9, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly Border pill;
    private readonly Border bottom;
    // What tells about the chosen line.
    private readonly TextBlock chosenTitle = new() { FontSize = 25, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Right };
    private readonly TextBlock chosenDetail = new() { FontSize = 16.5, Foreground = new SolidColorBrush(Color.FromArgb(0xDC, 255, 255, 255)), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Right, Margin = new Thickness(0, 5, 0, 0) };
    private readonly StackPanel chosen;
    private readonly GameLook? look;
    private FrameworkElement? picture;
    private GameStage? stage;
    private LegendPlayer? player;
    private Point? pointer;
    private readonly PadKind kind;
    private readonly ContentControl hints = new() { Focusable = false, HorizontalAlignment = HorizontalAlignment.Center, LayoutTransform = new ScaleTransform(0.8, 0.8) };
    private UserControl? page;
    private bool leaving;

    // Facts: the console and the time played, under the name.
    public BreakWindow(string game, string facts, GameLook? look, ImageSource? cover, Color accent, PadKind kind, IReadOnlyList<Option> options, string? where = null)
    {
        (this.look, this.kind) = (look, kind);
        Title = $"Launcher DIY · {game}";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        RunView.Paint(Resources, accent);

        pill = new Border { CornerRadius = new CornerRadius(14), Padding = new Thickness(13, 5, 15, 6), HorizontalAlignment = HorizontalAlignment.Left, Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { stateMark, state } } };
        Stopped(null);
        chosen = new StackPanel { MaxWidth = 500, Margin = new Thickness(20, 0, 46, 34), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false, Children = { chosenTitle, chosenDetail } };
        menu = new Grid { Children = { Backdrop(look, cover), chosen, Menu(game, facts, options, where) } };
        bottom = new Border { Child = hints, Padding = new Thickness(0, 9, 0, 11), VerticalAlignment = VerticalAlignment.Bottom };
        // The stage goes on under the help, which a page does not cover.
        var all = new Grid { RowDefinitions = { new RowDefinition(), new RowDefinition { Height = GridLength.Auto } }, Children = { menu, place, bottom } };
        KeyboardNavigation.SetDirectionalNavigation(all, KeyboardNavigationMode.Contained);
        Grid.SetRowSpan(menu, 2);
        Grid.SetRow(bottom, 1);
        bottom.SizeChanged += (_, _) => (chosen.Margin, column!.Margin) = (new Thickness(20, 0, 46, 34 + bottom.ActualHeight), new Thickness(46, 24, 0, 18 + bottom.ActualHeight));
        ShowHints();
        Content = all;
        // As it was thought to be seen from a chair, whatever the screen.
        SizeChanged += (_, _) =>
        {
            var scale = Math.Clamp(ActualHeight / 820, 1, 2) * TextSize.Scale;
            all.LayoutTransform = new ScaleTransform(scale, scale);
            // Without room beside the list, there is only the list.
            chosen.Visibility = ActualWidth / scale < 900 ? Visibility.Collapsed : Visibility.Visible;
            if (picture is not null) picture.Visibility = chosen.Visibility;
        };
        // Alt+F4 is also going back to the game.
        Closing += (_, e) =>
        {
            if (leaving) return;
            e.Cancel = true;
            LeaveRequested?.Invoke();
        };
        Loaded += (_, _) => { FocusCard(); Play(true); };
        SourceInitialized += (_, _) =>
        {
            var round = 2;
            _ = DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 33, ref round, 4);
        };
    }

    // Whether there is still a catch where the player is. Its room is kept from the start, so that the list does not move.
    private readonly TextBlock catchWords = new() { FontSize = 16.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White };
    private readonly TextBlock catchPlace = new() { FontSize = 13.5, Foreground = new SolidColorBrush(Color.FromArgb(0xDC, 255, 255, 255)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) };
    private readonly Path catchMark = new() { Width = 17, Height = 17, Stretch = Stretch.Uniform, StrokeThickness = 2.6, Stroke = Brushes.White, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, Margin = new Thickness(0, 0, 13, 0), VerticalAlignment = VerticalAlignment.Center };
    private Border? catchBand;

    private Border CatchBand(string where)
    {
        catchPlace.Text = where;
        catchWords.Text = " ";
        DockPanel.SetDock(catchMark, Dock.Left);
        return catchBand = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1.5), Padding = new Thickness(14, 8, 14, 10), Margin = new Thickness(0, 0, 0, 13), Visibility = Visibility.Hidden,
            Child = new DockPanel { Children = { catchMark, new StackPanel { Children = { catchWords, catchPlace } } } } };
    }

    // Null: nothing is caught there.
    public void TellCatch(bool? can)
    {
        if (catchBand is null) return;
        var (words, mark, color) = can switch
        {
            true => ("Aquí puedes capturar", "M1,8 L6,13 L15,2", Color.FromRgb(0x2F, 0xB3, 0x6B)),
            false => ("Aquí ya no puedes capturar", "M2,2 L14,14 M14,2 L2,14", Color.FromRgb(0xE0, 0x4F, 0x5C)),
            _ => ("En este lugar no hay captura", "M2,8 H14", Color.FromRgb(0x8A, 0x90, 0xA6)),
        };
        catchWords.Text = words;
        catchMark.Data = Geometry.Parse(mark);
        (catchBand.Background, catchBand.BorderBrush) = (new SolidColorBrush(Color.FromArgb(0x5C, color.R, color.G, color.B)), new SolidColorBrush(color));
        catchBand.Visibility = Visibility.Visible;
        AutomationProperties.SetName(catchWords, $"{words}: {catchPlace.Text}");
        Motion.Enter(catchBand, 0, 160);
    }

    public event Action? LeaveRequested;

    // Whether the game waits behind. Null while it is not known.
    public void Stopped(bool? yes)
    {
        pill.Visibility = yes is null ? Visibility.Hidden : Visibility.Visible;
        state.Text = yes == false ? "No he podido pausarlo: sigue en marcha detrás" : "EN PAUSA";
        stateMark.Data = Geometry.Parse(yes == false ? "M5,0 L10,10 H0 Z" : "M0,0 H3.4 V10 H0 Z M6.6,0 H10 V10 H6.6 Z");
        pill.SetResourceReference(Border.BackgroundProperty, yes == false ? "WarningBrush" : "RunAccentBrush");
        state.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextBrush");
        stateMark.SetResourceReference(Shape.FillProperty, "AccentTextBrush");
    }

    // The stage of the game with its legend on the right, or its cover, and dark under the words.
    private Grid Backdrop(GameLook? look, ImageSource? cover)
    {
        var all = new Grid { ClipToBounds = true, IsHitTestVisible = false };
        all.SetResourceReference(Grid.BackgroundProperty, "RunHeaderBrush");
        var right = new Grid();
        foreach (var part in new[] { 42, 58 }) right.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(part, GridUnitType.Star) });
        foreach (var part in new[] { 3, 74, 23 }) right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(part, GridUnitType.Star) });
        if (look is not null)
        {
            all.Children.Add(stage = new GameStage { Look = look, Radius = new CornerRadius(0) });
            var art = new Image();
            RunView.ShowArt(art, look);
            player = new LegendPlayer(art);
            picture = new LegendBox { Look = look, Child = art };
        }
        else if (cover is not null)
        {
            if (cover is BitmapSource drawn) all.Children.Add(new Rectangle { Fill = new ImageBrush(SofaBackdrop.Blur(drawn)) { Stretch = Stretch.UniformToFill }, Opacity = 0.6 });
            picture = new Image { Source = cover, MaxHeight = 440, MaxWidth = 520, Margin = new Thickness(40), Effect = new DropShadowEffect { BlurRadius = 46, ShadowDepth = 0, Opacity = 0.55 } };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        }
        if (picture is not null)
        {
            Grid.SetColumn(picture, 1);
            Grid.SetRow(picture, 1);
            right.Children.Add(picture);
        }
        foreach (var (from, to, alpha) in new[] { (new Point(0, 0), new Point(0.66, 0), 0xE6), (new Point(0, 1), new Point(0, 0.55), 0xD0) })
        {
            var shade = new Rectangle { Fill = new LinearGradientBrush(Color.FromArgb((byte)alpha, 0x0C, 0x0D, 0x19), Color.FromArgb(0, 0x0C, 0x0D, 0x19), from, to) };
            all.Children.Add(shade);
        }
        all.Children.Add(right);
        return all;
    }

    private void Play(bool on)
    {
        if (stage is not null) stage.Live = on;
        if (on && look is not null) player?.Play(look);
        else player?.Stop();
    }

    private StackPanel? column;

    private ScrollViewer Menu(string game, string facts, IReadOnlyList<Option> options, string? where)
    {
        var name = new TextBlock { Text = game, FontSize = game.Length > 22 ? 30 : 38, FontWeight = FontWeights.Bold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, LineHeight = game.Length > 22 ? 36 : 44, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, MaxHeight = 90, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 9, 0, 0) };
        AutomationProperties.SetHeadingLevel(name, AutomationHeadingLevel.Level1);
        var about = new TextBlock { Text = facts, FontSize = 15, Foreground = new SolidColorBrush(Color.FromArgb(0xC4, 255, 255, 255)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(1, 2, 0, 19) };
        column = new StackPanel { Width = 440, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(46, 24, 0, 18), Children = { pill, name, about } };
        if (where is not null) column.Children.Add(CatchBand(where));
        foreach (var option in options)
        {
            var row = Row(option.Title, option.Detail, option.Icon);
            row.Click += (_, _) =>
            {
                lastTitle = option.Title;
                Sounds.Play(Sounds.Kind.Choose);
                option.Open();
            };
            cards.Add(row);
        }
        column.Children.Add(new Border { Height = 1, Background = Glass(0x2C), Margin = new Thickness(16, 7, 16, 7) });
        var back = Row("_Volver al juego", "Sigue justo donde lo dejaste.", "M6.5,3 L1.5,8 L6.5,13 M1.5,8 H14.5");
        back.IsCancel = true;
        back.Click += (_, _) => LeaveRequested?.Invoke();
        return new ScrollViewer { Content = column, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    }

    private Button Row(string title, string detail, string icon)
    {
        var row = new Button { Content = title, Tag = Geometry.Parse(icon), Style = (Style)Application.Current.FindResource("BreakRow"), Margin = new Thickness(0, 1, 0, 1) };
        var name = title.Replace("_", "");
        AutomationProperties.SetName(row, name);
        AutomationProperties.SetHelpText(row, detail);
        row.GotKeyboardFocus += (_, _) =>
        {
            if (chosenTitle.Text == name) return;
            (chosenTitle.Text, chosenDetail.Text) = (name, detail);
            Motion.Enter(chosen, 8, 160);
        };
        // The pointer chooses too, but only when it moves: it may have been there when the menu opened.
        row.MouseMove += (_, e) =>
        {
            var now = e.GetPosition(this);
            if (pointer is { } before && before != now && !row.IsKeyboardFocused) row.Focus();
            pointer = now;
        };
        Motion.Rise(row, column!.Children.Count - 3, 14);
        column.Children.Add(row);
        return row;
    }

    private void FocusCard() => (cards.FirstOrDefault(card => AutomationProperties.GetName(card) == lastTitle) ?? cards.FirstOrDefault())?.Focus();

    // One of the pages of the app, in the place of the menu.
    public void Open(UserControl next)
    {
        if (leaving) return;
        Clear();
        page = next;
        menu.Visibility = Visibility.Collapsed;
        Play(false);
        place.Children.Add(next);
        Motion.Enter(next, 18, 220);
        ShowHints();
        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, PadGuide.Arrive);
    }

    public void Back()
    {
        Clear();
        menu.Visibility = Visibility.Visible;
        Play(true);
        Motion.Enter(menu, 0, 180);
        ShowHints();
        Dispatcher.BeginInvoke(DispatcherPriority.Input, FocusCard);
    }

    private void Clear()
    {
        if (page is null) return;
        (page as EvolutionPage)?.Cancel();
        (page as RunPage)?.Cancel();
        place.Children.Remove(page);
        page = null;
    }

    private void ShowHints()
    {
        // Over the stage it is only a veil.
        if (page is null) bottom.Background = new SolidColorBrush(Color.FromArgb(0x70, 0x0C, 0x0D, 0x19));
        else bottom.SetResourceReference(Border.BackgroundProperty, "SidebarBrush");
        List<(PadButton, string)> all = [(PadButton.Accept, "Elegir")];
        if (page is not null) all.Add((PadButton.Back, "Atrás"));
        if (page is EvolutionPage) all.Add((PadButton.Next, "Apartado"));
        all.Add((PadButton.Sofa, "Volver al juego"));
        hints.Content = SofaGlyphs.Line(all, kind);
    }

    public void Leave()
    {
        if (leaving) return;
        leaving = true;
        Clear();
        Close();
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int what, ref int value, int size);
}
