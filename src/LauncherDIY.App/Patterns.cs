using System.Windows;
using System.Windows.Media;
using static LauncherDIY.App.ConsoleIntro;

namespace LauncherDIY.App;

// The drawings won in the capsules for the back of the cards and for the wrap of the packs.
internal static class Patterns
{
    private static Color Rgb(uint color) => CardFace.Rgb(color);

    // The whole back of a card. Null: the one of the app.
    public static void Back(DrawingContext on, string? look)
    {
        const double wide = CardFace.Wide, tall = CardFace.Tall;
        Point middle = new(wide / 2, tall / 2);
        var inside = new Rect(2, 2, wide - 4, tall - 4);
        var shape = new RectangleGeometry(inside, 10, 10);
        shape.Freeze();
        var (paper, edge) = look switch
        {
            "dorso-super" => (CoverRing.Fade(60, Rgb(0x3F8EE6), Rgb(0x1E4C9C)), Rgb(0xE9F3FF)),
            "dorso-ultra" => (CoverRing.Fade(60, Rgb(0x3D3F4C), Rgb(0x17181F)), Rgb(0xFFCF3A)),
            "dorso-rombos" => (CoverRing.Fade(60, Rgb(0xB8324F), Rgb(0x6A1734)), Rgb(0xFFE6D8)),
            "dorso-hojas" => (CoverRing.Fade(60, Rgb(0x3F8F5C), Rgb(0x174532)), Rgb(0xE3F7D8)),
            "dorso-pixel" => (CoverRing.Fade(90, Rgb(0x9BBC3A), Rgb(0x7C9A2A)), Rgb(0x1F3B1C)),
            "dorso-noche" => (CoverRing.Fade(75, Rgb(0x0E1240), Rgb(0x3A2A7A), Rgb(0xA0508E)), Rgb(0xDCE3FF)),
            "dorso-holo" => (CoverRing.Fade(35, Rgb(0xFFB8D8), Rgb(0xC9B6FF), Rgb(0x9FE3FF), Rgb(0xB6FFD9), Rgb(0xFFF3B0), Rgb(0xFFB8D8)), Colors.White),
            "dorso-master" => (CoverRing.Fade(60, Rgb(0x8E4BD8), Rgb(0x48207F)), Rgb(0xF4E6FF)),
            "dorso-safari" => (CoverRing.Fade(60, Rgb(0x6E9A45), Rgb(0x3F6628)), Rgb(0xF3E8C2)),
            "dorso-caramelo" => (CoverRing.Fade(60, Rgb(0xFFF4F2), Rgb(0xFFDCE0)), Rgb(0xE83E55)),
            "dorso-corazones" => (CoverRing.Fade(60, Rgb(0xFF9DBB), Rgb(0xD6487E)), Rgb(0xFFF0F5)),
            "dorso-lujo" => (CoverRing.Fade(60, Rgb(0x35323F), Rgb(0x121117)), Rgb(0xE8B84A)),
            "dorso-circuito" => (CoverRing.Fade(60, Rgb(0x0F5A4C), Rgb(0x08302E)), Rgb(0x7DF5C1)),
            "dorso-rayo" => (CoverRing.Fade(90, Rgb(0x141B3F), Rgb(0x3B3F86), Rgb(0x6A4FA8)), Rgb(0xFFE66B)),
            "dorso-oro" => (CoverRing.Fade(50, Rgb(0xFFEFA8), Rgb(0xD59A26), Rgb(0xFFE07A), Rgb(0xA86E12), Rgb(0xF3C04A)), Rgb(0xFFF6D0)),
            _ => (CoverRing.Fade(60, Rgb(0x3D4FA8), Rgb(0x232C66)), Rgb(0xE9ECFF)),
        };
        on.DrawGeometry(paper, null, shape);
        on.PushClip(shape);
        Color? ball = null;
        switch (look)
        {
            case "dorso-super":
                foreach (var side in new[] { -1, 1 })
                {
                    on.PushTransform(new RotateTransform(side * 28, middle.X, middle.Y));
                    on.DrawRectangle(Ink(Rgb(0xE63E45), 0.85), null, new Rect(middle.X - 13, -60, 26, 118));
                    on.Pop();
                }
                ball = Rgb(0x2F7FD8);
                break;
            case "dorso-ultra":
                foreach (var side in new[] { -1, 1 }) on.DrawLine(Line(Rgb(0xFFCF3A), 1, 15), new(middle.X + side * 34, 0), new(middle.X + side * 34, middle.Y));
                on.DrawLine(Line(Rgb(0xFFCF3A), 1, 11), new(middle.X - 40, 46), new(middle.X + 40, 46));
                on.DrawRectangle(Ink(Rgb(0xF1F1F6), 0.95), null, new Rect(0, middle.Y, wide, middle.Y));
                on.DrawRectangle(Ink(Rgb(0x17181F)), null, new Rect(0, middle.Y - 5, wide, 10));
                ball = Rgb(0x2A2B33);
                break;
            case "dorso-rombos":
                Diamonds(on, wide, tall, 25, Rgb(0xFFC2A8), 0.34);
                on.DrawGeometry(Ink(Rgb(0x6A1734)), Line(Rgb(0xFFE6D8), 0.9, 2), Diamond(middle, 50, 66));
                break;
            case "dorso-hojas":
                for (var i = 0; i < 34; i++) Leaf(on, new(Chance(i, 1) * wide, Chance(i, 2) * tall), 13 + Chance(i, 3) * 14, Chance(i, 4) * 360, Mix(Rgb(0x2C6B46), Rgb(0xA8DB7E), Chance(i, 5)), 0.75);
                Glow(on, middle, 66, Rgb(0x123826), 0.95);
                break;
            case "dorso-pixel":
                for (var y = 0; y < 21; y++)
                    for (var x = 0; x < 15; x++)
                        if ((x + y) % 2 == 0) on.DrawRectangle(Ink(Rgb(0x5C7A22), 0.32 + 0.25 * Chance(x, y)), null, new Rect(x * 10, y * 10, 10, 10));
                Pixels(on, middle, 8);
                break;
            case "dorso-noche":
                for (var i = 0; i < 60; i++) on.DrawEllipse(Ink(Colors.White, 0.35 + 0.65 * Chance(i, 4)), null, new(Chance(i, 1) * wide, Chance(i, 2) * tall), 0.5 + Chance(i, 3) * 1.1, 0.5 + Chance(i, 3) * 1.1);
                for (var i = 0; i < 7; i++) CardFace.Spark(on, new(16 + Chance(i, 11) * 118, 18 + Chance(i, 12) * 174), 4 + Chance(i, 13) * 6, Colors.White, 0.9);
                // The moon.
                on.DrawGeometry(Ink(Rgb(0xFFF0B8)), null, Geometry.Combine(new EllipseGeometry(middle, 34, 34), new EllipseGeometry(middle + new Vector(15, -10), 29, 29), GeometryCombineMode.Exclude, null));
                break;
            case "dorso-holo":
                for (var i = 0; i < 15; i++) on.DrawLine(Line(Colors.White, 0.12 + 0.3 * Chance(i, 8), 3 + Chance(i, 9) * 12), new(i * 24 - 110, tall), new(i * 24 + 40, 0));
                for (var i = 0; i < 20; i++) CardFace.Spark(on, new(10 + Chance(i, 21) * 130, 10 + Chance(i, 22) * 190), 2.5 + Chance(i, 23) * 5, Colors.White, 0.95);
                ball = Rgb(0xC08BFF);
                break;
            case "dorso-safari":
                for (var i = 0; i < 30; i++) on.DrawEllipse(Ink(i % 3 == 0 ? Rgb(0xC9B06A) : i % 3 == 1 ? Rgb(0x2C4A1C) : Rgb(0x86B257), 0.75), null, new(Chance(i, 1) * wide, Chance(i, 2) * tall), 12 + Chance(i, 3) * 16, 8 + Chance(i, 4) * 10);
                ball = Rgb(0x5B8A3C);
                break;
            case "dorso-caramelo":
                for (var i = -8; i < 12; i++) on.DrawLine(Line(i % 2 == 0 ? Rgb(0xE83E55) : Rgb(0xFF9BAA), i % 2 == 0 ? 0.95 : 0.55, i % 2 == 0 ? 13 : 4), new(i * 21, tall + 6), new(i * 21 + 120, -6));
                Glow(on, middle, 62, Colors.White, 0.9);
                break;
            case "dorso-corazones":
                for (var y = 0; y < 9; y++)
                    for (var x = 0; x < 6; x++) Heart(on, new(x * 28 + y % 2 * 14 + 3, y * 25 + 6), 8, (x + y) % 2 == 0 ? -12 : 12, Colors.White, (x + y) % 2 == 0 ? 0.55 : 0.28);
                Heart(on, middle + new Vector(0, 3), 47, 0, Rgb(0xFFF0F5), 1);
                Heart(on, middle + new Vector(0, 3), 39, 0, Rgb(0xE8487E), 1);
                break;
            case "dorso-lujo":
                foreach (var y in new[] { 38.0, tall - 38 })
                {
                    on.DrawLine(Line(Rgb(0xE8B84A), 1, 15), new(0, y), new(wide, y));
                    on.DrawLine(Line(Rgb(0xD83A3F), 1, 9), new(0, y), new(wide, y));
                }
                Rays(on, middle, 150, Rgb(0xE8B84A), 0.1);
                ball = Rgb(0x2A2833);
                break;
            case "dorso-circuito":
                Circuit(on, wide, tall, Rgb(0x7DF5C1), 0.55);
                Glow(on, middle, 60, Rgb(0x08302E), 0.95);
                ball = Rgb(0x1FA583);
                break;
            case "dorso-rayo":
                for (var i = 0; i < 12; i++) Glow(on, new(Chance(i, 1) * wide, Chance(i, 2) * 70), 34 + Chance(i, 3) * 22, Rgb(0x8A8FC8), 0.5);
                Bolt(on, new(34, 56), 62, 12, Rgb(0xFFF6B0), 0.55);
                Bolt(on, new(118, 60), 70, -10, Rgb(0xFFF6B0), 0.55);
                Glow(on, middle, 84, Rgb(0xFFE66B), 0.55);
                Bolt(on, middle - new Vector(0, 62), 128, 0, Rgb(0xFFE66B), 1);
                break;
            case "dorso-oro":
                foreach (var side in new[] { -1, 1 })
                    foreach (var up in new[] { -1, 1 })
                        for (var i = 1; i <= 5; i++) on.DrawEllipse(null, Line(Rgb(0x7E4F08), 0.55, 1.4), new(middle.X + side * 64, middle.Y + up * 94), i * 11, i * 11);
                on.DrawGeometry(CoverRing.Fade(70, Rgb(0x3A2408), Rgb(0x6E4610)), Line(Rgb(0xFFF6D0), 1, 2), Diamond(middle, 54, 72));
                on.DrawGeometry(null, Line(Rgb(0xFFDF7E), 0.8, 1), Diamond(middle, 47, 63));
                for (var i = 0; i < 14; i++) CardFace.Spark(on, new(12 + Chance(i, 21) * 126, 14 + Chance(i, 22) * 182), 3 + Chance(i, 23) * 5, Colors.White, 0.9);
                break;
            case "dorso-master":
                foreach (var side in new[] { -1, 1 })
                {
                    on.DrawEllipse(Ink(Rgb(0xFF7AC0), 0.95), null, new(middle.X + side * 62, 34), 32, 32);
                    on.DrawEllipse(Ink(Rgb(0xFF7AC0), 0.4), null, new(middle.X + side * 62, tall - 34), 32, 32);
                }
                Rays(on, middle, 150, Colors.White, 0.1);
                Letters(on, "M", new(middle.X, 44), 38);
                ball = Rgb(0x7B3FC4);
                break;
        }
        on.Pop();
        on.DrawRoundedRectangle(null, Line(edge, 0.9, 4), inside, 10, 10);
        if (look != "dorso-pixel") on.DrawRoundedRectangle(null, Line(Colors.White, 0.25, 1.5), new Rect(11, 11, wide - 22, tall - 22), 6, 6);
        if (look is not (null or "dorso-super" or "dorso-ultra" or "dorso-holo" or "dorso-master" or "dorso-safari" or "dorso-caramelo" or "dorso-lujo" or "dorso-circuito"))
        {
            if (look is "dorso-rombos" or "dorso-hojas" or "dorso-oro") Ball(on, middle.X, middle.Y, 27);
            return;
        }
        Glow(on, middle, 74, Colors.White, 0.28);
        Ball(on, middle.X, middle.Y, 37, top: ball);
    }

