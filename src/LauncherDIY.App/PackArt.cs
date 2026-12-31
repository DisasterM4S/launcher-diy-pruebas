using System.Globalization;
using System.Windows;
using System.Windows.Media;
using LauncherDIY.Core;
using static LauncherDIY.App.ConsoleIntro;

namespace LauncherDIY.App;

// How a pack looks: its colours from above to below, what it says and who is on it. Without anybody, a Poké Ball.
internal sealed record PackLook(Color[] Colors, string Title, string Below, IReadOnlyList<int> Species, bool Golden = false, bool Small = false)
{
    // The drawing of its wrap, won in a capsule. The golden ones keep their own.
    public string? Pattern { get; init; }

    private static Color Rgb(uint color) => CardFace.Rgb(color);

    private static readonly PackLook Classic = new([Rgb(0x7A5BF0), Rgb(0x3F8EF2), Rgb(0x35C9B2)], "Cromos", "5 POR SOBRE", []);
    public static PackLook Sample(string pattern) => Classic with { Pattern = pattern };

    public static readonly PackLook Gold = new([Rgb(0xFFF0AE), Rgb(0xE8AE34), Rgb(0xB0761A), Rgb(0xF6CB5C)], "Dorado", "TODO ÉPICO O MEJOR", [], true);

    // Who tells best what each type is.
    private static readonly int[] OfType = [143, 448, 398, 24, 445, 76, 212, 94, 376, 6, 9, 3, 25, 65, 131, 149, 197, 700];

    public static PackLook Of(PackTheme theme) => Plain(theme) with { Pattern = Worn.Of(AspectKind.Sobre) };

    private static PackLook Plain(PackTheme theme)
    {
        switch (theme.Kind)
        {
            case PackKind.Region:
                var place = theme.Id["region-".Length..];
                var trio = Worn.Trio(place == "Teselia" ? "trio-teselia" : $"trio-{place.ToLowerInvariant()}");
                Color[] tones = place switch
                {
                    "Kanto" => [Rgb(0xFF6B57), Rgb(0xD23B52), Rgb(0x5B2A7E)], "Johto" => [Rgb(0xF7D060), Rgb(0xD08B34), Rgb(0x6B4A86)], "Hoenn" => [Rgb(0x4FD6A4), Rgb(0x2688B8), Rgb(0x214C93)],
                    "Sinnoh" => [Rgb(0x9CC7FF), Rgb(0x5B75D6), Rgb(0x3B3480)], "Teselia" => [Rgb(0xA3AABB), Rgb(0x555B70), Rgb(0x252938)], "Kalos" => [Rgb(0x6CC8FF), Rgb(0x7C6CF0), Rgb(0xE0599B)],
                    "Alola" => [Rgb(0xFFC55A), Rgb(0xF27A4E), Rgb(0x8C3FA6)], "Galar" => [Rgb(0xE74C7F), Rgb(0x8E3FB0), Rgb(0x2F55B8)], _ => [Rgb(0xFF9A5C), Rgb(0xB65BD6), Rgb(0x5A3FC0)],
                };
                return new(tones, theme.Id.EndsWith("Sinnoh", StringComparison.Ordinal) ? "Sinnoh" : theme.Name, "SOBRE DE REGIÓN", trio, Small: true);
            case PackKind.Color:
                // The colour, and who wears it best.
                var (paint, who) = theme.Type switch { 0 => (0xE8404Bu, 250), 1 => (0x3F86E8u, 9), 2 => (0xF2C22Eu, 25), 3 => (0x4FAE57u, 3), 4 => (0x4A4B5Cu, 197), 5 => (0xA8703Fu, 133), 6 => (0x9457D6u, 94), 7 => (0x8E97A8u, 376), 8 => (0xC9D3E6u, 249), _ => (0xF585B5u, 39) };
                return new([Mix(Rgb(paint), System.Windows.Media.Colors.White, 0.35), Rgb(paint), Mix(Rgb(paint), System.Windows.Media.Colors.Black, 0.42)], theme.Name, "SOBRE DE COLOR", [who]);
            case PackKind.Especial:
                var (own, stars) = theme.Id switch
                {
                    "especial-iniciales" => (new[] { 0x7BE08Au, 0xF08A3Cu, 0x2F6FD0u }, new[] { 3, 9, 6 }), "especial-colosos" => ([0x6B7BE8u, 0x3A3F9Eu, 0x1D1B4Eu], [445, 248, 149]), "especial-fosiles" => ([0xD9B98Au, 0x8F6A45u, 0x3F2C22u], [139, 408, 142]),
                    "especial-mascotas" => ([0xFFC79Bu, 0xE8785Au, 0x8A3A5Eu], [52, 677, 744]), "especial-gigantes" => ([0x5FC2B8u, 0x2C6E86u, 0x15304Eu], [95, 321, 130]), _ => ([0xFFE58Au, 0xF59AC0u, 0x8E6BE0u], [175, 595, 825]),
                };
                return new([.. own.Select(Rgb)], theme.Name, "SOBRE ESPECIAL", stars);
            case PackKind.Tipo:
                var color = SpeciesPage.TypeColors(theme.Type).Color.Color;
                return new([Mix(color, System.Windows.Media.Colors.White, 0.3), color, Mix(color, System.Windows.Media.Colors.Black, 0.45)], theme.Name, "SOBRE DE TIPO", [OfType[theme.Type]]);
            case PackKind.Juego when GameLook.ByTitle($"Pokémon {theme.Name}") is { } game:
                var accent = (Color)ColorConverter.ConvertFromString(game.Accent);
                var icons = game.Icons.Select(species => species != 0 ? species : theme.Name switch { "Sol" => 791, "Luna" => 792, _ => 800 }).ToList();
                return new([accent, Mix(accent, Rgb(0x3A3F78), 0.55), Rgb(0x1E2148)], theme.Name, "SOBRE DE JUEGO", icons);
            default: return Classic;
        }
    }
}

