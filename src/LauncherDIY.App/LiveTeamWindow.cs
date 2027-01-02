using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using LauncherDIY.Core;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// The team of the game that is being played, as it is at each moment. A window of its own, for another screen: everything in it grows with it.
internal sealed class LiveTeamWindow : Window
{
    // Where it was left, and how.
    private sealed record Place(double Left, double Top, double Width, double Height, bool Front, bool Full);

    private const string FileName = "Equipo en directo.json";
    private const double CardWidth = 300, CardHeight = 118;
    private readonly string file;
    private readonly UniformGrid cards = new();
    private readonly TextBlock message = Text("", 15, "MutedBrush", align: TextAlignment.Center);
    private readonly Viewbox team;
    private readonly Card[] all = Enumerable.Range(0, 6).Select(_ => new Card()).ToArray();
    private CancellationTokenSource? watching;
    private LiveTeam.Reading? shown;
    private bool full;

    public LiveTeamWindow(string dataRoot)
    {
        file = Path.Combine(dataRoot, FileName);
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        (Width, Height, MinWidth, MinHeight) = (640, 420, 220, 130);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SetResourceReference(BackgroundProperty, "CanvasBrush");
        team = new Viewbox { Child = cards, Stretch = Stretch.Uniform, Margin = new Thickness(6) };
        (message.VerticalAlignment, message.Margin, message.MaxWidth) = (VerticalAlignment.Center, new Thickness(24), 460);
        AutomationProperties.SetLiveSetting(message, AutomationLiveSetting.Polite);
        // Transparent, so the whole window answers to the mouse.
        var page = new Grid { Background = Brushes.Transparent, Children = { team, message } };
        page.SizeChanged += (_, _) => Arrange();
        Content = page;

        if (Load() is { } place)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            (Left, Top, Width, Height, Topmost) = (place.Left, place.Top, Math.Max(place.Width, MinWidth), Math.Max(place.Height, MinHeight), place.Front);
            // On the screen where it was, that is why it waits until it is there.
            Loaded += (_, _) => { if (place.Full) Fill(true); };
        }
        SourceInitialized += (_, _) =>
        {
            // The letters already grow with the window: they do not need the size chosen for the others.
            WindowAppearance.ApplyCaption(this, ((SolidColorBrush)FindResource("CanvasBrush")).Color);
            // The other screen may not be connected today.
            if (MonitorFromWindow(new WindowInteropHelper(this).Handle, 0) != 0) return;
            var area = SystemParameters.WorkArea;
            (Width, Height) = (Math.Min(Width, area.Width), Math.Min(Height, area.Height));
            (Left, Top) = (area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
        };
        MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2) Fill(!full);
            else if (WindowState == WindowState.Normal && e.ButtonState == MouseButtonState.Pressed) DragMove();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F11) Fill(!full);
            else if (e.Key == Key.Escape && full) Fill(false);
            else return;
            e.Handled = true;
        };
        ContextMenuOpening += (_, e) => { e.Handled = true; OpenOptions(); };
        // Without one of its own, that event does not arrive.
        ContextMenu = new ContextMenu();
        Closing += (_, _) => Save();
        Closed += (_, _) => watching?.Cancel();
    }

    // The game that it shows from now on.
    public void Follow(string romPath, string name)
    {
        watching?.Cancel();
        var mine = watching = new CancellationTokenSource();
        shown = null;
        Title = "Equipo en directo: " + name;
        Show(new LiveTeam.Reading(LiveTeam.Situation.Closed, [], false), name);
        _ = Task.Run(() => LiveTeam.WatchAsync(romPath, now => Dispatcher.BeginInvoke(() =>
        {
            if (!mine.IsCancellationRequested) Show(now, name);
        }), mine.Token));
    }

    internal void Show(LiveTeam.Reading now, string name)
    {
        var playing = now.Situation == LiveTeam.Situation.Playing;
        // The bars only move between two moments of the same team.
        var follows = shown?.Situation == LiveTeam.Situation.Playing;
        shown = now;
        team.Visibility = playing ? Visibility.Visible : Visibility.Collapsed;
        message.Visibility = playing ? Visibility.Collapsed : Visibility.Visible;
        if (!playing)
        {
            message.Text = now.Situation switch
            {
                LiveTeam.Situation.Silent => "Azahar está abierto, pero no deja leer la partida. Ciérralo y vuelve a elegir «Equipo en directo» en el menú del juego: te ofreceré activarlo.",
                LiveTeam.Situation.Other => "Esta edición del juego no se puede seguir en directo.",
                LiveTeam.Situation.Empty => "Carga tu partida y aparecerá tu equipo.",
                _ => $"Esperando a que abras «{name}».\n\nLleva esta ventana a la pantalla que quieras. Doble clic: pantalla completa. Botón derecho: opciones.",
            };
            return;
        }
        if (cards.Children.Count != now.Team.Count)
        {
            cards.Children.Clear();
            foreach (var card in all.Take(now.Team.Count)) cards.Children.Add(card);
            Arrange();
        }
        for (var i = 0; i < cards.Children.Count; i++) all[i].Show(now.Team[i], follows);
    }

    // As many columns as make everything biggest in the shape that the window has.
    private void Arrange()
    {
        if (cards.Children.Count == 0 || Content is not FrameworkElement { ActualWidth: > 0, ActualHeight: > 0 } page) return;
        cards.Columns = Columns(cards.Children.Count, page.ActualWidth, page.ActualHeight);
        cards.Rows = (cards.Children.Count + cards.Columns - 1) / cards.Columns;
    }

    internal static int Columns(int count, double width, double height) =>
        Enumerable.Range(1, count).MaxBy(columns => Math.Min(width / (columns * CardWidth), height / ((count + columns - 1) / columns * CardHeight)));

    private void Fill(bool on)
    {
        if (on == full) return;
        full = on;
        // The style first, or the taskbar would stay in front.
        if (on)
        {
            WindowState = WindowState.Normal;
            (WindowStyle, ResizeMode) = (WindowStyle.None, ResizeMode.NoResize);
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowState = WindowState.Normal;
            (WindowStyle, ResizeMode) = (WindowStyle.SingleBorderWindow, ResizeMode.CanResize);
        }
    }

    private void OpenOptions()
    {
        var menu = new ContextMenu { Style = (Style)FindResource("DarkMenu"), PlacementTarget = this, Placement = PlacementMode.MousePoint };
        void Add(string words, string keys, Action action)
        {
            var item = new MenuItem { Header = words, InputGestureText = keys };
            AutomationProperties.SetName(item, words.Replace("_", ""));
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
        Add(full ? "Salir de _pantalla completa" : "_Pantalla completa", "F11", () => Fill(!full));
        Add(Topmost ? "Siempre _delante: activado" : "Siempre _delante", "", () => Topmost = !Topmost);
        menu.Items.Add(new Separator());
        Add("_Cerrar", "", Close);
        menu.IsOpen = true;
    }

    private Place? Load()
    {
        try
        {
            return File.Exists(file) && JsonSerializer.Deserialize<Place>(File.ReadAllText(file)) is { Width: > 0, Height: > 0 } place ? place : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    private void Save()
    {
        var at = WindowState == WindowState.Normal ? new Rect(Left, Top, ActualWidth, ActualHeight) : RestoreBounds;
        if (at.IsEmpty) return;
        try { File.WriteAllText(file, JsonSerializer.Serialize(new Place(at.Left, at.Top, at.Width, at.Height, Topmost, full))); }
        // Next time it opens in the middle.
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern nint MonitorFromWindow(nint window, uint otherwise);

    // One of the team.
    private sealed class Card : Border
    {
        private static readonly Brush Green = Tone("#6FCF7C"), Yellow = Tone("#F2C94C"), Red = Tone("#EB5757"), Ink = Tone("#17182A");
        private readonly Image sprite = new() { Width = 96, Height = 96, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(-4, 0, 8, 0) };
        private readonly TextBlock name = Line("", 18, "TextBrush", FontWeights.SemiBold), level = Text("", 16, "TextBrush", FontWeights.SemiBold),
            health = Text("", 15, "TextBrush", FontWeights.SemiBold), item = Line("", 13, "MutedBrush"), ailment = Text("", 12, "TextBrush", FontWeights.SemiBold);
        private readonly ScaleTransform part = new(1, 1);
        private readonly Border fill, pill;
        private readonly Grid bar;
        private LiveTeam.Member? shown;

        private static SolidColorBrush Tone(string color)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            brush.Freeze();
            return brush;
        }

        public Card()
        {
            (Width, Height, Margin, Padding, CornerRadius, BorderThickness) = (CardWidth - 10, CardHeight - 10, new Thickness(5), new Thickness(8, 4, 14, 4), new CornerRadius(12), new Thickness(1));
            SetResourceReference(BackgroundProperty, "SurfaceBrush");
            SetResourceReference(BorderBrushProperty, "LineBrush");
            RenderOptions.SetBitmapScalingMode(sprite, BitmapScalingMode.HighQuality);
            name.ToolTip = item.ToolTip = null;
            ailment.Foreground = Ink;
            fill = new Border { CornerRadius = new CornerRadius(5), RenderTransform = part };
            bar = new Grid { Height = 10, Margin = new Thickness(0, 5, 0, 4), Children = { new Border { CornerRadius = new CornerRadius(5), Background = Glass(0x22) }, fill } };
            pill = new Border { Child = ailment, CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 1, 6, 2), VerticalAlignment = VerticalAlignment.Center };
            level.Margin = new Thickness(8, 1, 0, 0);
            DockPanel.SetDock(level, Dock.Right);
            DockPanel.SetDock(pill, Dock.Right);
            DockPanel.SetDock(sprite, Dock.Left);
            // The longest names shrink instead of being cut.
            var called = new Viewbox { Child = name, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, Height = 24 };
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new DockPanel { Children = { level, called } }, bar, new DockPanel { Height = 21, Children = { pill, health } }, item } };
            Child = new DockPanel { Children = { sprite, words } };
        }

        public void Show(LiveTeam.Member now, bool follows)
        {
            if (now == shown) return;
            var same = follows && shown is not null && (shown.Species, shown.Name, shown.Egg) == (now.Species, now.Name, now.Egg);
            shown = now;
            sprite.Source = now.Egg ? Egg : now.Fainted ? RunView.Grey(now.Species) : EvolutionPage.Sprite(now.Species);
            Opacity = now.Fainted ? 0.6 : 1;
            name.Text = now.Name + (now.Shiny && !now.Egg ? " ★" : "");
            level.Text = now.Egg ? "" : $"Nv. {now.Level}";
            bar.Visibility = now.Egg ? Visibility.Collapsed : Visibility.Visible;
            health.Text = now.Egg ? "" : now.Fainted ? "Debilitado" : $"{now.Health} / {now.MaxHealth} PS";
            item.Text = now.Item.Length > 0 ? now.Item : now.Egg || now.Bare ? "" : "Sin objeto";
            var (words, tone) = now.Ailment switch
            {
                LiveTeam.Ailment.Paralyzed => ("Paralizado", "#F2C94C"), LiveTeam.Ailment.Asleep => ("Dormido", "#B9BDC9"), LiveTeam.Ailment.Frozen => ("Congelado", "#7FD3EE"),
                LiveTeam.Ailment.Burned => ("Quemado", "#F2994A"), LiveTeam.Ailment.Poisoned => ("Envenenado", "#C58BE0"), _ => ("", "#000000"),
            };
            (ailment.Text, pill.Background, pill.Visibility) = (words, Tone(tone), words.Length > 0 ? Visibility.Visible : Visibility.Collapsed);
            var left = now.MaxHealth > 0 ? Math.Clamp((double)now.Health / now.MaxHealth, 0, 1) : 0;
            fill.Background = left > 0.5 ? Green : left > 0.2 ? Yellow : Red;
            part.BeginAnimation(ScaleTransform.ScaleXProperty, same && Motion.Enabled ? new DoubleAnimation(left, TimeSpan.FromMilliseconds(400)) { EasingFunction = new QuadraticEase() } : null);
            part.ScaleX = left;
            AutomationProperties.SetName(this, now.Egg ? "Huevo" : string.Join(", ", new[] { now.Name, level.Text, health.Text, words, now.Item }.Where(one => one.Length > 0)));
        }

        private static ImageSource? egg;
        private static ImageSource Egg => egg ??= new BitmapImage(new Uri("pack://application:,,,/Launcher DIY;component/Assets/Objetos/huevo.png"));
    }
}
