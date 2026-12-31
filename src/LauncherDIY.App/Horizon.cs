using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace LauncherDIY.App;

// A stepped skyline at the scale of the console artwork. Only rebuilt on resize
// or a change of platform. While it is live the stars twinkle, the clouds pass and the
// water glitters, each one in a layer of its own: the mountains are never drawn again.
public sealed class Horizon : FrameworkElement
{
    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(nameof(Accent), typeof(Brush),
        typeof(Horizon), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public Brush? Accent { get => (Brush?)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public double Radius { get; set; } = 16;

    public bool Featured { get; init; }
    private readonly DrawingVisual back = new(), stars = new(), clouds = new(), front = new(), water = new(), veil = new();
    private readonly Visual[] layers;
    // It moves slowly: a timer is enough, without asking for every frame of the screen as FrameClock does.
    private static readonly TimeSpan Calm = TimeSpan.FromMilliseconds(66), Quick = TimeSpan.FromMilliseconds(25);
    private readonly DispatcherTimer clock = new(DispatcherPriority.Render) { Interval = Calm };
    private long last;
    private readonly List<Star> sky = [];
    private readonly List<Cloud> passing = [];
    private readonly List<Glint> glitter = [];
    private readonly Random chance = new();
    private double unit, wide, tall, shore, time, drawn, next = 1.5, meteor = -1;
    private Point from;
    private bool live;

    private readonly record struct Star(double X, double Y, bool Big, double Pace, double Phase);
    private readonly record struct Cloud(double X, double Y, double Long, double Top, double Pace);
    private readonly record struct Glint(double X, double Y, double Long, double Pace, double Phase);

    // From off to fully lit.
    private static readonly SolidColorBrush[] StarLight = Shades(Color.FromRgb(255,247,233),40,232);
    private static readonly SolidColorBrush[] WaterLight = Shades(Color.FromRgb(255,200,146),30,196);
    private static readonly SolidColorBrush Haze = Shades(Color.FromRgb(255,185,193),105,105)[0];
    private static readonly SolidColorBrush[] TrailLight = Shades(Color.FromRgb(255,250,225),0,235);

    private static SolidColorBrush[] Shades(Color color, int from, int to) => [.. Enumerable.Range(0,8).Select(step =>
    {
        var brush = new SolidColorBrush(Color.FromArgb((byte)(from + (to-from)*step/7),color.R,color.G,color.B));
        brush.Freeze();
        return brush;
    })];

    private static SolidColorBrush Lit(SolidColorBrush[] shades, double amount) => shades[(int)Math.Round(Math.Clamp(amount,0,1)*7)];

    public Horizon()
    {
        IsHitTestVisible = false;
        layers = [back,stars,clouds,front,water,veil];
        foreach (var layer in layers) AddVisualChild(layer);
        clock.Tick += (_,_) =>
        {
            var now = Stopwatch.GetTimestamp();
            Pass(Math.Min(.25,Stopwatch.GetElapsedTime(last,now).TotalSeconds));
            last = now;
            var pace = meteor >= 0 ? Quick : Calm;
            if (clock.Interval != pace) clock.Interval = pace;
        };
        IsVisibleChanged += (_,_) => Follow();
        Unloaded += (_,_) => Live = false;
    }

    // Only while it can be seen; otherwise it stays as it was.
    public bool Live
    {
        get => live;
        set { live = value; Follow(); }
    }

    private void Follow()
    {
        if (!live || !IsVisible || !Motion.Enabled) clock.Stop();
        else if (!clock.IsEnabled)
        {
            last = Stopwatch.GetTimestamp();
            clock.Start();
        }
    }

    protected override int VisualChildrenCount => layers?.Length ?? 0;
    protected override Visual GetVisualChild(int index) => layers[index];

    // Every layer inside the rounded corners.
    protected override Geometry GetLayoutClip(Size slot) => new RectangleGeometry(new Rect(RenderSize),Radius,Radius);

    private void Pass(double gone)
    {
        if (wide < 1) return;
        time += gone;
        DrawClouds();
        if (Featured)
        {
            if (meteor >= 0 && (meteor += gone/1.1) >= 1) (meteor,next) = (-1,time + 6 + chance.NextDouble()*9);
            else if (meteor < 0 && time >= next)
                (meteor,from) = (0,new(wide*(.36 + .42*chance.NextDouble()),shore*(.03 + .2*chance.NextDouble())));
        }
        // The lights change in steps, like those of a console; only a shooting star needs every frame.
        var step = time - drawn >= .1;
        if (step || meteor >= 0) DrawStars();
        if (!step) return;
        drawn = time;
        DrawWater();
    }

    private void DrawStars()
    {
        using var dc = stars.RenderOpen();
        dc.PushTransform(new ScaleTransform(unit,unit));
        foreach (var star in sky)
        {
            var wave = Math.Sin(time*star.Pace + star.Phase);
            var ink = Lit(StarLight,.72 + .42*wave);
            dc.DrawRectangle(ink,null,new(star.X,star.Y,1,1));
            if (!star.Big || wave < -.35) continue;
            var reach = wave > .8 ? 2 : 1;
            dc.DrawRectangle(ink,null,new(star.X-reach,star.Y,2*reach+1,1));
            dc.DrawRectangle(ink,null,new(star.X,star.Y-reach,1,2*reach+1));
        }
        if (meteor >= 0)
        {
            var glow = Math.Sin(meteor*Math.PI);
            var ease = meteor*(1.6-.6*meteor);
            var head = new Point(from.X + wide*.17*ease,from.Y + shore*.2*ease);
            for (var i = 0; i < 16; i++)
                dc.DrawRectangle(Lit(TrailLight,glow*(1-i/16d)),null,new(Math.Round(head.X-i*1.7),Math.Round(head.Y-i*1.7*shore*.2/(wide*.17)),i < 2 ? 2 : 1.7,1));
        }
        dc.Pop();
    }

    private void DrawClouds()
    {
        using var dc = clouds.RenderOpen();
        dc.PushTransform(new ScaleTransform(unit,unit));
        foreach (var cloud in passing)
        {
            // They leave on one side and come in again on the other.
            var x = (cloud.X + 50 + time*cloud.Pace) % (wide+50) - 50;
            dc.DrawRectangle(Haze,null,new(x,cloud.Y,cloud.Long,1));
            dc.DrawRectangle(Haze,null,new(x+4,cloud.Y-1,cloud.Top,1));
        }
        dc.Pop();
    }

    private void DrawWater()
    {
        using var dc = water.RenderOpen();
        dc.PushTransform(new ScaleTransform(unit,unit));
        foreach (var glint in glitter)
        {
            var wave = Math.Sin(time*glint.Pace + glint.Phase);
            dc.DrawRectangle(Lit(WaterLight,.62 + .5*wave),null,new(glint.X + Math.Round(1.4*wave),glint.Y,glint.Long,1));
        }
        dc.Pop();
    }

    protected override void OnRender(DrawingContext context)
    {
        (wide, tall) = (0,0);
        if (ActualWidth < 10 || ActualHeight < 10 || SystemParameters.HighContrast)
        {
            foreach (DrawingVisual layer in layers) using (layer.RenderOpen()) { }
            return;
        }
        var dc = back.RenderOpen();
        var tone = (Accent as SolidColorBrush)?.Color ?? Color.FromRgb(138,156,255);
        var bounds = new Rect(RenderSize);
        unit = Math.Max(1, Math.Round(ActualHeight / 112));
        dc.PushTransform(new ScaleTransform(unit,unit));
        var width = ActualWidth / unit;
        var height = ActualHeight / unit;
        var horizon = Math.Round(height * .73);
        (wide,tall,shore) = (width,height,horizon);
        var sun = Math.Round(width * .74);
        var radius = Math.Round(Math.Min(width * .105, height * .21));
        var random = new Random(842);
        var night = Color.FromRgb(15,18,42);
        Color Tint(Color c, double amount) => Color.FromRgb(
            (byte)(c.R + (tone.R - c.R) * amount), (byte)(c.G + (tone.G - c.G) * amount), (byte)(c.B + (tone.B - c.B) * amount));
        SolidColorBrush Ink(Color c) { var brush = new SolidColorBrush(c); brush.Freeze(); return brush; }
        void Block(Brush brush, double x, double y, double w, double h) =>
            dc.DrawRectangle(brush, null, new Rect(Math.Round(x),Math.Round(y),Math.Ceiling(w),Math.Ceiling(h)));
        var dusk = new LinearGradientBrush { StartPoint = new(0,0), EndPoint = new(0,1) };
        dusk.GradientStops.Add(new(Tint(night,.17),0));
        dusk.GradientStops.Add(new(Tint(Color.FromRgb(88,65,161),.45),.46));
        dusk.GradientStops.Add(new(Tint(Color.FromRgb(238,132,161),.21),.8));
        dusk.GradientStops.Add(new(Color.FromRgb(255,191,128),1));
        Block(dusk,0,0,width,horizon+1);

        sky.Clear();
        for (var i = 0; i < 54; i++)
        {
            double x = width * (.27 + .73 * random.NextDouble()), y = horizon * .62 * random.NextDouble();
            sky.Add(new(Math.Round(x),Math.Round(y),i % 9 == 0,.7 + i*37%11*.19,i*2.4));
        }
        var warm = Color.FromRgb(255,194,139);
        var halo = new RadialGradientBrush(Color.FromArgb(160,255,165,108), Colors.Transparent);
        dc.DrawEllipse(halo,null,new Point(sun,horizon-radius),radius*2.7,radius*2.7);
        var disc = new LinearGradientBrush(Colors.LemonChiffon,warm,90);
        dc.DrawEllipse(disc,null,new Point(sun,horizon-radius*.94),radius,radius);
        dc.Pop();
        dc.Close();
        passing.Clear();
        for (var i = 0; i < 13; i++)
        {
            var x = random.NextDouble()*width;
            var y = horizon*(.33 + .51*random.NextDouble());
            passing.Add(new(Math.Round(x),Math.Round(y),random.Next(8,44),random.Next(3,14),.8 + i%4*.45));
        }

        dc = front.RenderOpen();
        dc.PushTransform(new ScaleTransform(unit,unit));
        // Draw each range as one path, leaving the pass open under the sun.
        void Ridge(double level, double depth, Brush brush, int step, bool trees)
        {
            var path = new StreamGeometry();
            using (var pen = path.Open())
            {
                pen.BeginFigure(new(0,level),true,true);
                var y = level;
                for (int x = 0; x <= width + step; x += step)
                {
                    var distance = (x - sun) / height;
                    var slope = Math.Min(1,Math.Abs(distance)*2);
                    var wave = .74 + .19*Math.Sin(distance*17 + depth) + .09*Math.Cos(distance*39);
                    var next = Math.Round(level-depth*slope*wave-random.NextDouble()*1.7);
                    pen.LineTo(new(x,y),true,false);
                    pen.LineTo(new(x,next),true,false);
                    y = next;
                    if (!trees || slope < .65 || random.NextDouble() > .34) continue;
                    var size = height * (.05 + random.NextDouble()*.17);
                    for (int j = 0; j < 4; j++)
                        Block(brush,x-j-1,y-size+j*size*.21,2*j+2,size*.31+1);
                }
                pen.LineTo(new(Math.Ceiling(width)+step,level),true,false);
            }
            path.Freeze();
            dc.DrawGeometry(brush,null,path);
        }
        Ridge(horizon+1,height*.36,Ink(Tint(Color.FromRgb(75,55,120),.25)),2,false);
        Ridge(horizon+1,height*.24,Ink(Tint(night,.23)),1,false);
        Block(new LinearGradientBrush(Tint(Color.FromRgb(157,92,155),.28),Tint(night,.12),90),0,horizon,width,height-horizon);
        glitter.Clear();
        for (int i = 0; i < 58; i++)
        {
            var t = random.NextDouble();
            glitter.Add(new(Math.Round(sun+(random.NextDouble()-.5)*radius*(1.9-t)-3),Math.Round(horizon+t*height*.25),random.Next(2,10),1.6 + i%5*.55,i*1.9));
        }
        dc.Pop();
        dc.Close();
        // The nearest range goes over the water.
        dc = veil.RenderOpen();
        dc.PushTransform(new ScaleTransform(unit,unit));
        Ridge(Math.Ceiling(height)+1,height*.39,Ink(Tint(night,.08)),2,true);
        dc.Pop();
        var shade = new LinearGradientBrush { StartPoint = new(0,0), EndPoint = new(1,0) };
        shade.GradientStops.Add(new(night,0));
        shade.GradientStops.Add(new(Color.FromArgb(218,15,18,42),.34));
        shade.GradientStops.Add(new(Color.FromArgb(0,15,18,42),.72));
        dc.DrawRectangle(shade,null,bounds);
        dc.Close();
        DrawStars();
        DrawClouds();
        DrawWater();
    }
}
