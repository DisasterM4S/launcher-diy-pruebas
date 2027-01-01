using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace LauncherDIY.App;

/// <summary>Small topmost notice shown over the emulator: after 15 minutes of play without saving, and what the Nuzlocke has to tell in SS Link.</summary>
public sealed class SaveReminderWindow : Window
{
    private static SaveReminderWindow? current;
    private readonly DispatcherTimer closer = new();

    private static string mark = "";

    public static bool Enabled { get; private set; } = true;

    public static void Start(string dataRoot)
    {
        mark = Path.Combine(dataRoot, "Sin aviso de guardar.txt");
        Enabled = !File.Exists(mark);
    }

    public static void Turn(bool on)
    {
        Enabled = on;
        try
        {
            if (on) File.Delete(mark);
            else File.WriteAllText(mark, "");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private SaveReminderWindow(string name, string title, string words, int seconds)
    {
        closer.Interval = TimeSpan.FromSeconds(seconds);
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowActivated = false;
        ShowInTaskbar = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        Title = name;

        var ok = new Button
        {
            Content = "Vale",
            Padding = new Thickness(18, 4, 18, 4),
            Margin = new Thickness(0, 12, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            FontWeight = FontWeights.SemiBold,
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        ok.Click += (_, _) => Close();

        var text = new StackPanel { MaxWidth = 340 };
        text.Children.Add(new TextBlock
        {
            Text = title,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 17,
            FontWeight = FontWeights.Bold,
            Foreground = Brushes.White,
        });
        text.Children.Add(new TextBlock
        {
            Text = words,
            FontSize = 14,
            Margin = new Thickness(0, 6, 0, 0),
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.FromRgb(0xDD, 0xE3, 0xF0)),
        });
        text.Children.Add(ok);

        Content = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(18, 14, 18, 14),
            Margin = new Thickness(10),
            BorderThickness = new Thickness(2),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xF5, 0xB7, 0x31)),
            Background = new LinearGradientBrush(
                Color.FromRgb(0x2A, 0x2F, 0x45), Color.FromRgb(0x1B, 0x1F, 0x2E), 90),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 12, ShadowDepth = 2, Opacity = 0.5 },
            Child = text,
        };

        MouseLeftButtonDown += (_, _) => { try { DragMove(); } catch (InvalidOperationException) { } };
        closer.Tick += (_, _) => Close();
        Loaded += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            Left = area.Right - ActualWidth - 12;
            Top = area.Bottom - ActualHeight - 12;
            closer.Start();
        };
        Closed += (_, _) =>
        {
            closer.Stop();
            if (ReferenceEquals(current, this)) current = null;
        };
    }

    /// <summary>Shows the notice, replacing any notice already on screen.</summary>
    public static void ShowReminder(int minutes, string menu) => Show("Aviso de guardado", $"💾  Llevas {(minutes == 1 ? "1 minuto" : $"{minutes} minutos")} sin guardar",
        $"Guarda desde el menú del juego ({menu} › Guardar) para no perder progreso.", 25);

    public static void ShowNotice(string title, string words) => Show("Aviso del Nuzlocke", title, words, 8);

    public static void ShowWarning(string name, string title, string words, int seconds) => Show(name, title, words, seconds);

    private static void Show(string name, string title, string words, int seconds)
    {
        current?.Close();
        current = new SaveReminderWindow(name, title, words, seconds);
        current.Show();
    }
}
