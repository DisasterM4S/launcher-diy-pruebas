using System.Windows;
using System.Windows.Media;

namespace LauncherDIY.App;

// Filled silhouettes of the consoles, recognisable at the size of the sidebar.
internal static class ConsoleShapes
{
    public static Geometry Of(string platform)
    {
        var shape = platform switch
        {
            "gb" => Cut(Geometry.Parse("M4,0 H40 Q44,0 44,4 V58 Q44,72 30,72 H4 Q0,72 0,68 V4 Q0,0 4,0 Z"),
                Box(5, 6, 34, 28, 3), Plus(12, 47, 13), Dot(35, 44, 4), Dot(26, 49, 4),
                Slash(24, 65), Slash(30, 63), Slash(36, 61)).With(Box(11, 11, 22, 18, 1)),
            "gbc" => Cut(Box(0, 0, 44, 72, 10), Geometry.Parse("M5,8 Q5,5 8,5 H36 Q39,5 39,8 V30 Q39,37 22,37 Q5,37 5,30 Z"),
                Plus(12, 48, 13), Dot(35, 45, 4), Dot(26, 49, 4),
                Dot(29, 60, 1.6), Dot(34, 60, 1.6), Dot(39, 60, 1.6), Dot(31, 65, 1.6), Dot(36, 65, 1.6)).With(Box(11, 10, 22, 20, 1)),
            "gba" => Cut(Union(Box(0, 6, 88, 42, 18), Box(8, 0, 22, 16, 6), Box(58, 0, 22, 16, 6), Box(14, 36, 60, 16, 7)),
                Box(24, 10, 40, 32, 3), Plus(12, 25, 13), Dot(80, 22, 4), Dot(71, 28, 4), Box(8, 36, 9, 2.6, 1.3)).With(Box(29, 15, 30, 22, 1)),
            "ds" => Cut(Union(Box(0, 0, 68, 34, 5), Box(0, 38, 68, 34, 5), Box(8, 32, 14, 8, 0), Box(46, 32, 14, 8, 0)),
                Box(16, 5, 36, 25, 2), Box(16, 43, 36, 25, 2), Plus(8, 52, 10), Dot(60, 47, 2.2), Dot(60, 57, 2.2), Dot(56, 52, 2.2), Dot(64, 52, 2.2),
                Dot(6, 12, 1.5), Dot(11, 12, 1.5), Dot(6, 18, 1.5), Dot(11, 18, 1.5), Dot(57, 12, 1.5), Dot(62, 12, 1.5), Dot(57, 18, 1.5), Dot(62, 18, 1.5)),
            "dsi" => Cut(Union(Box(0, 2, 76, 31, 3), Box(0, 37, 76, 31, 3), Box(10, 32, 56, 6, 0)),
                Box(14, 6, 48, 24, 1), Box(14, 41, 48, 24, 1), Dot(69, 9, 3), Plus(7, 48, 9), Dot(69, 44, 2), Dot(69, 52, 2), Dot(66, 48, 2), Dot(72, 48, 2)),
            "3ds" => Cut(Union(Box(0, 0, 80, 34, 5), Box(4, 38, 72, 34, 5), Box(14, 32, 52, 8, 0)),
                Box(9, 5, 62, 25, 2), Box(22, 42, 36, 22, 1), Dot(13, 48, 5.5), Plus(13, 62, 9), Dot(67, 44, 2.2), Dot(67, 54, 2.2), Dot(63, 49, 2.2), Dot(71, 49, 2.2),
                Box(32, 67, 16, 2.4, 1.2)).With(Dot(13, 48, 3)),
            "wii" => Cut(Union(Box(6, 0, 22, 60, 2), Geometry.Parse("M0,72 L4,57 H30 L34,72 Z"), Box(46, 4, 18, 68, 4)),
                Box(9.5, 8, 3, 32, 1.5), Dot(21, 50, 2), Plus(55, 14, 11), Dot(55, 30, 4.5), Dot(55, 55, 2.6), Dot(55, 63, 2.6), Box(49, 40, 12, 2, 1)),
            "wii-u" => Cut(Box(0, 0, 100, 56, 14),
                Box(24, 9, 52, 34, 2), Dot(12, 15, 6), Dot(88, 15, 6), Plus(12, 34, 12), Dot(88, 28, 2.6), Dot(88, 40, 2.6), Dot(82, 34, 2.6), Dot(94, 34, 2.6),
                Box(43, 47.5, 14, 3.5, 1.7)).With(Union(Dot(12, 15, 3.4), Dot(88, 15, 3.4))),
            "switch" => Cut(Union(Box(22, 0, 56, 50, 0), Geometry.Parse("M20,0 V50 H14 Q0,50 0,36 V14 Q0,0 14,0 Z"),
                    Geometry.Parse("M80,0 V50 H86 Q100,50 100,36 V14 Q100,0 86,0 Z")),
                Box(27, 5, 46, 40, 2), Dot(10, 14, 4.6), Dot(90, 32, 4.6), Dot(10, 27, 2), Dot(10, 37, 2), Dot(5, 32, 2), Dot(15, 32, 2),
                Dot(90, 9, 2), Dot(90, 19, 2), Dot(85, 14, 2), Dot(95, 14, 2)),
            "pc" => Cut(Union(Box(0, 0, 92, 58, 6), Box(38, 56, 16, 10, 0), Box(24, 64, 44, 6, 3)), Box(6, 6, 80, 46, 2))
                .With(Cut(Dot(46, 29, 16), Box(29, 27.4, 34, 3.2, 0), Dot(46, 29, 6.4)).With(Dot(46, 29, 3.6))),
            _ => Cut(Union(Box(18, 0, 74, 56, 4), Box(0, 0, 14, 56, 7), Box(96, 0, 14, 56, 7)),
                Box(22, 5, 66, 46, 1), Dot(7, 13, 4.6), Dot(103, 34, 4.6), Dot(7, 30, 1.8), Dot(7, 38, 1.8), Dot(3.4, 34, 1.8), Dot(10.6, 34, 1.8),
                Dot(103, 9, 1.8), Dot(103, 17, 1.8), Dot(99.4, 13, 1.8), Dot(106.6, 13, 1.8), Box(100, 45, 6, 5, 1))
                .With(Geometry.Parse("M44,14 H66 V31 H51 V36 H66 V42 H44 V25 H59 V20 H44 Z")),
        };
        shape.Freeze();
        return shape;
    }

    private static Geometry Box(double x, double y, double width, double height, double radius) =>
        new RectangleGeometry(new Rect(x, y, width, height), radius, radius);

    private static Geometry Dot(double x, double y, double radius) => new EllipseGeometry(new Point(x, y), radius, radius);

    private static Geometry Plus(double x, double y, double size)
    {
        double half = size / 2, thick = size / 3;
        return Union(Box(x - half, y - thick / 2, size, thick, 0.6), Box(x - thick / 2, y - half, thick, size, 0.6));
    }

    private static Geometry Slash(double x, double y)
    {
        var slash = Box(x - 1.3, y - 4.5, 2.6, 9, 1.3);
        slash.Transform = new RotateTransform(30, x, y);
        return slash;
    }

    private static Geometry Union(params Geometry[] parts) =>
        parts.Aggregate((all, part) => Geometry.Combine(all, part, GeometryCombineMode.Union, null));

    private static Geometry Cut(Geometry body, params Geometry[] holes) =>
        Geometry.Combine(body, Union(holes), GeometryCombineMode.Exclude, null);

    private static Geometry With(this Geometry body, Geometry part) => Union(body, part);
}
