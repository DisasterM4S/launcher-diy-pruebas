using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// What tells apart the players and the groups of the tournament: a colour and initials for each one, a badge for each group.
internal static class TournamentLook
{
    public static readonly Color Gold = Color.FromRgb(0xF6, 0xC9, 0x55), Silver = Color.FromRgb(0xCF, 0xD6, 0xE4), Bronze = Color.FromRgb(0xE0, 0x9A, 0x66);

    private static readonly Color[] Players = Colors("#5BA8FF #FF7A6B #5FD39A #FFC24D #B48CFF #FF85C2 #4FD0DB #C3DC5A");
    private static readonly Color[] Groups = Colors("#CFA67C #5AA9F0 #F4C542 #66C97B #B585E8 #F27FB2 #F2804F #7C93F7");
    // Points of the outline and how deep it goes between them.
    private static readonly (int Points, double Depth)[] Shapes = [(6, .87), (8, .8), (4, .74), (5, .81), (12, .87), (6, .75), (10, .82), (7, .78)];

    private static readonly Geometry Cup = Frozen("F0 M7,3 H17 V5 H21 V8 C21,11 19,12.5 16.6,12.8 C15.8,14.3 14.6,15.2 13,15.6 V18 H16 V21 H8 V18 H11 V15.6 C9.4,15.2 8.2,14.3 7.4,12.8 C5,12.5 3,11 3,8 V5 H7 Z M7,7 H5 V8 C5,9.3 5.7,10.2 7,10.6 Z M17,7 V10.6 C18.3,10.2 19,9.3 19,8 V7 Z");
    private static readonly Geometry Crown = Frozen("M3,19 L2,7 L8,11 L12,4 L16,11 L22,7 L21,19 Z");

    private static Color[] Colors(string words) => words.Split(' ').Select(word => (Color)ColorConverter.ConvertFromString(word)).ToArray();

    private static Geometry Frozen(string path)
    {
        var shape = Geometry.Parse(path);
        shape.Freeze();
        return shape;
    }

    public static Color OfPlayer(int index) => Players[index % Players.Length];
    public static Color OfPlace(int place) => place switch { 1 => Gold, 2 => Silver, 3 => Bronze, _ => Color.FromRgb(0x5A, 0x5C, 0x7A) };
    public static Color OfGroup(string title, int index) => IsFinal(title) ? Gold : Groups[index % Groups.Length];

    // The one that decides it all has the cup instead of a number.
    private static bool IsFinal(string title) => new[] { "liga", "final", "campeon" }.Any(word => title.Contains(word, StringComparison.CurrentCultureIgnoreCase));

    public static SolidColorBrush Tint(Color color, byte alpha = 255) => new(Color.FromArgb(alpha, color.R, color.G, color.B));
    private static Color Mix(Color color, Color other, double part) => Color.FromRgb((byte)(color.R + (other.R - color.R) * part), (byte)(color.G + (other.G - color.G) * part), (byte)(color.B + (other.B - color.B) * part));
    private static LinearGradientBrush Relief(Color color) => new(Mix(color, System.Windows.Media.Colors.White, .35), Mix(color, System.Windows.Media.Colors.Black, .18), 60);

    public static Path Trophy(double size, Brush fill) => new() { Data = Cup, Fill = fill, Width = size, Height = size, Stretch = Stretch.Uniform };
    public static Path King(double size) => new() { Data = Crown, Fill = Tint(Gold), Width = size, Height = size * .8, Stretch = Stretch.Uniform };

    public static Grid Avatar(string player, Color color, double size)
    {
        var letters = new TextBlock { Text = player.Length > 1 ? player[..1].ToUpper(Spanish) + player[1..2].ToLower(Spanish) : player.ToUpper(Spanish), FontSize = size * .42, FontWeight = FontWeights.Bold,
            Foreground = Tint(Color.FromRgb(0x17, 0x1B, 0x23)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        return new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center, Children = {
            new Ellipse { Fill = Relief(color), Stroke = Glass(0x66), StrokeThickness = Math.Max(1, size / 26) }, letters } };
    }

    public static Grid Badge(string title, int index, double size)
    {
        var color = OfGroup(title, index);
        var final = IsFinal(title);
        var (points, depth) = final ? (16, .9) : Shapes[index % Shapes.Length];
        var ink = Tint(Color.FromRgb(0x17, 0x1B, 0x23));
        var digits = title.Split(' ')[^1];
        UIElement inside = final ? Trophy(size * .46, ink) : new TextBlock { Text = digits.Length <= 2 && digits.All(char.IsAsciiDigit) ? digits : $"{index + 1}", FontSize = size * .38, FontWeight = FontWeights.Bold, Foreground = ink };
        ((FrameworkElement)inside).HorizontalAlignment = HorizontalAlignment.Center;
        ((FrameworkElement)inside).VerticalAlignment = VerticalAlignment.Center;
        return new Grid { Width = size, Height = size, Children = {
            new Path { Data = Outline(points, depth, size, size / 2 - 1), Fill = Relief(Mix(color, System.Windows.Media.Colors.Black, .3)) },
            new Path { Data = Outline(points, depth, size, size * .41), Fill = Relief(color), Stroke = Glass(0x70), StrokeThickness = 1, StrokeLineJoin = PenLineJoin.Round },
            inside } };
    }

    private static StreamGeometry Outline(int points, double depth, double size, double reach)
    {
        var shape = new StreamGeometry();
        using (var pen = shape.Open())
            for (var i = 0; i < points * 2; i++)
            {
                var (angle, far) = (Math.PI * i / points - Math.PI / 2, i % 2 == 0 ? reach : reach * depth);
                var point = new Point(size / 2 + Math.Cos(angle) * far, size / 2 + Math.Sin(angle) * far);
                if (i == 0) pen.BeginFigure(point, true, true); else pen.LineTo(point, true, true);
            }
        shape.Freeze();
        return shape;
    }

    // Small words with a colour of their own.
    public static Border Pill(string words, Color color, double size = 12) => new() { CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 2, 9, 3), Background = Tint(color, 0x2E), BorderBrush = Tint(color, 0x88), BorderThickness = new Thickness(1),
        VerticalAlignment = VerticalAlignment.Center, Child = Text(words, size, "TextBrush", FontWeights.SemiBold) };

    public static Grid Rail(double part, double whole, Color color, double height = 5)
    {
        var rail = new Grid { Height = height };
        rail.ColumnDefinitions.Add(new() { Width = new GridLength(Math.Max(0, part), GridUnitType.Star) });
        rail.ColumnDefinitions.Add(new() { Width = new GridLength(Math.Max(part > 0 ? 0 : 1, whole - part), GridUnitType.Star) });
        var back = new Border { CornerRadius = new CornerRadius(height / 2), Background = Glass(0x1C) };
        Grid.SetColumnSpan(back, 2);
        rail.Children.Add(back);
        rail.Children.Add(new Border { CornerRadius = new CornerRadius(height / 2), Background = Tint(color) });
        return rail;
    }
}
