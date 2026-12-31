using System.IO;
using System.Windows;
using System.Windows.Media;

namespace LauncherDIY.App;

// How big the letters are in the whole app. What is around them grows with them, so nothing is cut or on top of another
// thing: the windows, the menus and the tips are enlarged as a page of a browser is.
internal static class TextSize
{
    public sealed record Choice(string Id, string Name, double Scale);

    public static readonly IReadOnlyList<Choice> All = [new("normal", "Normal", 1), new("grande", "Grande", 1.15), new("muy-grande", "Muy grande", 1.3)];

    private static string file = "";

    public static Choice Chosen { get; private set; } = All[0];
    public static double Scale => Chosen.Scale;

    public static event Action? Changed;

    public static void Start(string dataRoot)
    {
        file = Path.Combine(dataRoot, "Texto.txt");
        try
        {
            if (File.Exists(file)) Chosen = All.FirstOrDefault(one => one.Id == File.ReadAllText(file).Trim()) ?? All[0];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        Apply();
    }

    public static void Choose(Choice choice)
    {
        if (choice == Chosen) return;
        Chosen = choice;
        try
        {
            if (choice == All[0]) File.Delete(file);
            else File.WriteAllText(file, choice.Id);
        }
        // It lasts while the app is open.
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        Apply();
        Changed?.Invoke();
    }

    public static Transform Transform()
    {
        if (Scale == 1) return System.Windows.Media.Transform.Identity;
        var transform = new ScaleTransform(Scale, Scale);
        transform.Freeze();
        return transform;
    }

    // The menus and the tips take it from here.
    private static void Apply() => Application.Current.Resources["TextScale"] = Transform();

    // A window that is about to be seen for the first time.
    public static void Fit(Window window)
    {
        if (Scale == 1) return;
        Grow(window, Scale);
        // Windows had already placed it, with the size of before. The new one arrives in one or two steps.
        Action<Window> place = window.WindowStartupLocation != WindowStartupLocation.Manual ? Center : KeepInside;
        void Sized(object sender, SizeChangedEventArgs e) => place(window);
        void Seen(object? sender, EventArgs e)
        {
            window.SizeChanged -= Sized;
            window.ContentRendered -= Seen;
            place(window);
        }
        window.SizeChanged += Sized;
        window.ContentRendered += Seen;
    }

    // One that is open while another size is chosen.
    public static void Refit(Window window)
    {
        var before = ((window.Content as FrameworkElement)?.LayoutTransform as ScaleTransform)?.ScaleX ?? 1;
        Grow(window, Scale / before);
        KeepInside(window);
    }

    private static void Grow(Window window, double times)
    {
        if (window.Content is FrameworkElement content) content.LayoutTransform = Transform();
        var room = SystemParameters.WorkArea;
        var (fitsWidth, fitsHeight) = (window.SizeToContent.HasFlag(SizeToContent.Width), window.SizeToContent.HasFlag(SizeToContent.Height));
        // The smallest first when it shrinks, and the biggest first when it grows, or one would stop the other.
        window.MinWidth = Math.Min(window.MinWidth * times, room.Width);
        window.MinHeight = Math.Min(window.MinHeight * times, room.Height);
        if (!double.IsPositiveInfinity(window.MaxWidth)) window.MaxWidth = Math.Min(window.MaxWidth * times, room.Width);
        if (fitsHeight || !double.IsPositiveInfinity(window.MaxHeight)) window.MaxHeight = Math.Min(window.MaxHeight * times, room.Height);
        if (window.WindowState == WindowState.Maximized) return;
        if (!fitsWidth && !double.IsNaN(window.Width)) window.Width = Math.Min(window.Width * times, room.Width);
        if (!fitsHeight && !double.IsNaN(window.Height)) window.Height = Math.Min(window.Height * times, room.Height);
    }

    private static void Center(Window window)
    {
        if (window.WindowState == WindowState.Maximized) return;
        var room = SystemParameters.WorkArea;
        var middle = new Point(room.Left + room.Width / 2, room.Top + room.Height / 2);
        if (window.Owner is { IsLoaded: true, WindowState: not WindowState.Minimized } owner && PresentationSource.FromVisual(owner)?.CompositionTarget is { } target)
            middle = target.TransformFromDevice.Transform(owner.PointToScreen(new Point(owner.ActualWidth / 2, owner.ActualHeight / 2)));
        (window.Left, window.Top) = (middle.X - window.ActualWidth / 2, middle.Y - window.ActualHeight / 2);
        if (window.Owner is null) KeepInside(window);
        else window.Top = Math.Max(window.Top, SystemParameters.VirtualScreenTop);
    }

    // Only when it was in the main screen: the others can be of any size.
    private static void KeepInside(Window window)
    {
        var room = SystemParameters.WorkArea;
        if (window.WindowState != WindowState.Normal || !room.Contains(new Point(window.Left + 1, window.Top + 1))) return;
        window.Left = Math.Max(room.Left, Math.Min(window.Left, room.Right - window.ActualWidth));
        window.Top = Math.Max(room.Top, Math.Min(window.Top, room.Bottom - window.ActualHeight));
    }
}
