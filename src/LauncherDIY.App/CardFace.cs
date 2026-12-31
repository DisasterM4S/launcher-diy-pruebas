using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using LauncherDIY.Core;
using static LauncherDIY.App.ConsoleIntro;

namespace LauncherDIY.App;

// What of a card is drawn: all of it or, to see it with depth, each layer apart.
internal enum CardLayer { All, Paper, Figure, Words }

// One card, drawn whole: its frame says how rare it is, and its colour, the type. The special ones and those of a run, each in its way.
internal sealed class CardFace : FrameworkElement
{
    public const double Wide = 150, Tall = 210;
    // The room around it when it is drawn as an image.
    public const double Edge = 2;
    private static readonly Dictionary<double, ImageSource> Reverse = [];
    private static string? reversed;
    private static readonly Typeface Letters = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    internal static readonly Color[] Rainbow = [Rgb(0xFF6B7E), Rgb(0xFFC05A), Rgb(0xF9F07A), Rgb(0x7CE99A), Rgb(0x6CC4FF), Rgb(0xC08BFF), Rgb(0xFF6B7E)];

    private readonly int species;
    private readonly CardVersion version;
    private readonly CardAlbum.Memory? memory;
    private readonly bool had, alive;
    private readonly CardLayer layer = CardLayer.All;
    private bool back;

    // Alive: a gleam goes over the rare ones all the time.
    public CardFace(int species, CardVersion version, bool had = true, bool alive = false)
    {
        (this.species, this.version, this.had, this.alive) = (species, version, had, alive);
        IsHitTestVisible = false;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }

    public CardFace(CardAlbum.Memory memory, bool alive = false) : this(memory.Especie, CardVersion.Normal, true, alive) => this.memory = memory;

    public CardLayer Layer { init => layer = value; }

    // One of the showcase. Null: the memory is not there any more.
    public static CardFace? Of(CardAlbum.Shown card, CardAlbum.State now, bool alive = false, CardLayer layer = CardLayer.All) =>
        card.Recuerdo is null ? new(card.Especie, card.Version, now.Has(card.Especie, card.Version), alive) { Layer = layer }
            : now.Recuerdos.FirstOrDefault(memory => memory.Id == card.Recuerdo) is { } memory ? new(memory, alive) { Layer = layer } : null;

    public bool Back
    {
        get => back;
        set { back = value; InvalidateVisual(); }
    }

    // One of the backs in particular, for its sample. Without it, the one that is worn.
    public string? Reversed { get; init; }

    public static ImageSource BackPicture(double scale)
    {
        if (reversed != Worn.Of(AspectKind.Dorso)) Reverse.Clear();
        reversed = Worn.Of(AspectKind.Dorso);
        if (!Reverse.TryGetValue(scale, out var picture)) Reverse[scale] = picture = Picture(new CardFace(1, CardVersion.Normal) { Back = true }, scale);
        return picture;
    }

    public static ImageSource Picture(CardFace face, double scale) => PackArt.Picture(face, Wide, Tall, scale, Edge);

    public static string NameOf(CardRarity rarity) => rarity switch { CardRarity.Comun => "Común", CardRarity.Raro => "Raro", CardRarity.Epico => "Épico", _ => "Legendario" };

    public static Color ColorOf(CardRarity rarity) => rarity switch { CardRarity.Comun => Rgb(0xA9B2C6), CardRarity.Raro => Rgb(0x4FA8FF), CardRarity.Epico => Rgb(0xB57BFF), _ => Rgb(0xFFC94A) };

    public static string NameOf(CardVersion version) => version switch { CardVersion.Normal => "Normal", CardVersion.Variocolor => "Variocolor", CardVersion.Completa => "Arte completo", _ => "Dorada" };