    // Over the colours of the pack, in place of its rays: each theme keeps being told by its colours.
    public static void Wrap(DrawingContext on, string look, double wide, double tall)
    {
        switch (look)
        {
            case "sobre-rayas":
                for (var i = -6; i < 9; i++) on.DrawLine(Line(Colors.White, i % 2 == 0 ? 0.24 : 0.1, 13), new(i * 30, tall + 10), new(i * 30 + 150, -10));
                break;
            case "sobre-lunares":
                for (var y = 0; y < 13; y++)
                    for (var x = 0; x < 9; x++) on.DrawEllipse(Ink(Colors.White, 0.3), null, new(x * 24 + (y % 2) * 12 - 4, y * 21 + 8), 6, 6);
                break;
            case "sobre-olas":
                for (var row = 0; row < 9; row++)
                {
                    var wave = new StreamGeometry();
                    using (var line = wave.Open())
                    {
                        line.BeginFigure(new(-20, 40 + row * 27), true, true);
                        for (var x = -20; x <= wide + 20; x += 6) line.LineTo(new(x, 40 + row * 27 + Math.Sin(x / 17.0 + row * 1.3) * 8), true, true);
                        line.LineTo(new(wide + 20, tall + 10), false, false);
                        line.LineTo(new(-20, tall + 10), false, false);
                    }
                    wave.Freeze();
                    on.DrawGeometry(Ink(row % 2 == 0 ? Colors.White : Colors.Black, 0.085), Line(Colors.White, 0.4, 1.8), wave);
                }
                break;
            case "sobre-rombos":
                Diamonds(on, wide, tall, 30, Colors.White, 0.24);
                break;
            case "sobre-llamas":
                foreach (var (row, color, alpha) in new[] { (0, Rgb(0xE8401F), 0.85), (1, Rgb(0xFF8A2B), 0.9), (2, Rgb(0xFFD84F), 0.95) })
                {
                    var fire = new StreamGeometry();
                    using (var line = fire.Open())
                    {
                        const int tongues = 7;
                        line.BeginFigure(new(-6, tall), true, true);
                        for (var i = 0; i < tongues; i++)
                        {
                            double left = -6 + (wide + 12) * i / tongues, step = (wide + 12) / tongues, high = (150 - row * 42) * (0.55 + 0.45 * Chance(i, 40 + row));
                            line.BezierTo(new(left + step * 0.05, tall - high * 0.6), new(left + step * 0.75, tall - high * 0.55), new(left + step * 0.5, tall - high), false, true);
                            line.BezierTo(new(left + step * 1.15, tall - high * 0.55), new(left + step * 0.8, tall - high * 0.35), new(left + step, tall - 26), false, true);
                        }
                        line.LineTo(new(wide + 6, tall), false, false);
                    }
                    fire.Freeze();
                    on.DrawGeometry(Ink(color, alpha), null, fire);
                }
                break;
            case "sobre-pixel":
                for (var y = 0; y < 27; y++)
                    for (var x = 0; x < 18; x++)
                    {
                        // Denser towards the edges.
                        var far = Math.Abs(x - 8.5) / 9 * 0.6 + Math.Abs(y - 12) / 13.0 * 0.4;
                        if (Chance(x, y + 60) < far * 0.95) on.DrawRectangle(Ink(Chance(x, y) > 0.4 ? Colors.White : Colors.Black, 0.1 + 0.25 * Chance(x + 9, y)), null, new Rect(x * 10, y * 10, 10, 10));
                    }
                break;
            case "sobre-galaxia":
                on.DrawRectangle(Ink(Rgb(0x0B0930), 0.72), null, new Rect(0, 0, wide, tall));
                foreach (var (x, y, size, color) in new[] { (30.0, 60.0, 110.0, 0xC04BFFu), (160.0, 110.0, 120.0, 0x3F7BFFu), (60.0, 210.0, 120.0, 0xFF5FA8u), (150.0, 240.0, 80.0, 0x4FE0FFu) }) Glow(on, new(x, y), size, Rgb(color), 0.6);
                for (var i = 0; i < 110; i++) on.DrawEllipse(Ink(Colors.White, 0.4 + 0.6 * Chance(i, 4)), null, new(Chance(i, 1) * wide, Chance(i, 2) * tall), 0.4 + Chance(i, 3) * 1.2, 0.4 + Chance(i, 3) * 1.2);
                for (var i = 0; i < 9; i++) CardFace.Spark(on, new(10 + Chance(i, 31) * 160, 34 + Chance(i, 32) * 200), 4 + Chance(i, 33) * 7, Colors.White, 0.9);
                break;
            case "sobre-corazones":
                for (var y = 0; y < 11; y++)
                    for (var x = 0; x < 7; x++) Heart(on, new(x * 32 + y % 2 * 16 - 4, y * 26 + 8), 9 + (x + y) % 3 * 2, (x + y) % 2 == 0 ? -14 : 14, Colors.White, 0.32);
                break;
            case "sobre-estrellas":
                for (var i = 0; i < 46; i++) Star(on, new(Chance(i, 1) * wide, Chance(i, 2) * tall), 5 + Chance(i, 3) * 11, Chance(i, 4) * 72, i % 3 == 0 ? Rgb(0xFFF0A6) : Colors.White, 0.28 + Chance(i, 5) * 0.32);
                break;
            case "sobre-damero":
                for (var y = 0; y < 14; y++)
                    for (var x = 0; x < 9; x++) on.DrawRectangle(Ink((x + y) % 2 == 0 ? Colors.White : Colors.Black, (x + y) % 2 == 0 ? 0.26 : 0.16), null, new Rect(x * 20, y * 20, 20, 20));
                break;
            case "sobre-nieve":
                for (var i = 0; i < 26; i++) Flake(on, new(Chance(i, 1) * wide, Chance(i, 2) * tall), 7 + Chance(i, 3) * 13, Chance(i, 4) * 60, 0.45 + Chance(i, 5) * 0.4);
                break;
            case "sobre-hojas":
                for (var i = 0; i < 60; i++) Leaf(on, new(Chance(i, 1) * wide, Chance(i, 2) * tall), 12 + Chance(i, 3) * 15, Chance(i, 4) * 360, Mix(Rgb(0x2C6B46), Rgb(0xB9E88C), Chance(i, 5)), 0.62);
                break;
            case "sobre-circuito":
                Circuit(on, wide, tall, Colors.White, 0.42);
                break;
            case "sobre-rayos":
                on.DrawRectangle(Ink(Rgb(0x0D1030), 0.55), null, new Rect(0, 0, wide, tall));
                foreach (var (x, y, size, turn) in new[] { (30.0, 26.0, 96.0, 12.0), (150.0, 30.0, 110.0, -12.0), (22.0, 140.0, 104.0, -8.0), (160.0, 146.0, 98.0, 10.0), (92.0, 190.0, 70.0, 4.0) })
                {
                    Glow(on, new(x, y + size / 2), size * 0.7, Rgb(0xB9A4FF), 0.45);
                    Bolt(on, new(x, y), size, turn, Rgb(0xFFF3A0), 0.95);
                }
                break;
            case "sobre-holo":
                on.PushOpacity(0.62);
                on.DrawRectangle(CoverRing.Fade(38, Rgb(0xFF7EB6), Rgb(0xB79BFF), Rgb(0x6FD6FF), Rgb(0x86F7C0), Rgb(0xFFF08A), Rgb(0xFF9E7E), Rgb(0xFF7EB6)), null, new Rect(0, 0, wide, tall));
                on.Pop();
                for (var i = 0; i < 16; i++) on.DrawLine(Line(Colors.White, 0.1 + 0.32 * Chance(i, 8), 2 + Chance(i, 9) * 13), new(i * 26 - 130, tall), new(i * 26 + 50, 0));
                for (var i = 0; i < 22; i++) CardFace.Spark(on, new(6 + Chance(i, 21) * 168, 30 + Chance(i, 22) * 205), 2.5 + Chance(i, 23) * 6, Colors.White, 0.9);
                break;
        }
    }

