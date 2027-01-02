using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// What is seen over the game while the buttons that leave it are held. It never takes the focus nor the mouse.
internal sealed class GameExitNotice : Window
{
    private readonly StackPanel all = new() { Width = 470 };

    public GameExitNotice()
    {
        Title = "Salir del juego";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowActivated = false;
        ShowInTaskbar = false;
        IsHitTestVisible = false;
        Focusable = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        // Until it is in its place.
        Opacity = 0;
        Content = new Border { Child = all, CornerRadius = new CornerRadius(20), Padding = new Thickness(26, 20, 26, 22), Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x1D, 0x1F, 0x35)), BorderBrush = Glass(0x30), BorderThickness = new Thickness(1.5) };
        SourceInitialized += (_, _) =>
        {
            // Without activating, without taking the clicks and out of Alt+Tab.
            var window = new WindowInteropHelper(this).Handle;
            SetWindowLong(window, -20, GetWindowLong(window, -20) | 0x08000000 | 0x20 | 0x80);
        };
    }

    public void Ask(IntPtr game, PadKind kind, string emulator, bool force)
    {
        all.Children.Clear();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
        buttons.Children.Add(SofaGlyphs.Together(GameExit.Buttons, kind));
        // With more than two there is no place for the words beside them.
        var many = GameExit.Buttons.Count > 2;
        if (many) buttons.Margin = new Thickness(0, 0, 0, 12);
        DockPanel.SetDock(buttons, many ? Dock.Top : Dock.Left);
        var title = White(force ? "Sigue pulsando para forzar el cierre" : "Sigue pulsando para salir del juego", 19, FontWeights.SemiBold);
        title.VerticalAlignment = VerticalAlignment.Center;
        all.Children.Add(new DockPanel { Children = { buttons, title } });
        var warning = White("Lo que no hayas guardado dentro del juego se pierde. Suelta para seguir jugando.", 15, FontWeights.Normal);
        warning.Margin = new Thickness(0, 11, 0, 15);
        all.Children.Add(warning);
        var full = new ScaleTransform(0, 1);
        all.Children.Add(new Border { Height = 8, CornerRadius = new CornerRadius(4), Background = Glass(0x24), ClipToBounds = true,
            Child = new Border { CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.FromRgb(0xF5, 0xB7, 0x31)), RenderTransform = full } });
        full.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0, 1, GameExit.Hold));
        Put(game, title.Text + ". " + warning.Text);
    }

    public void Say(IntPtr game, string words, string detail)
    {
        all.Children.Clear();
        all.Children.Add(White(words, 19, FontWeights.SemiBold));
        if (detail.Length > 0)
        {
            var more = White(detail, 15, FontWeights.Normal);
            more.Margin = new Thickness(0, 8, 0, 0);
            all.Children.Add(more);
        }
        Put(game, words);
    }

    public void Leave() => Close();

    // It is always dark, whatever the colours of the app.
    private static TextBlock White(string words, double size, FontWeight weight) => new() { Text = words, FontSize = size, FontWeight = weight, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap };

    // In the lower part of the window of the game, on its screen.
    private void Put(IntPtr game, string name) => OverGame.InPixels(() =>
    {
        AutomationProperties.SetName(this, name);
        if (!IsVisible) Show();
        var window = new WindowInteropHelper(this).Handle;
        if (GetWindowRect(game, out var place) && place.Right > place.Left)
        {
            // First to its screen, which may have another scale.
            SetWindowPos(window, -1, (place.Left + place.Right) / 2, (place.Top + place.Bottom) / 2, 0, 0, 0x11);
            // On a television it is read from far away.
            var scale = Math.Clamp((place.Bottom - place.Top) / VisualTreeHelper.GetDpi(this).DpiScaleY / 900, 1, 2.2);
            ((FrameworkElement)Content).LayoutTransform = new ScaleTransform(scale, scale);
            UpdateLayout();
            GetWindowRect(window, out var own);
            var (width, height) = (own.Right - own.Left, own.Bottom - own.Top);
            SetWindowPos(window, -1, (place.Left + place.Right - width) / 2, Math.Max(place.Top, place.Bottom - height - (place.Bottom - place.Top) / 9), 0, 0, 0x11);
        }
        Opacity = 1;
    });

    [StructLayout(LayoutKind.Sequential)]
    private struct Place
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out Place place);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, nint after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr window, int index, int value);
}