    // The light of a card: that of how rare it is, or its own when it is a special one.
    public static Color ColorOf(CardRarity rarity, CardVersion version) => version switch { CardVersion.Normal => ColorOf(rarity), CardVersion.Variocolor => Rgb(0xFFF4FF), CardVersion.Completa => Rgb(0x8FF3E4), _ => Rgb(0xFFD966) };

    internal static Color Rgb(uint color) => Color.FromRgb((byte)(color >> 16), (byte)(color >> 8), (byte)color);

    protected override Size MeasureOverride(Size available)
    {
        var width = double.IsInfinity(available.Width) ? Wide : available.Width;
        if (width * Tall / Wide > available.Height) width = available.Height * Wide / Tall;
        return new Size(width, width * Tall / Wide);
    }

    protected override void OnRender(DrawingContext on)
    {
        var scale = Math.Min(ActualWidth / Wide, ActualHeight / Tall);
        if (scale <= 0) return;
        on.PushTransform(new TranslateTransform((ActualWidth - Wide * scale) / 2, 0));
        on.PushTransform(new ScaleTransform(scale, scale));
        if (back) Patterns.Back(on, Reversed ?? Worn.Of(AspectKind.Dorso));
        else if (memory is not null) Past(on, memory);
        else if (had && version >= CardVersion.Completa) Special(on, version == CardVersion.Dorada);
        else Front(on);
        on.Pop();
        on.Pop();
    }

    private void Front(DrawingContext on)
    {
        var shiny = version == CardVersion.Variocolor;
        var place = new Rect(17, 41, 116, 116);
        var figure = had && shiny ? Worn.ShinySprite(species) : EvolutionPage.Sprite(species);
        if (layer == CardLayer.Figure)
        {
            if (figure is not null) on.DrawImage(figure, place);
            return;
        }
        if (layer == CardLayer.Words) return;
        var rarity = CardAlbum.RarityOf(species);
        var edge = had ? ColorOf(rarity) : Rgb(0x4A4D62);
        var type = had ? SpeciesPage.TypeColors(CardAlbum.TypeOf(species)).Color.Color : Rgb(0x2A2C3E);
        var all = new Rect(0, 0, Wide, Tall);
        on.DrawRoundedRectangle(had && shiny ? CoverRing.Fade(50, Rainbow) : CoverRing.Fade(60, Mix(edge, Colors.White, had ? 0.4 : 0), edge, Mix(edge, Colors.Black, 0.35), edge), null, all, 11, 11);
        on.DrawRoundedRectangle(CoverRing.Fade(90, Mix(type, Colors.Black, 0.28), Mix(type, Colors.Black, 0.66)), null, new Rect(5, 5, Wide - 10, Tall - 10), 7, 7);
        // Where the Pokémon is.
        var window = new Rect(11, 35, Wide - 22, 128);
        var light = new RadialGradientBrush(Mix(type, Colors.White, had ? 0.55 : 0.06), Mix(type, Colors.Black, had ? 0.12 : 0.25)) { RadiusX = 0.75, RadiusY = 0.75 };
        light.Freeze();
        on.DrawRoundedRectangle(light, Line(edge, had ? 0.9 : 0.5, 1.5), window, 5, 5);
        if (had && rarity >= CardRarity.Epico)
        {
            // Rays behind the best ones.
            on.PushClip(new RectangleGeometry(window, 5, 5));
            Rays(on, new(75, 99), 130, 12, rarity == CardRarity.Legendario ? Rgb(0xFFF0B8) : Colors.White, 0.24);
            on.Pop();
        }
        if (figure is { } sprite)
        {
            if (had)
            {
                on.DrawEllipse(Ink(Colors.Black, 0.2), null, new(75, 146), 36, 7);
                if (layer == CardLayer.All) on.DrawImage(sprite, place);
            }
            else
            {
                on.PushOpacityMask(new ImageBrush(sprite));
                on.DrawRectangle(Ink(Colors.White, 0.16), null, place);
                on.Pop();
            }
        }
        Write(on, SpeciesName(species), 15.5, 75, 11, Wide - 24, had ? 1 : 0.6, TextAlignment.Center);
        Write(on, $"N.º {species:000}", 11.5, 14, 171, 70, had ? 0.85 : 0.5, TextAlignment.Left);
        // As many diamonds as it is rare.
        for (var i = 0; i <= (int)rarity; i++)
        {
            on.PushTransform(new RotateTransform(45, Wide - 19 - i * 14, 180));
            on.DrawRectangle(Ink(had ? Mix(edge, Colors.White, 0.25) : edge), null, new Rect(Wide - 23 - i * 14, 176, 8, 8));
            on.Pop();
        }
        Write(on, had && shiny ? "★ Variocolor" : NameOf(rarity), 11, 14, 187, Wide - 28, had ? 0.95 : 0.5, TextAlignment.Left);
        if (!had || !shiny && rarity < CardRarity.Epico || layer != CardLayer.All) return;
        Gleam(on, shiny);
    }