    private static void Diamonds(DrawingContext on, double wide, double tall, double size, Color color, double alpha)
    {
        for (var row = 0; row * size * 0.75 < tall + size; row++)
            for (var x = 0; x * size < wide + size; x++)
                on.DrawGeometry(row % 2 == 0 ? Ink(color, alpha * 0.55) : null, Line(color, alpha, 1.3), Diamond(new(x * size + row % 2 * size / 2, row * size * 0.75), size * 0.4, size * 0.62));
    }

    private static StreamGeometry Diamond(Point at, double wide, double tall)
    {
        var shape = new StreamGeometry();
        using (var line = shape.Open())
        {
            line.BeginFigure(new(at.X, at.Y - tall), true, true);
            line.PolyLineTo([new(at.X + wide, at.Y), new(at.X, at.Y + tall), new(at.X - wide, at.Y)], true, true);
        }
        shape.Freeze();
        return shape;
    }

    private static readonly Geometry HeartShape = Frozen("M0,1 C-1.6,-0.1 -0.9,-1.2 0,-0.4 C0.9,-1.2 1.6,-0.1 0,1 Z"), BoltShape = Frozen("M0.08,0 L-0.3,0.56 L-0.04,0.56 L-0.2,1 L0.3,0.4 L0.03,0.4 L0.26,0 Z"),
        StarShape = Frozen("M0,-1 L0.26,-0.36 L0.95,-0.31 L0.42,0.14 L0.59,0.81 L0,0.44 L-0.59,0.81 L-0.42,0.14 L-0.95,-0.31 L-0.26,-0.36 Z");

