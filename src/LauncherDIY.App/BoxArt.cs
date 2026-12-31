using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LauncherDIY.App;

// What is printed on the box of a game, or on its cartridge. The cover is the only part that exists: the spine and the back
// are drawn here, with the colours of the game and what has been played.
internal sealed record BoxArt(BoxArt.Shape Kind, double Width, double Height, double Depth, Color Body, BitmapSource Front, BitmapSource Back, BitmapSource? Spine, BitmapSource? Edge = null)
{
    // Case: of plastic, with a sheet inside. Carton: printed all over. Cartridge: the label is the cover.
    public enum Shape { Case, Carton, Cartridge }

    public sealed record Words(string Name, string Console, string PlatformId, IReadOnlyList<string> Facts, string? Code);

    private static readonly CultureInfo Spanish = new("es-ES");
    private static readonly Typeface Plain = Face(FontWeights.Normal), Bold = Face(FontWeights.Bold);

    private static Typeface Face(FontWeight weight) => new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, weight, FontStretches.Normal);

    // Can be called from any thread. Accent: the colour of the game, or of its console. Legend: for the games without a cover.
    public static BoxArt Make(Words words, BitmapSource? cover, BitmapSource? legend, bool pixels, Color accent)
    {
        var kind = words.PlatformId switch { "gb" or "gbc" => Shape.Cartridge, "gba" => Shape.Carton, _ => Shape.Case };
        // Height by width of a game without a cover, and how thick they are.
        var (ratio, thick) = words.PlatformId switch
        {
            "gb" or "gbc" => (1.14, 0.13), "gba" => (1, 0.18), "ds" or "dsi" or "3ds" => (0.89, 0.12), "switch" or "switch-2" => (1.62, 0.11), _ => (1.41, 0.11),
        };
        if (cover is not null && kind != Shape.Cartridge) ratio = Math.Clamp((double)cover.PixelHeight / cover.PixelWidth, 0.6, 1.9);
        var (width, height) = ratio > 1 ? (1 / ratio, 1.0) : (1.0, ratio);
        var body = words.PlatformId switch
        {
            "ds" or "dsi" => Color.FromRgb(0x26, 0x27, 0x2C), "3ds" or "wii" => Color.FromRgb(0xE6, 0xE8, 0xEE), "wii-u" => Color.FromRgb(0x4B, 0xA9, 0xDD),
            "switch" => Color.FromRgb(0xD3, 0xD6, 0xDD), "switch-2" => Color.FromRgb(0xD6, 0x3A, 0x42), "gb" or "gbc" => Vivid(accent), _ => Mix(accent, Colors.Black, 0.55),
        };
        const double big = 460;
        Size front = new(Math.Round(width * big), Math.Round(height * big)), side = new(Math.Round(thick * big), Math.Round(height * big));
        var art = cover ?? Draw(new Size(420, Math.Round(420 * (kind == Shape.Cartridge ? 1 : ratio))), (context, size) => Sheet(context, size, words, legend, pixels, accent));
        return kind == Shape.Cartridge
            ? new(kind, width, height, thick, body, Draw(front, (context, size) => Cartridge(context, size, words, art, body)), Draw(front, (context, size) => CartridgeBack(context, size, words, body)), null)
            : new(kind, width, height, thick, body, Draw(front, (context, size) => PrintFront(context, size, art, body, kind)), Draw(front, (context, size) => PrintBack(context, size, words, cover ?? legend, accent, body, kind)),
                Draw(side, (context, size) => Side(context, size, words, accent, kind)), kind == Shape.Case ? CaseEdge(body) : null);
    }

    private static BitmapSource Draw(Size size, Action<DrawingContext, Size> draw)
    {
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var context = visual.RenderOpen()) draw(context, size);
        var bitmap = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private static Color Mix(Color one, Color other, double part) =>
        Color.FromRgb((byte)(one.R + (other.R - one.R) * part), (byte)(one.G + (other.G - one.G) * part), (byte)(one.B + (other.B - one.B) * part));

    // The colours of the app are pale, to be read over the night. Plastic is not.
    private static Color Vivid(Color color)
    {
        double least = Math.Min(color.R, Math.Min(color.G, color.B)), most = Math.Max(color.R, Math.Max(color.G, color.B));
        byte Of(byte part) => (byte)((part - least * 0.62) / Math.Max(1, most - least * 0.62) * 0xBE);
        return Color.FromRgb(Of(color.R), Of(color.G), Of(color.B));
    }

    private static SolidColorBrush Paint(Color color, double alpha = 1) => new(Color.FromArgb((byte)(alpha * 255), color.R, color.G, color.B));

    private static FormattedText Write(string text, double size, Typeface face, Brush brush, double width, int lines = 1, TextAlignment align = TextAlignment.Left) =>
        new(text, Spanish, FlowDirection.LeftToRight, face, size, brush, 1) { MaxTextWidth = Math.Max(1, width), MaxLineCount = lines, Trimming = TextTrimming.CharacterEllipsis, TextAlignment = align };

    // As big as it fits in so many lines.
    private static FormattedText Fit(string text, double size, Typeface face, Brush brush, double width, double height, TextAlignment align = TextAlignment.Left)
    {
        for (; ; size *= 0.92)
        {
            var written = Write(text, size, face, brush, width, 9, align);
            if (size < 9 || written.Height <= height && written.MinWidth <= width) return written;
        }
    }

    private static Rect Cover(ImageSource image, Rect place)
    {
        var scale = Math.Max(place.Width / image.Width, place.Height / image.Height);
        return new(place.X + (place.Width - image.Width * scale) / 2, place.Y + (place.Height - image.Height * scale) / 2, image.Width * scale, image.Height * scale);
    }

    private static Rect Whole(ImageSource image, Rect place)
    {
        var scale = Math.Min(place.Width / image.Width, place.Height / image.Height);
        return new(place.X + (place.Width - image.Width * scale) / 2, place.Y + (place.Height - image.Height * scale) / 2, image.Width * scale, image.Height * scale);
    }

    // The front of a game that has no cover.
    private static void Sheet(DrawingContext context, Size size, Words words, BitmapSource? legend, bool pixels, Color accent)
    {
        var all = new Rect(size);
        context.DrawRectangle(new LinearGradientBrush(Mix(accent, Colors.Black, 0.35), Mix(accent, Colors.Black, 0.78), 90), null, all);
        context.DrawRectangle(new RadialGradientBrush(Color.FromArgb(0x70, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)) { Center = new(0.5, 0.42), GradientOrigin = new(0.5, 0.42), RadiusX = 0.6, RadiusY = 0.5 }, null, all);
        var band = size.Height * 0.2;
        var room = new Rect(size.Width * 0.08, size.Height * 0.07, size.Width * 0.84, size.Height * 0.93 - band - size.Height * 0.05);
        if (legend is not null)
        {
            var group = new DrawingGroup();
            RenderOptions.SetBitmapScalingMode(group, pixels ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
            using (var inside = group.Open()) inside.DrawImage(legend, Whole(legend, room));
            context.DrawDrawing(group);
        }
        else
        {
            var shape = new DrawingImage(new GeometryDrawing(Paint(Mix(accent, Colors.White, 0.25)), null, ConsoleShapes.Of(words.PlatformId)));
            room.Inflate(-room.Width * 0.16, -room.Height * 0.16);
            context.DrawImage(shape, Whole(shape, room));
        }
        context.DrawRectangle(Paint(Colors.Black, 0.42), null, new Rect(0, size.Height - band, size.Width, band));
        var name = Fit(words.Name, 34, Bold, Brushes.White, size.Width * 0.9, band * 0.86, TextAlignment.Center);
        context.DrawText(name, new(size.Width * 0.05, size.Height - band + (band - name.Height) / 2));
    }

    // Across the thickness of the case. The top and bottom use only the first row.
    private static BitmapSource CaseEdge(Color body) => Draw(new Size(96, 512), (context, size) =>
    {
        var rim = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 0) };
        foreach (var (position, light) in new[] { (0, 0.06), (0.045, 0.46), (0.11, 0.04), (0.16, -0.26),
                     (0.21, 0.12), (0.35, 0.02), (0.4, 0.28), (0.46, -0.72), (0.5, -0.9) })
        {
            var shade = Mix(body, light > 0 ? Colors.White : Colors.Black, Math.Abs(light));
            rim.GradientStops.Add(new(shade, position));
            if (position < 0.5) rim.GradientStops.Add(new(shade, 1 - position));
        }
        context.DrawRectangle(rim, null, new Rect(size));
        // The hollow between the catches, with a bright lower lip.
        var hollow = new Rect(19, 179, 58, 154);
        context.DrawRoundedRectangle(new LinearGradientBrush(Paint(Colors.Black, 0.76).Color, Paint(Colors.Black, 0.32).Color, 90),
            new Pen(new LinearGradientBrush(Paint(Colors.Black, 0.8).Color, Paint(Colors.White, 0.5).Color, 90), 3), hollow, 22, 30);
        context.DrawRectangle(Paint(Colors.Black, 0.75), null, new Rect(43, hollow.Top, 10, hollow.Height));
        foreach (var y in new[] { 70, 418 })
        {
            context.DrawRoundedRectangle(Paint(Colors.Black, 0.65), new Pen(Paint(Colors.White, 0.15), 2), new Rect(34, y, 28, 24), 4, 4);
            context.DrawRectangle(Paint(body), null, new Rect(39, y + 4, 18, 15));
        }
    });

    // The thin clear sleeve ends just short of the bevel. It folds around the hinge.
    private static Rect Insert(DrawingContext context, Size size, Color body)
    {
        var all = new Rect(size);
        context.DrawRectangle(new LinearGradientBrush(Mix(body, Colors.White, 0.18), Mix(body, Colors.Black, 0.38), 90), null, all);
        all.Inflate(-4, -6);
        context.DrawRectangle(null, new Pen(Paint(Colors.Black, 0.6), 4), all);
        return all;
    }

    private static void Sleeve(DrawingContext context, Rect sheet, bool front)
    {
        context.DrawRectangle(null, new Pen(Paint(Colors.White, 0.38), 1.5), sheet);
        var fold = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 0) };
        foreach (var (position, light) in new[] { (0, -0.48), (0.16, 0.25), (0.35, -0.25), (0.48, 0.28), (1, 0.0) })
            fold.GradientStops.Add(new(Paint(light < 0 ? Colors.Black : Colors.White, Math.Abs(light)).Color, front ? position : 1 - position));
        context.DrawRectangle(fold, null, new Rect(front ? sheet.Left : sheet.Right - 19, sheet.Top, 19, sheet.Height));
        context.DrawRectangle(Paint(Colors.White, 0.28), null, new Rect(sheet.X, sheet.Top, sheet.Width, 2));
        context.DrawRectangle(Paint(Colors.Black, 0.18), null, new Rect(sheet.X, sheet.Bottom - 2, sheet.Width, 2));
    }

    private static void PrintFront(DrawingContext context, Size size, BitmapSource art, Color body, Shape kind)
    {
        var all = new Rect(size);
        if (kind == Shape.Carton)
        {
            context.DrawImage(art, all);
            return;
        }
        all = Insert(context, size, body);
        context.DrawImage(art, all);
        Sleeve(context, all, front: true);
    }

    private static void Side(DrawingContext context, Size size, Words words, Color accent, Shape kind)
    {
        var all = new Rect(size);
        context.DrawRectangle(new LinearGradientBrush(Mix(accent, Colors.Black, 0.48), Mix(accent, Colors.Black, 0.72), 90), null, all);
        // Read from top to bottom.
        context.PushTransform(new RotateTransform(90));
        var top = Math.Min(size.Height * 0.28, size.Width * 2.5);
        context.DrawRectangle(Brushes.White, null, new Rect(0, -size.Width, top, size.Width));
        var console = Fit(words.Console, size.Width * 0.38, Bold, Brushes.Black, top - 8, size.Width * 0.84, TextAlignment.Center);
        context.DrawText(console, new(4, -(size.Width + console.Height) / 2));
        context.DrawRectangle(Paint(accent), null, new Rect(top, -size.Width, 4, size.Width));
        var room = size.Height - top - size.Width - 12;
        var name = Fit(words.Name, size.Width * 0.52, Bold, Brushes.White, room, size.Width * 0.86, TextAlignment.Center);
        context.DrawText(name, new(top + 8, -(size.Width + name.Height) / 2));
        context.Pop();
        var shape = new DrawingImage(new GeometryDrawing(Brushes.White, null, ConsoleShapes.Of(words.PlatformId)));
        context.DrawImage(shape, Whole(shape, new Rect(size.Width * 0.17, size.Height - size.Width * 0.84, size.Width * 0.66, size.Width * 0.66)));
        if (kind == Shape.Case)
        {
            var shine = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 0) };
            shine.GradientStops.Add(new(Color.FromArgb(110, 0, 0, 0), 0));
            shine.GradientStops.Add(new(Color.FromArgb(72, 255, 255, 255), 0.17));
            shine.GradientStops.Add(new(Colors.Transparent, 0.36));
            shine.GradientStops.Add(new(Color.FromArgb(110, 0, 0, 0), 1));
            context.DrawRectangle(shine, null, all);
        }
    }

    private static void PrintBack(DrawingContext context, Size size, Words words, BitmapSource? art, Color accent, Color body, Shape kind)
    {
        var sheet = kind == Shape.Case ? Insert(context, size, body) : new Rect(size);
        var wide = sheet.Width >= sheet.Height * 0.90;
        var pad = sheet.Width * 0.055;
        var left = sheet.Left + pad;
        var inner = sheet.Width - pad * 2;
        var ink = Color.FromRgb(32, 33, 38);
        var paper = Mix(Color.FromRgb(241, 238, 232), accent, 0.09);
        var rule = Mix(paper, ink, 0.21);
        context.DrawRectangle(Paint(paper), null, sheet);
        context.DrawRectangle(Paint(Mix(accent, ink, 0.20)), null, new Rect(sheet.Left, sheet.Top, sheet.Width, 5));

        var top = sheet.Top + pad;
        var iconSize = Math.Clamp(sheet.Width * 0.055, 16, 25);
        var consoleShape = ConsoleShapes.Of(words.PlatformId);
        var icon = new DrawingImage(new GeometryDrawing(Paint(ink), null, consoleShape));
        context.DrawImage(icon, Whole(icon, new Rect(left, top, iconSize, iconSize)));
        var console = Write(words.Console, 17, Bold, Paint(ink), inner - iconSize - 9);
        context.DrawText(console, new(left + iconSize + 9, top + (iconSize - console.Height) / 2));
        var name = Fit(words.Name, 32, Bold, Paint(ink), inner, sheet.Height * 0.22);
        var titleTop = top + iconSize + 12;
        context.DrawText(name, new(left, titleTop));

        var contentTop = titleTop + name.Height + 14;
        var contentHeight = sheet.Bottom - pad - contentTop;
        var picture = new Rect(left, contentTop, wide ? inner * 0.58 : inner,
            wide ? contentHeight : contentHeight * 0.69);
        var label = wide
            ? new Rect(picture.Right + pad * 0.8, contentTop, inner - picture.Width - pad * 0.8, contentHeight)
            : new Rect(left, picture.Bottom + 12, inner, contentHeight - picture.Height - 12);

        // Fit the frame to the picture, including narrow covers on portrait cases.
        if (art is not null)
        {
            var room = picture;
            room.Inflate(-6, -6);
            var image = Whole(art, room);
            var frame = image;
            frame.Inflate(6, 6);
            context.DrawRectangle(Paint(Mix(paper, ink, 0.06)), new Pen(Paint(rule), 1), frame);
            context.DrawImage(art, image);
        }
        else
        {
            context.DrawRectangle(Paint(Mix(paper, ink, 0.06)), new Pen(Paint(rule), 1), picture);
            var room = picture;
            room.Inflate(-room.Width * 0.26, -room.Height * 0.23);
            var symbol = new DrawingImage(new GeometryDrawing(Paint(Mix(accent, ink, 0.43)), null, consoleShape));
            context.DrawImage(symbol, Whole(symbol, room));
        }

        if (!wide)
            context.DrawLine(new Pen(Paint(rule), 1), new(label.Left, label.Top - 5), new(label.Right, label.Top - 5));
        var barWidth = label.Width * (wide ? 0.85 : 0.36);
        var barHeight = Math.Min(34, label.Height * 0.62);
        var barcode = new Rect(wide ? label.Left : label.Right - barWidth, label.Bottom - barHeight, barWidth, barHeight);
        var factsWidth = wide ? label.Width : label.Width - barWidth - 10;
        var factsHeight = wide ? label.Height - barHeight - 10 : label.Height;
        var lines = string.Join("\n", words.Facts.Append(words.Code).Where(line => !string.IsNullOrEmpty(line)));
        var facts = Fit(lines, 17, Plain, Paint(ink), factsWidth, factsHeight);
        context.PushClip(new RectangleGeometry(new Rect(label.Left, label.Top, factsWidth, factsHeight)));
        context.DrawText(facts, new(label.Left, label.Top + Math.Max(0, (factsHeight - facts.Height) / 2)));
        context.Pop();
        Bars(context, barcode, words.Code ?? words.Name);
        if (kind == Shape.Case) Sleeve(context, sheet, front: false);
    }

    // Looks like a bar code, and is always the same for the same game.
    private static void Bars(DrawingContext context, Rect place, string seed)
    {
        context.DrawRoundedRectangle(Brushes.White, null, place, 4, 4);
        uint number = 2166136261;
        foreach (var letter in seed) number = (number ^ letter) * 16777619;
        place.Inflate(-7, -6);
        for (var x = place.X; x < place.Right - 3; number = number * 1664525 + 1013904223)
        {
            double line = 1 + (number >> 28) % 3, gap = 1.2 + (number >> 20) % 3;
            context.DrawRectangle(Brushes.Black, null, new Rect(x, place.Y, Math.Min(line, place.Right - x), place.Height));
            x += line + gap;
        }
    }

    private static void Plastic(DrawingContext context, Size size, Color body)
    {
        context.DrawRectangle(new LinearGradientBrush(Mix(body, Colors.White, 0.1), Mix(body, Colors.Black, 0.12), 90), null, new Rect(size));
        // To hold it with the fingers.
        foreach (var x in new[] { 0.0, 0.87 })
            for (var line = 0; line < 6; line++)
            {
                var y = size.Height * (0.035 + line * 0.024);
                context.DrawRectangle(Paint(Colors.Black, 0.28), null, new Rect(size.Width * x, y, size.Width * 0.13, 3));
                context.DrawRectangle(Paint(Colors.White, 0.12), null, new Rect(size.Width * x, y + 3, size.Width * 0.13, 2));
            }
    }

    private static void Cartridge(DrawingContext context, Size size, Words words, BitmapSource art, Color body)
    {
        Plastic(context, size, body);
        var pill = new Rect(size.Width * 0.18, size.Height * 0.045, size.Width * 0.64, size.Height * 0.105);
        context.DrawRoundedRectangle(Paint(Colors.Black, 0.22), new Pen(Paint(Colors.White, 0.12), 1.5), pill, pill.Height / 2, pill.Height / 2);
        var console = Write(words.Console, 21, Bold, Paint(Colors.White, 0.5), pill.Width, 1, TextAlignment.Center);
        context.DrawText(console, new(pill.X, pill.Y + (pill.Height - console.Height) / 2));
        var hole = new Rect(size.Width * 0.09, size.Height * 0.185, size.Width * 0.82, size.Height * 0.72);
        context.DrawRoundedRectangle(Paint(Colors.Black, 0.35), new Pen(Paint(Colors.White, 0.1), 1.5), hole, 16, 16);
        hole.Inflate(-6, -6);
        context.PushClip(new RectangleGeometry(hole, 11, 11));
        context.DrawImage(art, Cover(art, hole));
        context.Pop();
        var tip = new StreamGeometry();
        using (var line = tip.Open())
        {
            line.BeginFigure(new(size.Width * 0.46, size.Height * 0.93), true, true);
            line.LineTo(new(size.Width * 0.54, size.Height * 0.93), true, false);
            line.LineTo(new(size.Width * 0.5, size.Height * 0.965), true, false);
        }
        context.DrawGeometry(Paint(Colors.Black, 0.35), null, tip);
    }

    private static void CartridgeBack(DrawingContext context, Size size, Words words, Color body)
    {
        Plastic(context, size, body);
        var middle = new Point(size.Width / 2, size.Height * 0.3);
        context.DrawEllipse(Paint(Colors.Black, 0.4), new Pen(Paint(Colors.White, 0.12), 2), middle, 17, 17);
        context.DrawEllipse(Paint(Color.FromRgb(0xB4, 0xB7, 0xC0)), null, middle, 11, 11);
        context.DrawRectangle(Paint(Colors.Black, 0.5), null, new Rect(middle.X - 8, middle.Y - 1.5, 16, 3));
        var width = size.Width * 0.8;
        var y = size.Height * 0.4;
        foreach (var (text, letters, face, alpha, room) in new[] { (words.Name, 29.0, Bold, 0.92, 0.2), (words.Console, 18, Plain, 0.65, 0.1) }.Concat(words.Facts.Select(fact => (fact, 18.0, Plain, 0.85, 0.12))))
        {
            var written = Fit(text, letters, face, Paint(Colors.White, alpha), width, size.Height * room, TextAlignment.Center);
            context.DrawText(written, new(size.Width * 0.1, y));
            y += written.Height + 8;
        }
        if (words.Code is { } code) context.DrawText(Write(code, 15, Plain, Paint(Colors.White, 0.6), width, 1, TextAlignment.Center), new(size.Width * 0.1, size.Height * 0.92));
    }
}