    // Rainbow on the shiny ones, white on the rest.
    private void Gleam(DrawingContext on, bool shiny)
    {
        var gleam = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 0.7) };
        if (shiny) for (var i = 0; i < Rainbow.Length; i++) gleam.GradientStops.Add(new(Color.FromArgb((byte)(i is 0 or 6 ? 0 : 0x5E), Rainbow[i].R, Rainbow[i].G, Rainbow[i].B), 0.1 + i * 0.13));
        else foreach (var (alpha, at) in new[] { ((byte)0, 0.36), ((byte)0x66, 0.5), ((byte)0, 0.64) }) gleam.GradientStops.Add(new(Color.FromArgb(alpha, 255, 255, 255), at));
        if (alive && Motion.Enabled)
        {
            var slide = new TranslateTransform(shiny ? 0 : -1.2, 0);
            gleam.RelativeTransform = slide;
            var going = new DoubleAnimation(-1.2, 1.2, TimeSpan.FromSeconds(2.6)) { RepeatBehavior = new RepeatBehavior(12), FillBehavior = FillBehavior.Stop };
            // Half a minute, and slower than the rest: it costs less and looks the same.
            Timeline.SetDesiredFrameRate(going, 24);
            slide.BeginAnimation(TranslateTransform.XProperty, going);
        }
        else if (!shiny) return;
        else gleam.Freeze();
        on.DrawRoundedRectangle(gleam, null, new Rect(0, 0, Wide, Tall), 11, 11);
    }

    private static void Rays(DrawingContext on, Point from, double far, int count, Color color, double alpha)
    {
        var ink = Ink(color, alpha);
        for (var i = 0; i < count; i++)
        {
            var ray = new StreamGeometry();
            using (var line = ray.Open())
            {
                double start = i * Math.Tau / count, end = start + Math.PI / count;
                line.BeginFigure(from, true, true);
                line.LineTo(new(from.X + Math.Cos(start) * far, from.Y + Math.Sin(start) * far), false, false);
                line.LineTo(new(from.X + Math.Cos(end) * far, from.Y + Math.Sin(end) * far), false, false);
            }
            ray.Freeze();
            on.DrawGeometry(ink, null, ray);
        }
    }

    // The picture takes the whole card; the golden one, all of it of gold.
    private void Special(DrawingContext on, bool gold)
    {
        var place = new Rect(3, 18, 144, 144);
        var sprite = gold ? Dyed(species, gold: true) : EvolutionPage.Sprite(species);
        if (layer is CardLayer.All or CardLayer.Paper)
        {
            var type = SpeciesPage.TypeColors(CardAlbum.TypeOf(species)).Color.Color;
            var other = SpeciesPage.TypeColors(CardAlbum.TypesOf(species).Other).Color.Color;
            on.DrawRoundedRectangle(gold ? CoverRing.Fade(55, Rgb(0xFFF6CF), Rgb(0xE0A62E), Rgb(0x8A5A10), Rgb(0xFFE08A), Rgb(0xB97C1C)) : CoverRing.Fade(55, Colors.White, Mix(type, Colors.White, 0.45), Mix(other, Colors.White, 0.25), Colors.White), null, new Rect(0, 0, Wide, Tall), 11, 11);
            var inside = new RectangleGeometry(new Rect(3.5, 3.5, Wide - 7, Tall - 7), 8, 8);
            on.PushClip(inside);
            on.DrawRectangle(gold ? CoverRing.Fade(90, Rgb(0xF3C552), Rgb(0xA8701A), Rgb(0x4A2C08)) : CoverRing.Fade(70, Mix(type, Colors.White, 0.32), type, Mix(other, Colors.Black, 0.3)), null, inside.Rect);
            Rays(on, new(75, 92), 190, 18, Colors.White, gold ? 0.2 : 0.17);
            Glow(on, new(75, 92), 92, gold ? Rgb(0xFFF3B8) : Colors.White, 0.6);
            // Itself, huge, behind.
            if (sprite is not null)
            {
                on.PushOpacityMask(new ImageBrush(sprite) { Viewport = new Rect(-60, -34, 270, 270), ViewportUnits = BrushMappingMode.Absolute });
                on.DrawRectangle(Ink(gold ? Rgb(0x5A3608) : Mix(type, Colors.Black, 0.55), 0.3), null, new Rect(-60, -34, 270, 270));
                on.Pop();
            }
            for (var i = 0; i < 22; i++) Spark(on, new(Chance(i, species) * Wide, 8 + Chance(i, species + 9) * 150), 1.4 + Chance(i, 5) * 3.4, gold ? Rgb(0xFFF8D8) : Colors.White, 0.35 + Chance(i, 7) * 0.5);
            on.DrawRectangle(CoverRing.Fade(90, Color.FromArgb(0, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), gold ? Color.FromArgb(0xD8, 0x3A, 0x22, 0x04) : Color.FromArgb(0xD0, 0x10, 0x10, 0x20)), null, new Rect(0, 90, Wide, 120));
            on.DrawEllipse(Ink(Colors.Black, 0.25), null, new(75, 153), 46, 7);
            on.Pop();
            on.DrawRoundedRectangle(null, Line(gold ? Rgb(0xFFF1B0) : Colors.White, 0.7, 1), new Rect(6.5, 6.5, Wide - 13, Tall - 13), 6, 6);
        }
        if (sprite is not null && layer is CardLayer.All or CardLayer.Figure) on.DrawImage(sprite, place);
        if (layer is CardLayer.All or CardLayer.Words)
        {
            Write(on, SpeciesName(species), 18, 75, 160, Wide - 22, 1, TextAlignment.Center);
            Write(on, gold ? "✦ Dorada" : "◆ Arte completo", 11, 13, 186, 96, 0.95, TextAlignment.Left);
            Write(on, $"N.º {species:000}", 11, 82, 186, 56, 0.85, TextAlignment.Right);
        }
        if (layer == CardLayer.All) Gleam(on, !gold);
    }

    // One of a run: who won the League, with its laurel; who fell, in grey.
    private void Past(DrawingContext on, CardAlbum.Memory memory)
    {
        var won = memory.Tipo == MemoryKind.Campeon;
        var place = new Rect(17, 34, 116, 116);
        var sprite = won ? EvolutionPage.Sprite(species) : Dyed(species, gold: false);
        if (layer is CardLayer.All or CardLayer.Paper)
        {
            var all = new Rect(0, 0, Wide, Tall);
            on.DrawRoundedRectangle(won ? CoverRing.Fade(60, Rgb(0xFFF0B0), Rgb(0xE8B23C), Rgb(0x9A6A18), Rgb(0xFFDE80)) : CoverRing.Fade(60, Rgb(0xB9C0CF), Rgb(0x6C7386), Rgb(0x474C5C), Rgb(0x8E95A6)), null, all, 11, 11);
            on.DrawRoundedRectangle(won ? CoverRing.Fade(90, Rgb(0x5B3FB5), Rgb(0x2A1B66)) : CoverRing.Fade(90, Rgb(0x454B5C), Rgb(0x1E212B)), null, new Rect(5, 5, Wide - 10, Tall - 10), 7, 7);
            var window = new Rect(11, 31, Wide - 22, 122);
            on.PushClip(new RectangleGeometry(window, 5, 5));
            var light = won ? new RadialGradientBrush(Rgb(0xD9C6FF), Rgb(0x5A3FC0)) : new RadialGradientBrush(Rgb(0xA6AEC0), Rgb(0x363B4A));
            (light.RadiusX, light.RadiusY) = (0.75, 0.75);
            light.Freeze();
            on.DrawRectangle(light, null, window);
            if (won)
            {
                Rays(on, new(75, 92), 130, 14, Rgb(0xFFF0B8), 0.28);
                // The laurel, a branch on each side.
                foreach (var side in new[] { -1, 1 })
                    for (var i = 0; i < 8; i++)
                    {
                        var angle = Math.PI / 2 + side * (0.35 + i * 0.3);
                        var at = new Point(75 + Math.Cos(angle) * 55, 90 + Math.Sin(angle) * 55);
                        on.PushTransform(new RotateTransform(angle * 180 / Math.PI + 90 + side * 28, at.X, at.Y));
                        on.DrawEllipse(Ink(i % 2 == 0 ? Rgb(0xFFD75E) : Rgb(0xE9A92C)), null, at, 9, 3.9);
                        on.Pop();
                    }
            }
            else
            {
                // A light from above.
                var beam = new StreamGeometry();
                using (var line = beam.Open())
                {
                    line.BeginFigure(new(56, 31), true, true);
                    foreach (var point in new Point[] { new(94, 31), new(128, 153), new(22, 153) }) line.LineTo(point, false, false);
                }
                beam.Freeze();
                on.DrawGeometry(CoverRing.Fade(90, Color.FromArgb(0x70, 255, 255, 255), Color.FromArgb(0x08, 255, 255, 255)), null, beam);
                for (var i = 0; i < 14; i++) on.DrawEllipse(Ink(Colors.White, 0.12 + Chance(i, 4) * 0.4), null, new(24 + Chance(i, species) * 102, 36 + Chance(i, species + 3) * 108), 0.8 + Chance(i, 6) * 1.3, 0.8 + Chance(i, 6) * 1.3);
            }
            on.DrawEllipse(Ink(Colors.Black, 0.25), null, new(75, 140), 36, 7);
            on.Pop();
            on.DrawRoundedRectangle(null, Line(won ? Rgb(0xFFD75E) : Rgb(0x9AA2B4), 0.9, 1.5), window, 5, 5);
            // The ribbon with what it is.
            var ribbon = new StreamGeometry();
            using (var line = ribbon.Open())
            {
                line.BeginFigure(new(8, 146), true, true);
                foreach (var point in new Point[] { new(142, 146), new(136, 155), new(142, 164), new(8, 164), new(14, 155) }) line.LineTo(point, true, false);
            }
            ribbon.Freeze();
            on.DrawGeometry(won ? CoverRing.Fade(0, Rgb(0xD9372F), Rgb(0xF2654F), Rgb(0xD9372F)) : CoverRing.Fade(0, Rgb(0x2B2F3B), Rgb(0x4C5264), Rgb(0x2B2F3B)), Line(won ? Rgb(0xFFD98A) : Rgb(0x9AA2B4), 0.8, 0.8), ribbon);
        }
        if (sprite is not null && layer is CardLayer.All or CardLayer.Figure) on.DrawImage(sprite, place);
        if (layer is CardLayer.All or CardLayer.Words)
        {
            var kind = SpeciesName(species);
            Write(on, memory.Nombre.Length > 0 ? memory.Nombre : kind, 15.5, 75, 9, Wide - 24, 1, TextAlignment.Center);
            Write(on, won ? "CAMPEÓN DE LA LIGA" : "EN RECUERDO", 10, 75, 148, Wide - 30, 1, TextAlignment.Center);
            Write(on, (memory.Nivel > 0 ? $"{kind} · Nv. {memory.Nivel}" : kind), 11.5, 75, 167, Wide - 22, 0.95, TextAlignment.Center);
            Write(on, !won && memory.Lugar is { Length: > 0 } where ? $"Cayó en {where}" : memory.Partida, 10.5, 75, 184, Wide - 22, 0.75, TextAlignment.Center);
        }
        if (layer == CardLayer.All && won) Gleam(on, false);
    }

    internal static void Spark(DrawingContext on, Point at, double size, Color color, double alpha)
    {
        var star = new StreamGeometry();
        using (var line = star.Open())
        {
            line.BeginFigure(new(at.X, at.Y - size), true, true);
            for (var i = 1; i < 8; i++)
            {
                var (far, angle) = (i % 2 == 0 ? size : size * 0.26, i * Math.PI / 4 - Math.PI / 2);
                line.LineTo(new(at.X + Math.Cos(angle) * far, at.Y + Math.Sin(angle) * far), false, false);
            }
        }
        star.Freeze();
        on.DrawGeometry(Ink(color, alpha), null, star);
    }

    private static readonly Dictionary<(int, bool), ImageSource?> Dye = [];

    // Its picture in gold, or in the grey of the old photographs: by how light each point is.
    private static ImageSource? Dyed(int species, bool gold)
    {
        if (Dye.TryGetValue((species, gold), out var known)) return known;
        if (EvolutionPage.Sprite(species) is not BitmapSource sprite) return null;
        var copy = new FormatConvertedBitmap(sprite, PixelFormats.Bgra32, null, 0);
        var stride = copy.PixelWidth * 4;
        var pixels = new byte[stride * copy.PixelHeight];
        copy.CopyPixels(pixels, stride, 0);
        Color[] tones = gold ? [Rgb(0x3B2304), Rgb(0x9C6412), Rgb(0xE9AE34), Rgb(0xFFE38C), Rgb(0xFFFCE6)] : [Rgb(0x14161D), Rgb(0x4A5060), Rgb(0x838A9C), Rgb(0xBAC1D0), Rgb(0xF2F4FA)];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var light = (pixels[i] * 0.114 + pixels[i + 1] * 0.587 + pixels[i + 2] * 0.299) / 255 * (tones.Length - 1);
            var step = Math.Min(tones.Length - 2, (int)light);
            var tone = Mix(tones[step], tones[step + 1], light - step);
            (pixels[i], pixels[i + 1], pixels[i + 2]) = (tone.B, tone.G, tone.R);
        }
        var dyed = BitmapSource.Create(copy.PixelWidth, copy.PixelHeight, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
        dyed.Freeze();
        return Dye[(species, gold)] = dyed;
    }

    private static readonly CultureInfo Culture = new("es-ES");

    private void Write(DrawingContext on, string words, double size, double x, double y, double width, double alpha, TextAlignment align)
    {
        var text = new FormattedText(words, Culture, FlowDirection.LeftToRight, Letters, size, Ink(Colors.White, alpha), VisualTreeHelper.GetDpi(this).PixelsPerDip) { MaxTextWidth = width, MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis, TextAlignment = align };
        on.DrawText(text, new Point(align == TextAlignment.Center ? x - width / 2 : x, y));
    }

    public static string SpeciesName(int species) => PKHeX.Core.SpeciesName.GetSpeciesName((ushort)species, (int)PKHeX.Core.LanguageID.Spanish);
}