    private static Geometry Frozen(string shape)
    {
        var geometry = Geometry.Parse(shape);
        geometry.Freeze();
        return geometry;
    }

    internal static void Heart(DrawingContext on, Point at, double size, double turn, Color color, double alpha) => Put(on, HeartShape, at, size, turn, color, alpha);
    internal static void Star(DrawingContext on, Point at, double size, double turn, Color color, double alpha) => Put(on, StarShape, at, size, turn, color, alpha);
    // At: its upper end.
    internal static void Bolt(DrawingContext on, Point at, double size, double turn, Color color, double alpha) => Put(on, BoltShape, at, size, turn, color, alpha);

    private static void Put(DrawingContext on, Geometry shape, Point at, double size, double turn, Color color, double alpha)
    {
        if (alpha <= 0.004 || size <= 0) return;
        var place = Matrix.Identity;
        place.Scale(size, size);
        place.Rotate(turn);
        place.Translate(at.X, at.Y);
        on.PushTransform(new MatrixTransform(place));
        on.DrawGeometry(Ink(color, alpha), null, shape);
        on.Pop();
    }

    private static void Flake(DrawingContext on, Point at, double size, double turn, double alpha)
    {
        var pen = Line(Colors.White, alpha, Math.Max(1, size * 0.11));
        for (var i = 0; i < 6; i++)
        {
            Vector Way(double degrees) => new(Math.Cos(degrees * Math.PI / 180), Math.Sin(degrees * Math.PI / 180));
            var angle = turn + i * 60;
            on.DrawLine(pen, at, at + Way(angle) * size);
            foreach (var side in new[] { -45, 45 }) on.DrawLine(pen, at + Way(angle) * size * 0.58, at + Way(angle) * size * 0.58 + Way(angle + side) * size * 0.34);
        }
    }

