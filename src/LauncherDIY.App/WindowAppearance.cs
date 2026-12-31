using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace LauncherDIY.App;

internal static class WindowAppearance
{
    private const int CaptionColorAttribute = 35;
    private const int TextColorAttribute = 36;

    // Every window but the main one: its title bar, and the size of the letters that was chosen.
    internal static void ApplyDarkCaption(Window window)
    {
        ApplyCaption(window, ((SolidColorBrush)window.FindResource("CanvasBrush")).Color);
        TextSize.Fit(window);
    }

    internal static void ApplyCaption(Window window, Color color)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) || SystemParameters.HighContrast)
            return;

        var handle = new WindowInteropHelper(window).Handle;
        if (handle == nint.Zero)
            return;

        var caption = ToColorRef(color);
        var text = ToColorRef(((SolidColorBrush)window.FindResource("TextBrush")).Color);
        if (DwmSetWindowAttribute(handle, CaptionColorAttribute, ref caption, sizeof(uint)) == 0)
            DwmSetWindowAttribute(handle, TextColorAttribute, ref text, sizeof(uint));
    }

    private static uint ToColorRef(Color color) => (uint)(color.R | (color.G << 8) | (color.B << 16));

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref uint value, int valueSize);
}
