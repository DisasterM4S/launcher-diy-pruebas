using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// How the prizes and the losses of the wheel and the cards are drawn, and the metals of their frames.
internal static class GymLook
{
    public static readonly Color Lucky = Color.FromRgb(0xE3, 0xAE, 0x2E), Good = Color.FromRgb(0x4F, 0xB3, 0x94), Bad = Color.FromRgb(0xC9, 0x4C, 0x62), Ink = Color.FromRgb(0x15, 0x16, 0x2A), Star = Color.FromRgb(0xFF, 0xE0, 0x8A);

    // From one to five stars.
    private static readonly string[] Metals = ["#F3C09A #C47D49 #7D4A26", "#F4F7FF #AAB4C8 #6B748A", "#FFE9A6 #D79A1C #8F6512", "#E9D2FF #9A62E8 #4E2A94", "#FFD6F0 #FF7AB8 #FFC24D #5FD39A #5BA8FF #B48CFF"];

    public static Color Of(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    public static Color Fade(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);

    public static Brush Metal(int stars)
    {
        var colors = Metals[Math.Clamp(stars, 1, Metals.Length) - 1].Split(' ');
        return new LinearGradientBrush(new GradientStopCollection(colors.Select((color, index) => new GradientStop(Of(color), index / (colors.Length - 1.0)))), new Point(0, 0), new Point(1, 1));
    }

    // From the middle outwards.
    public static RadialGradientBrush Glow(Point middle, double wide, double high, params string[] colors) => new(new GradientStopCollection(colors.Select((color, index) => new GradientStop(Of(color), index / (colors.Length - 1.0)))))
    {
        Center = middle, GradientOrigin = middle, RadiusX = wide, RadiusY = high,
    };

    // --- The drawings, on a square of 24 ---

    private sealed record Stroke(string Data, string? Fill = null, string? Line = null, double Thick = 1.5);

    private static string Dot(double x, double y, double radius) => FormattableString.Invariant($"M{x - radius},{y} A{radius},{radius} 0 1 1 {x + radius},{y} A{radius},{radius} 0 1 1 {x - radius},{y} Z");

    private const string Leaf = "M4,20 C4,9 10,4 20,4 C20,14 15,20 7,18", Vein = "M4,21 C7,15 11,11 15,9", Helix = "M7,2 C7,9 17,15 17,22 M17,2 C17,9 7,15 7,22", Heart = "M12,21 C4,15 2,11.5 2,8 A5,5 0 0 1 12,6.5 A5,5 0 0 1 22,8 C22,11.5 20,15 12,21 Z",
        Cross = "M3,3 L21,21", Rungs = "M8,5 H16 M9.5,8 H14.5 M9.5,16 H14.5 M8,19 H16",
        Pesos = "M10,18 V6.5 H13.5 A3.2,3.2 0 0 1 13.5,12.9 H8 M8,15.5 H13.5", Dark = "#4A1826", Coin = "#F6C955";
    private static readonly string Edge = Dot(12, 12, 9.5);

    private static readonly Dictionary<string, Stroke[]> Strokes = new()
    {
        ["muerte"] = [new("M12,2 C7,2 3.5,5.5 3.5,10 C3.5,13 5,15 7,16.2 V20 H17 V16.2 C19,15 20.5,13 20.5,10 C20.5,5.5 17,2 12,2 Z", "#FFFFFF"), new(Dot(8.7, 10.5, 2.1) + Dot(15.3, 10.5, 2.1) + "M12,13 L11,15 H13 Z", Dark), new("M10,17 V20 M14,17 V20", null, Dark, 1.2)],
        ["dinero"] = [new(Edge, Coin, "#FFF3C4", 1.2), new(Pesos, null, "#6B4A0C", 1.9)],
        ["fortuna"] = [new(Dot(8, 15, 6.2), "#D79A1C", "#FFF3C4", 1), new(Dot(16.5, 15.5, 6), "#E3AE2E", "#FFF3C4", 1), new(Dot(12.5, 8, 6.4), Coin, "#FFF3C4", 1), new("M11.2,12.2 V4.4 H13.6 A2.2,2.2 0 0 1 13.6,8.8 H9.8 M9.8,10.6 H13.6", null, "#6B4A0C", 1.4)],
        ["medio"] = [new("M12,2.5 A9.5,9.5 0 0 0 12,21.5 L10.2,16.5 L13.2,13 L10.2,9 Z", Coin), new("M15,3 A9.5,9.5 0 0 1 15,21 L13.3,16.2 L16.3,12.8 L13.3,8.5 Z", null, "#FFFFFF", 1.1)],
        ["ruina"] = [new(Edge, null, "#FFFFFF", 1.4), new(Pesos, null, "#E3A5B2", 1.9), new(Cross, null, "#FFFFFF", 2.4)],
        ["ideal"] = [new(Leaf + " Z", "#BFEAA9"), new(Vein, null, "#1D6457", 1.7)],
        ["pesima"] = [new(Leaf + " Z", "#C79A86"), new(Vein + " M12,5 L13,9 L17,12", null, Dark, 1.7)],
        ["lesion"] = [new("M3.8,14.6 L14.6,3.8 A4.5,4.5 0 0 1 20.2,9.4 L9.4,20.2 A4.5,4.5 0 0 1 3.8,14.6 Z", "#F3CFA8"), new("M9.2,9.2 L14.8,14.8 L17.6,12 L12,6.4 Z M6.4,12 L12,17.6 L14.8,14.8 L9.2,9.2 Z", "#E0AA78"), new("M12,9.4 V14.6 M9.4,12 H14.6", null, "#FFFFFF", 1.7)],
        ["vida"] = [new(Heart, "#FF8FAB"), new("M12,8.5 V15.5 M8.5,12 H15.5", null, "#FFFFFF", 2)],
        ["amor"] = [new(Heart, "#FF8FAB")],
        ["odio"] = [new(Heart, "#B98A96"), new("M12,6.5 L9.5,10.5 L14,13 L12,21", null, Dark, 1.8)],
        ["genes"] = [new(Rungs, null, "#8FE3FF", 1.7), new(Helix, null, "#FFFFFF", 2.2)],
        ["nulos"] = [new(Rungs, null, "#A8697A", 1.7), new(Helix, null, "#E3A5B2", 2.2), new(Cross, null, "#FFFFFF", 2.6)],
        ["pp"] = [new("M9,2 H15 V6 L18,10 V22 H6 V10 L9,6 Z", "#8FC4FF"), new("M9,2 H15 V5 H9 Z", "#FFFFFF"), new("M8.6,19 V13 H9.9 A1.5,1.5 0 0 1 9.9,16 H8.6 M13,19 V13 H14.3 A1.5,1.5 0 0 1 14.3,16 H13", null, "#16325C", 1.2)],
        ["sinpp"] = [new("M9,2 H15 V6 L18,10 V22 H6 V10 L9,6 Z", "#B98A96"), new("M9,2 H15 V5 H9 Z", "#FFFFFF"), new(Cross, null, "#FFFFFF", 2.4)],
        ["cartas"] = [new("M2.5,7.5 L8,5.5 L12.5,18 L7,20 Z", "#8F8AD0", "#FFFFFF", 1.1), new("M21.5,7.5 L16,5.5 L11.5,18 L17,20 Z", "#8F8AD0", "#FFFFFF", 1.1), new("M8,3.5 H16 V18 H8 Z", "#FFE27A", "#FFFFFF", 1.1), new("M12,7 V14.5 M8.6,10.8 H15.4", null, "#1D6457", 2)],
        ["sincartas"] = [new("M3.5,7 L10,4.5 L15,18 L8.5,20.5 Z", "#B98A96", "#FFFFFF", 1.1), new("M10,3.5 H18.5 V18 H10 Z", "#E3A5B2", "#FFFFFF", 1.1), new(Cross, null, "#FFFFFF", 2.6)],
        ["candado"] = [new("M7.5,11 V7.5 A4.5,4.5 0 0 1 16.5,7.5 V11", null, "#FFFFFF", 2.4), new("M4.5,10.5 H19.5 V21.5 H4.5 Z", Coin, "#FFF3C4", 1.1), new(Dot(12, 15, 1.7) + "M11.2,15.5 H12.8 V19 H11.2 Z", "#6B4A0C")],
        ["maldicion"] = [new("M1.5,12 C5,6 8.5,4 12,4 C15.5,4 19,6 22.5,12 C19,18 15.5,20 12,20 C8.5,20 5,18 1.5,12 Z", "#C9A6FF", "#FFFFFF", 1.2), new(Dot(12, 12, 5), "#3B1C66"), new("M12,8 C13,10.5 13,13.5 12,16 C11,13.5 11,10.5 12,8 Z", "#FF9DB0")],
        ["gema"] = [new("M7,3.5 H17 L22,9.5 L12,21.5 L2,9.5 Z", "#7FD6FF", "#FFFFFF", 1.2), new("M2,9.5 H22 M7,3.5 L9,9.5 L12,21.5 L15,9.5 L17,3.5", null, "#FFFFFF", 1)],
        ["olvido"] = [new("M4,3 H20 A2,2 0 0 1 22,5 V15 A2,2 0 0 1 20,17 H12 L7,21.5 V17 H4 A2,2 0 0 1 2,15 V5 A2,2 0 0 1 4,3 Z", "#FFFFFF"), new("M9.3,7.8 A2.8,2.8 0 1 1 12.6,10.4 C12,10.7 12,11 12,11.8 M12,14.3 V14.4", null, Dark, 1.9)],
        ["mote"] = [new("M2.5,11 L10,3.5 H21.5 V18.5 H10 Z", "#FFD9A0", "#FFFFFF", 1.2), new(Dot(8.2, 11, 1.4), Dark), new("M12.5,9 H18.5 M12.5,13 H18.5", null, Dark, 1.6)],
        ["cambio"] = [new("M4,9 A8.3,8.3 0 0 1 19.5,8 M20,15 A8.3,8.3 0 0 1 4.5,16", null, "#FFFFFF", 2.5), new("M20.8,2.8 V9.4 H14.2 Z M3.2,21.2 V14.6 H9.8 Z", "#FF9DB0")],
        ["helado"] = [new("M12,1.8 V22.2 M3.2,6.9 L20.8,17.1 M20.8,6.9 L3.2,17.1", null, "#BFE6FF", 2.2), new("M9,3.5 L12,6.3 L15,3.5 M9,20.5 L12,17.7 L15,20.5 M3,10.8 L7,9.4 L6.3,5.2 M21,13.2 L17,14.6 L17.7,18.8 M21,10.8 L17,9.4 L17.7,5.2 M3,13.2 L7,14.6 L6.3,18.8", null, "#FFFFFF", 1.5)],
        ["robo"] = [new("M1.5,8 C5.5,6 8.5,7 12,9 C15.5,7 18.5,6 22.5,8 C22.5,14 19.5,17 16,17 C14,17 13,15 12,15 C11,15 10,17 8,17 C4.5,17 1.5,14 1.5,8 Z", "#FFFFFF"), new(Dot(7.5, 11.5, 1.9) + Dot(16.5, 11.5, 1.9), Dark)],
        ["cofre"] = [new("M3,11 V8 A4,4 0 0 1 7,4 H17 A4,4 0 0 1 21,8 V11 Z", "#D79A1C", "#FFF3C4", 1.1), new("M3,11 H21 V20 H3 Z", "#B4701A", "#FFF3C4", 1.1), new("M10,9.5 H14 V14 H10 Z", "#FFE9A8")],
        ["baya"] = [new("M12,7 C17.5,5 21,9 20,14 C19,19 15,22 12,22 C9,22 5,19 4,14 C3,9 6.5,5 12,7 Z", "#F6C955"), new("M12,7 C11,4.5 13,2.5 17,2 C17,5 15,7 12,7 Z", "#8FD98A"), new(Dot(9, 13, 1) + Dot(14.5, 12, 1) + Dot(12, 17, 1), "#B4801A")],
        ["sinbayas"] = [new("M12,7 C17.5,5 21,9 20,14 C19,19 15,22 12,22 C9,22 5,19 4,14 C3,9 6.5,5 12,7 Z", "#B98A96"), new("M12,7 C11,4.5 13,2.5 17,2 C17,5 15,7 12,7 Z", "#E3A5B2"), new(Cross, null, "#FFFFFF", 2.4)],
        ["repelente"] = [new("M9,2 H15 V6 H9 Z", "#FFFFFF"), new("M7,7 H17 A2,2 0 0 1 19,9 V20 A2,2 0 0 1 17,22 H7 A2,2 0 0 1 5,20 V9 A2,2 0 0 1 7,7 Z", "#6FB7FF"), new("M5,12 H19 V17 H5 Z", "#FFFFFF"), new("M17.5,3 H20 M17.5,5 L20,6.5", null, "#FFFFFF", 1.6)],
        ["sube"] = [new("M12,2.5 L21,12 H15.5 V21.5 H8.5 V12 H3 Z", "#8FE6CB", "#FFFFFF", 1.2)],
        ["baja"] = [new("M12,21.5 L3,12 H8.5 V2.5 H15.5 V12 H21 Z", "#FF9DB0", "#FFFFFF", 1.2)],
        ["parche"] = [new("M6.5,2.5 H17.5 L21.5,6.5 V17.5 L17.5,21.5 H6.5 L2.5,17.5 V6.5 Z", "#B79BFF", "#FFFFFF", 1.4), new("M12,5.6 L13.9,9.8 L18.4,10.3 L15,13.3 L16,17.8 L12,15.5 L8,17.8 L9,13.3 L5.6,10.3 L10.1,9.8 Z", "#FFE27A")],
        ["calma"] = [new("M12,2 L20.5,5 V11 C20.5,16.5 17,20 12,22 C7,20 3.5,16.5 3.5,11 V5 Z", "#FFFFFF"), new("M7.5,12 L10.7,15.2 L16.5,9", null, "#1D6457", 2.4)],
    };

    // What it is, whoever it falls on. Null: it is told by its words («+2»).
    private static (string? Item, string? Sign) Sign(GymPrize prize) => prize switch
    {
        GymPrize.MasterBall or GymPrize.TripleBall or GymPrize.MastersLost => ("master-ball", null),
        GymPrize.Egg or GymPrize.GoldenEgg or GymPrize.PseudoEgg or GymPrize.TwinEggs or GymPrize.TripleEggs or GymPrize.TwinGoldenEgg or GymPrize.ShinyEgg or GymPrize.TwinPseudo or GymPrize.EggPick or GymPrize.HiddenEgg => ("huevo", null),
        GymPrize.Machine or GymPrize.TwinMachines or GymPrize.TripleMachines or GymPrize.MachineLost or GymPrize.MachinesLost or GymPrize.HalfMachines or GymPrize.MachinePick or GymPrize.Impossible => ("mt-azul", null),
        GymPrize.Power or GymPrize.TwinPower or GymPrize.FourPower or GymPrize.PowerPick => ("restos", null),
        GymPrize.Balls or GymPrize.SpecialBalls or GymPrize.BallsLost => ("ultra-ball", null),
        GymPrize.Stones or GymPrize.StonesLost => ("piedra-fuego", null),
        GymPrize.Remedies or GymPrize.RemediesLost or GymPrize.HalfSupplies => ("restaurar-todo", null),
        GymPrize.PickAbility or GymPrize.AbilityCapsule => ("capsula", null),
        GymPrize.AbilityPatch or GymPrize.TwinPatch => (null, "parche"),
        GymPrize.Death or GymPrize.TwinDeath or GymPrize.BestDeath or GymPrize.BoxDeath or GymPrize.TwinBoxDeath or GymPrize.DeathInjury or GymPrize.Massacre or GymPrize.TripleBoxDeath or GymPrize.DeathPick => (null, "muerte"),
        GymPrize.Money => (null, "dinero"), GymPrize.Fortune => (null, "fortuna"), GymPrize.HalfMoney or GymPrize.Toll => (null, "medio"), GymPrize.Ruin => (null, "ruina"),
        GymPrize.Nature or GymPrize.TwinNature or GymPrize.TeamNature or GymPrize.NaturePick => (null, "ideal"),
        GymPrize.BadNature or GymPrize.TwinBadNature or GymPrize.TeamBadNature => (null, "pesima"),
        GymPrize.Injury or GymPrize.TwinInjury or GymPrize.LongInjury or GymPrize.TwinLongInjury or GymPrize.BestInjury or GymPrize.BestExile or GymPrize.TwinExile or GymPrize.TripleInjury => (null, "lesion"),
        GymPrize.Revive or GymPrize.TwinRevive or GymPrize.PerfectRevive or GymPrize.RevivePick or GymPrize.Discharge => (null, "vida"), GymPrize.Friendship => (null, "amor"), GymPrize.Hated => (null, "odio"),
        GymPrize.Genes or GymPrize.TwinGenes or GymPrize.TeamGenes => (null, "genes"),
        GymPrize.BadGenes or GymPrize.TwinBadGenes or GymPrize.TeamBadGenes or GymPrize.TeamRuin or GymPrize.BestWreck => (null, "nulos"),
        GymPrize.PpMax or GymPrize.FullPp or GymPrize.TeamPp or GymPrize.Elixirs => (null, "pp"),
        GymPrize.Theft or GymPrize.TwinTheft or GymPrize.TeamTheft or GymPrize.Plunder or GymPrize.Sack => (null, "robo"),
        GymPrize.PpLost => (null, "sinpp"),
        GymPrize.Relief or GymPrize.Shield or GymPrize.Spared => (null, "calma"),
        GymPrize.BigHand => (null, "cartas"), GymPrize.NoCards => (null, "sincartas"), GymPrize.Forced => (null, "candado"), GymPrize.Curse => (null, "maldicion"),
        GymPrize.TypeItems => (null, "gema"), GymPrize.Amnesia => (null, "olvido"), GymPrize.SillyName => (null, "mote"), GymPrize.Swapped => (null, "cambio"), GymPrize.FrozenCap => (null, "helado"),
        GymPrize.Treasure => (null, "cofre"), GymPrize.Repels => (null, "repelente"), GymPrize.Berries or GymPrize.ResistBerries => (null, "baya"), GymPrize.BerriesLost => (null, "sinbayas"),
        GymPrize.Elite or GymPrize.TwinElite or GymPrize.TeamElite or GymPrize.BoxElite or GymPrize.Legend or GymPrize.StarAbility or GymPrize.TwinStar or GymPrize.Swift or GymPrize.TwinSwift or GymPrize.Bulk or GymPrize.TwinBulk or GymPrize.Might or
            GymPrize.StarPick or GymPrize.ElitePick or GymPrize.TripleBox or GymPrize.BattleItems => (null, "sube"),
        GymPrize.Wreck or GymPrize.TwinWreck or GymPrize.HeavyAbility or GymPrize.TwinHeavy or GymPrize.DullAbility or GymPrize.TwinDull or GymPrize.Slow or GymPrize.TwinSlow or GymPrize.TeamSlow or
            GymPrize.Weaken or GymPrize.Fragile or GymPrize.TwinWeaken or GymPrize.TwinFragile or GymPrize.TeamHeavy or GymPrize.BestHeavy => (null, "baja"),
        _ => (null, null),
    };

    private static readonly Dictionary<string, DrawingImage> Drawn = [];

    private static DrawingImage Drawing(string name)
    {
        if (Drawn.TryGetValue(name, out var known)) return known;
        // The empty square keeps every one the same size.
        var all = new DrawingGroup { Children = { new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 24, 24))) } };
        foreach (var stroke in Strokes[name])
            all.Children.Add(new GeometryDrawing(stroke.Fill is null ? null : new SolidColorBrush(Of(stroke.Fill)),
                stroke.Line is null ? null : new Pen(new SolidColorBrush(Of(stroke.Line)), stroke.Thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, Geometry.Parse(stroke.Data)));
        var image = new DrawingImage(all);
        image.Freeze();
        return Drawn[name] = image;
    }

    private static BitmapImage? Item(string name)
    {
        try { return new BitmapImage(new Uri($"pack://application:,,,/Launcher DIY;component/Assets/Objetos/{name}.png")); }
        catch (System.IO.IOException) { return null; }
    }

    private static Image Shown(ImageSource? source, double size)
    {
        var image = new Image { Source = source, Width = size, Height = size };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return image;
    }

    // For a slice of the wheel. The pictures of the items leave air around them.
    public static UIElement? Small(GymPrize prize, double size) => Sign(prize) switch
    {
        ({ } item, _) => Shown(Item(item), size * 1.7), (_, { } sign) => Shown(Drawing(sign), size), _ => null,
    };

    // What it does and to whom: those of the team when it falls on somebody.
    public static FrameworkElement Picture(GymPrize prize, AzaharGymRun.Outcome outcome, double size)
    {
        var all = new Grid { Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center };
        var (item, sign) = Sign(prize);
        if (outcome.Egg || outcome.Species == 0)
        {
            if (item is not null || sign is not null) all.Children.Add(Shown(item is not null ? Item(item) : Drawing(sign!), item is not null ? size : size * 0.78));
            else
            {
                var words = prize switch { GymPrize.HigherCap => "+2", GymPrize.HighestCap => "+4", GymPrize.LowerCap => "−2", GymPrize.LowestCap => "−4", _ => outcome.Good ? "✓" : "✗" };
                all.Children.Add(new TextBlock { Text = words, FontSize = size * 0.52, FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            }
            return all;
        }
        if (outcome is { Other: { } second, Third: { } last })
        {
            // The first one in the middle, in front.
            all.Width = size * 2.1;
            foreach (var (species, side) in new[] { (second.Species, HorizontalAlignment.Left), (last.Species, HorizontalAlignment.Right), (outcome.Species, HorizontalAlignment.Center) })
            {
                var one = Shown(EvolutionPage.Sprite(species), side == HorizontalAlignment.Center ? size : size * 0.84);
                (one.HorizontalAlignment, one.VerticalAlignment) = (side, VerticalAlignment.Bottom);
                all.Children.Add(one);
            }
        }
        else if (outcome.Other is { } mate)
        {
            // Two, one beside the other.
            // The mark goes on the right: there, whoever dies.
            bool dead = prize == GymPrize.DeathInjury;
            all.Width = size * 1.7;
            foreach (var (species, side) in new[] { (dead ? mate.Species : outcome.Species, HorizontalAlignment.Left), (dead ? outcome.Species : mate.Species, HorizontalAlignment.Right) })
            {
                var one = Shown(EvolutionPage.Sprite(species), size);
                one.HorizontalAlignment = side;
                all.Children.Add(one);
            }
        }
        else all.Children.Add(Shown(EvolutionPage.Sprite(outcome.Species), size));
        // In a corner, what happens to them.
        if (sign is not null)
        {
            var mark = Shown(Drawing(sign), size * 0.34);
            (mark.HorizontalAlignment, mark.VerticalAlignment) = (HorizontalAlignment.Right, VerticalAlignment.Bottom);
            all.Children.Add(mark);
        }
        return all;
    }

    // The same, in a circle that shines.
    public static Grid Medal(GymPrize prize, AzaharGymRun.Outcome outcome, double size)
    {
        var tone = prize == GymPrize.MasterBall ? Star : outcome.Good ? Good : Bad;
        var shine = new Ellipse { Margin = new Thickness(-size * 0.28), Fill = new RadialGradientBrush(Fade(tone, 0x88), Fade(tone, 0)) };
        return new Grid { Width = size, Height = size, Children = { shine, new Ellipse { Fill = new SolidColorBrush(Fade(tone, 0x48)), Stroke = new SolidColorBrush(tone), StrokeThickness = 3 },
            new Viewbox { Margin = new Thickness(size * 0.12), Child = Picture(prize, outcome, size * 0.76) } } };
    }
}