    // Tracks that turn at half a right angle and end in a point.
    private static void Circuit(DrawingContext on, double wide, double tall, Color color, double alpha)
    {
        Pen thin = Line(color, alpha, 2);
        for (var i = 0; i < 24; i++)
        {
            Point at = new(Math.Round(Chance(i, 1) * wide / 12) * 12, Math.Round(Chance(i, 2) * tall / 12) * 12);
            var side = i % 2 == 0 ? 1 : -1;
            double down = 18 + Math.Round(Chance(i, 3) * 4) * 12, slope = 12 + Math.Round(Chance(i, 4) * 2) * 12;
            Point one = at + new Vector(0, down), two = one + new Vector(side * slope, slope), end = two + new Vector(0, 14);
            on.DrawLine(thin, at, one);
            on.DrawLine(thin, one, two);
            on.DrawLine(thin, two, end);
            foreach (var point in new[] { at, end }) on.DrawEllipse(Ink(color, alpha), null, point, 4, 4);
        }
        for (var i = 0; i < 5; i++) on.DrawRoundedRectangle(Ink(color, alpha * 0.5), thin, new Rect(Math.Round(Chance(i, 31) * 10) * 14, Math.Round(Chance(i, 32) * 14) * 16, 26, 18), 3, 3);
    }