// The pack, closed. PackCutter opens it.
internal sealed class PackArt : FrameworkElement
{
    // Where it is cut, from above.
    public const double Wide = 180, Tall = 264, Cut = 44;

    private readonly PackLook look;

    public PackArt(PackLook look)
    {
        (this.look, IsHitTestVisible) = (look, false);
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }

    // Any of the two drawn as an image, with some room around it so that its edges are smooth when it turns.
    public static ImageSource Picture(FrameworkElement what, double wide, double tall, double scale, double edge)
    {
        what.Margin = new Thickness(edge);
        var frame = new System.Windows.Controls.Grid { Width = wide + edge * 2, Height = tall + edge * 2, Children = { what } };
        var size = new Size(frame.Width, frame.Height);
        frame.Measure(size);
        frame.Arrange(new Rect(size));
        frame.UpdateLayout();
        var picture = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(size.Width * scale), (int)Math.Ceiling(size.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        picture.Render(frame);
        picture.Freeze();
        return picture;
    }

    protected override Size MeasureOverride(Size available)
    {
        var scale = Math.Min(double.IsInfinity(available.Width) ? 1 : available.Width / Wide, double.IsInfinity(available.Height) ? 1 : available.Height / Tall);
        return new Size(Wide * scale, Tall * scale);
    }

    protected override void OnRender(DrawingContext on)
    {
        var scale = Math.Min(ActualWidth / Wide, ActualHeight / Tall);
        if (scale <= 0) return;
        on.PushTransform(new ScaleTransform(scale, scale));
        var wrap = new StreamGeometry();
        using (var line = wrap.Open())
        {
            const int teeth = 20;
            line.BeginFigure(new(0, 6), true, true);
            for (var i = 0; i < teeth; i++)
            {
                line.LineTo(new((i + 0.5) * Wide / teeth, 0), true, false);
                line.LineTo(new((i + 1) * Wide / teeth, 6), true, false);
            }
            line.LineTo(new(Wide - 3, Tall / 2), true, false);
            for (var i = teeth; i > 0; i--)
            {
                line.LineTo(new(i * Wide / teeth, Tall - 6), true, false);
                line.LineTo(new((i - 0.5) * Wide / teeth, Tall), true, false);
            }
            line.LineTo(new(0, Tall - 6), true, false);
            line.LineTo(new(3, Tall / 2), true, false);
        }
        wrap.Freeze();
        on.DrawGeometry(CoverRing.Fade(65, look.Colors), null, wrap);
        on.PushClip(wrap);
        if (look.Pattern is { } pattern) Patterns.Wrap(on, pattern, Wide, Tall);
        else for (var i = 0; i < 26; i++) on.DrawEllipse(Ink(Colors.White, 0.1 + Chance(i, 3) * 0.25), null, new(Chance(i, 1) * Wide, 40 + Chance(i, 2) * 180), 1.5 + Chance(i, 4) * 3, 1.5 + Chance(i, 4) * 3);
        Glow(on, new(Wide / 2, 122), 96, Colors.White, 0.5);
        if (look.Pattern is null) for (var i = 0; i < 8; i++) on.DrawLine(Line(Colors.White, 0.16, 7), new Point(90, 122) + new Vector(Math.Cos(i * Math.PI / 4 + 0.2), Math.Sin(i * Math.PI / 4 + 0.2)) * 62, new Point(90, 122) + new Vector(Math.Cos(i * Math.PI / 4 + 0.2), Math.Sin(i * Math.PI / 4 + 0.2)) * 150);
        if (look.Species.Count == 0) Ball(on, Wide / 2, 122, 45, -12);
        else
        {
            // The last one, in front of the others.
            var spots = look.Species.Count switch { 1 => new[] { new Rect(20, 50, 140, 140) }, 2 => [new(2, 66, 104, 104), new(66, 62, 116, 116)], _ => [new(-4, 74, 98, 98), new(86, 74, 98, 98), new(33, 52, 114, 114)] };
            // Those that are still babies fill little of their picture.
            if (look.Small) spots = [new(-32, 52, 140, 140), new(72, 52, 140, 140), new(10, 30, 160, 160)];
            for (var i = 0; i < Math.Min(3, look.Species.Count); i++)
                if (EvolutionPage.Sprite(look.Species[i]) is { } sprite) on.DrawImage(sprite, spots[i]);
        }
        if (look.Golden)
            for (var i = 0; i < 16; i++) CardFace.Spark(on, new(8 + Chance(i, 21) * 164, 34 + Chance(i, 22) * 140), 2.5 + Chance(i, 23) * 6, Colors.White, 0.5 + Chance(i, 24) * 0.45);
        // The sealed edges.
        foreach (var y in new[] { 0.0, Tall - 26 })
        {
            on.DrawRectangle(Ink(Colors.Black, 0.18), null, new Rect(0, y, Wide, 26));
            for (var x = 4; x < Wide; x += 8) on.DrawLine(Line(Colors.White, 0.2, 1.4), new(x, y + 4), new(x, y + 22));
        }
        Write(on, look.Title.ToUpperInvariant(), 27, 184);
        Write(on, look.Below, 11.5, 217);
        on.DrawRectangle(CoverRing.Fade(0, Color.FromArgb(0x50, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(0x48, 0, 0, 0)), null, new Rect(0, 0, Wide, Tall));
        on.Pop();
        on.Pop();
    }

    private void Write(DrawingContext on, string words, double size, double y)
    {
        var text = new FormattedText(words, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.Black, FontStretches.Normal), size, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        // Long names, as wide as it fits.
        if (text.Width > Wide - 22) text.SetFontSize(size * (Wide - 22) / text.Width);
        y += (size - text.Height / 1.33) / 2;
        text.SetForegroundBrush(Ink(Colors.Black, 0.35));
        on.DrawText(text, new Point((Wide - text.Width) / 2 + 1, y + 1.4));
        text.SetForegroundBrush(Brushes.White);
        on.DrawText(text, new Point((Wide - text.Width) / 2, y));
    }
}
