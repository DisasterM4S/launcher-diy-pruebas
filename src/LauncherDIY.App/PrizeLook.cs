using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using LauncherDIY.Core;
using static LauncherDIY.App.ConsoleIntro;
using static LauncherDIY.App.Pieces;

namespace LauncherDIY.App;

// What the errands, the achievements and the combats give: a small drawing and how many of each.
internal static class PrizeLook
{
    public enum Kind { Sobre, Dorado, Ficha, Plata, Oro, Polvo }

    private static IEnumerable<(Kind Kind, int Count, string One, string Many)> Parts(ProfileBalance prize) => new[]
    {
        (Kind.Dorado, prize.Golden, "sobre dorado", "sobres dorados"), (Kind.Sobre, prize.Packs, "sobre", "sobres"), (Kind.Oro, prize.Gold, "ficha de oro", "fichas de oro"), (Kind.Plata, prize.Silver, "ficha de plata", "fichas de plata"),
        (Kind.Ficha, prize.Tokens, "ficha", "fichas"), (Kind.Polvo, prize.Dust, "polvo", "polvos"),
    }.Where(part => part.Item2 > 0);

    public static string Words(ProfileBalance prize)
    {
        var all = Parts(prize).Select(part => $"{part.Count.ToString("N0", Spanish)} {(part.Count == 1 ? part.One : part.Many)}").ToList();
        return all.Count < 2 ? string.Concat(all) : string.Join(", ", all.Take(all.Count - 1)) + " y " + all[^1];
    }

    public static System.Windows.Shapes.Path Icon(Kind kind, double size = 14) => new()
    {
        Data = Geometry.Parse(kind switch { Kind.Sobre or Kind.Dorado => "M1,1 H15 V13 H1 Z M1,2 L8,8 L15,2", Kind.Polvo => "M8,0 Q9,6 15,7 Q9,8 8,15 Q7,8 1,7 Q7,6 8,0 Z", _ => "M8,1 A7,7 0 1 1 7.99,1 M8,5 L11,8 L8,11 L5,8 Z" }),
        Stroke = new SolidColorBrush(CardFace.Rgb(kind switch { Kind.Plata => 0xD6E6FF, Kind.Oro or Kind.Dorado => 0xFFD66B, Kind.Sobre => 0x8DE4FF, Kind.Polvo => 0xE2B1FF, _ => 0x98EEC2 })),
        Width = size, Height = size, Stretch = Stretch.Uniform, StrokeThickness = 1.4, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center,
    };

    public static WrapPanel Row(ProfileBalance prize, double size = 13)
    {
        var row = new WrapPanel { ToolTip = Words(prize), Background = Brushes.Transparent };
        AutomationProperties.SetName(row, Words(prize));
        foreach (var (kind, count, _, _) in Parts(prize))
            row.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, size * .8, 0), Children = { Icon(kind, size + 1), Text(count.ToString("N0", Spanish), size, "TextBrush", FontWeights.SemiBold) } });
        return row;
    }
}

// A round medal with a Pokémon. Its rim says how hard it was; without winning it, only the shape is seen.
internal sealed class MedalFace : FrameworkElement
{
    private const double Side = 100;
    private readonly int species;
    private readonly Color rim, inside;
    private readonly bool had, rays;

    public MedalFace(int species, Color rim, Color inside, bool had, bool rays = false)
    {
        (this.species, this.rim, this.inside, this.had, this.rays) = (species, rim, inside, had, rays);
        IsHitTestVisible = false;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }

    protected override Size MeasureOverride(Size available)
    {
        var side = Math.Min(available.Width, available.Height);
        return double.IsInfinity(side) ? new(Side, Side) : new(side, side);
    }

    protected override void OnRender(DrawingContext on)
    {
        var scale = Math.Min(ActualWidth, ActualHeight) / Side;
        if (scale <= 0) return;
        on.PushTransform(new TranslateTransform((ActualWidth - Side * scale) / 2, (ActualHeight - Side * scale) / 2));
        on.PushTransform(new ScaleTransform(scale, scale));
        var middle = new Point(50, 50);
        var edge = had ? rim : CardFace.Rgb(0x4A4D62);
        on.DrawEllipse(CoverRing.Fade(55, Mix(edge, Colors.White, had ? 0.55 : 0.08), edge, Mix(edge, Colors.Black, 0.45), Mix(edge, Colors.White, had ? 0.25 : 0)), null, middle, 49, 49);
        on.DrawEllipse(null, Line(Colors.Black, 0.28, 1), middle, 41.5, 41.5);
        var tone = had ? inside : CardFace.Rgb(0x2A2C3E);
        var light = new RadialGradientBrush(Mix(tone, Colors.White, had ? 0.4 : 0.05), Mix(tone, Colors.Black, 0.45)) { RadiusX = 0.7, RadiusY = 0.7 };
        light.Freeze();
        on.DrawEllipse(light, null, middle, 41, 41);
        on.PushClip(new EllipseGeometry(middle, 41, 41));
        if (had && rays)
            for (var i = 0; i < 12; i++)
            {
                on.PushTransform(new RotateTransform(i * 30, 50, 50));
                on.DrawGeometry(Ink(Colors.White, 0.13), null, Beam);
                on.Pop();
            }
        var place = new Rect(15, 13, 70, 70);
        if (EvolutionPage.Sprite(species) is { } sprite)
        {
            if (had) on.DrawImage(sprite, place);
            else
            {
                on.PushOpacityMask(new ImageBrush(sprite) { Viewport = place, ViewportUnits = BrushMappingMode.Absolute });
                on.DrawRectangle(Ink(Colors.White, 0.17), null, place);
                on.Pop();
            }
        }
        if (had) on.DrawEllipse(Ink(Colors.White, 0.12), null, new(40, 16), 40, 22);
        on.Pop();
        on.Pop();
        on.Pop();
    }

    private static readonly Geometry Beam = Frozen();

    private static Geometry Frozen()
    {
        var beam = Geometry.Parse("M50,50 L44,0 L56,0 Z");
        beam.Freeze();
        return beam;
    }
}