    internal static void Leaf(DrawingContext on, Point at, double size, double turn, Color color, double alpha)
    {
        var shape = new StreamGeometry();
        using (var line = shape.Open())
        {
            line.BeginFigure(new(-size, 0), true, true);
            line.QuadraticBezierTo(new(0, -size * 0.8), new(size, 0), true, true);
            line.QuadraticBezierTo(new(0, size * 0.8), new(-size, 0), true, true);
        }
        shape.Freeze();
        on.PushTransform(new TranslateTransform(at.X, at.Y));
        on.PushTransform(new RotateTransform(turn));
        on.DrawGeometry(Ink(color, alpha), Line(Mix(color, Colors.Black, 0.4), alpha, 0.9), shape);
        on.DrawLine(Line(Mix(color, Colors.Black, 0.4), alpha, 0.9), new(-size, 0), new(size * 0.8, 0));
        on.Pop();
        on.Pop();
    }

    private static void Rays(DrawingContext on, Point at, double far, Color color, double alpha)
    {
        for (var i = 0; i < 12; i++) on.DrawLine(Line(color, alpha, 11), at, at + new Vector(Math.Cos(i * Math.PI / 6 + 0.2), Math.Sin(i * Math.PI / 6 + 0.2)) * far);
    }

    // A ball as the first consoles drew it.
    private static void Pixels(DrawingContext on, Point at, double size)
    {
        string[] rows = ["...XXXX...", ".XX####XX.", ".X######X.", "X########X", "X###XX###X", "XXXXooXXXX", "XoooXXoooX", ".XooooooX.", ".XXooooXX.", "...XXXX..."];
        for (var y = 0; y < rows.Length; y++)
            for (var x = 0; x < rows[y].Length; x++)
                if (rows[y][x] is not '.' and var dot)
                    on.DrawRectangle(Ink(dot switch { 'X' => Rgb(0x1F3B1C), '#' => Rgb(0x4E6B1E), _ => Rgb(0xDCEB9A) }), null, new Rect(at.X + (x - 5) * size, at.Y + (y - 5) * size, size + 0.3, size + 0.3));
    }

    private static void Letters(DrawingContext on, string words, Point middle, double size)
    {
        var text = new FormattedText(words, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.Black, FontStretches.Normal), size, Brushes.White, 1);
        on.DrawText(text, new Point(middle.X - text.Width / 2, middle.Y - text.Height / 2));
    }
}
