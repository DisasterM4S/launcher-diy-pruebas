using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;

namespace LauncherDIY.App;

// The box of a game, that can be turned with the mouse, the arrows or the controller. A click turns it over.
internal sealed class GameBox : Button
{
    // Seen a little from its left, where the spine is.
    private const double Rest = 32, Tilt = -7, Reach = 32;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(4);
    private static readonly BitmapSource Shine = MakeShine();

    private readonly Viewport3D view = new() { ClipToBounds = false };
    private readonly PerspectiveCamera camera = new() { FieldOfView = 30, LookDirection = new(0, 0, -1), UpDirection = new(0, 1, 0) };
    private readonly ModelVisual3D place = new();
    private readonly AxisAngleRotation3D turn = new(new(0, 1, 0), Rest), lean = new(new(1, 0, 0), -Tilt);
    private readonly ScaleTransform shadowScale = new();
    private readonly Ellipse shadow = new() { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center,
        Fill = new RadialGradientBrush(Color.FromArgb(0x90, 0, 0, 0), Color.FromArgb(0, 0, 0, 0)) };
    private readonly FrameClock clock;
    private readonly List<MeshGeometry3D> sleeves = [];
    private BoxArt? art;
    // Where it is and where it goes, in degrees.
    private double yaw = Rest, pitch = Tilt, yawGoal = Rest, pitchGoal = Tilt, time;
    private Point? held;
    private double moved, speed;
    private double distance, verticalScale;
    private DateTime touched, sampled;

    public GameBox()
    {
        clock = new FrameClock(60, 24, Step);
        var frame = new FrameworkElementFactory(typeof(Border));
        frame.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        frame.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        Template = new ControlTemplate(typeof(Button)) { VisualTree = frame };
        FocusVisualStyle = (Style)Application.Current.FindResource("KeyboardFocus");
        Cursor = Cursors.Hand;
        ToolTip = "Arrástrala para girarla. Con un clic le das la vuelta.";
        AutomationProperties.SetHelpText(this, "Izquierda y derecha para girarla, Intro para darle la vuelta");
        view.Camera = camera;
        place.Transform = new Transform3DGroup { Children = { new RotateTransform3D(turn), new RotateTransform3D(lean) } };
        view.Children.Add(new ModelVisual3D { Content = new Model3DGroup { Children =
        {
            new AmbientLight(Color.FromRgb(0x86, 0x86, 0x8C)), new DirectionalLight(Color.FromRgb(0x94, 0x94, 0x92), new Vector3D(-0.35, -0.45, -1)),
        } } });
        view.Children.Add(place);
        shadow.RenderTransformOrigin = new Point(0.5, 0.5);
        shadow.RenderTransform = shadowScale;
        Content = new Grid { Children = { shadow, view } };
        SizeChanged += (_, _) => Frame();
        Click += (_, _) => Flip();
        Unloaded += (_, _) => Live = false;
    }

    // It sways only while it can be seen.
    public bool Live
    {
        get => clock.IsRunning;
        set
        {
            if (value && Motion.Enabled && art is not null) clock.Start();
            else clock.Stop();
        }
    }

    public void Show(BoxArt? box, string name)
    {
        AutomationProperties.SetName(this, box?.Kind == BoxArt.Shape.Cartridge ? $"Cartucho de {name}" : $"Caja de {name}");
        if (Equals(box, art)) return;
        var first = art is null || box is null || AutomationProperties.GetName(this) != shown;
        (art, shown) = (box, AutomationProperties.GetName(this));
        place.Content = box is null ? null : Build(box);
        if (first)
        {
            (yawGoal, pitchGoal, time) = (Rest, Tilt, 0);
            // Comes in turning.
            (yaw, pitch) = Motion.Enabled ? (Rest - 75, Tilt) : (Rest, Tilt);
        }
        Frame();
    }

    private string shown = "";

    private void Flip()
    {
        touched = DateTime.MinValue;
        yawGoal = Nearest(yawGoal) + 180;
        pitchGoal = Tilt;
        Settle();
    }

    // The front or the back, whichever is closer.
    private static double Nearest(double angle) => Math.Round((angle - Rest) / 180) * 180 + Rest;

    private void Settle()
    {
        if (clock.IsRunning) return;
        (yaw, pitch) = (yawGoal, pitchGoal);
        Pose();
    }

    private void Step(double gone)
    {
        time += gone;
        if (held is null)
        {
            if (DateTime.UtcNow - touched > Patience) (yawGoal, pitchGoal) = (Nearest(yawGoal), Tilt);
            var near = 1 - Math.Exp(-5.5 * gone);
            yaw += (yawGoal + Math.Sin(time * 0.8) * 7 - yaw) * near;
            pitch += (pitchGoal + Math.Sin(time * 0.55) * 1.6 - pitch) * near;
        }
        Pose();
    }

    private void Pose()
    {
        turn.Angle = yaw;
        lean.Angle = -pitch;
        var angle = yaw * Math.PI / 180;
        var cos = Math.Cos(angle);
        if (art is not null && verticalScale > 0)
        {
            // At a steep tilt the corner nearest the camera can leave the frame.
            var depth = (art.Width * Math.Abs(Math.Sin(angle)) + art.Depth * Math.Abs(cos)) / 2;
            var tilt = pitch * Math.PI / 180;
            var (sinTilt, cosTilt) = Math.SinCos(tilt);
            double Fit(double scale) => art.Height / 2 * Math.Abs(scale * cosTilt - sinTilt)
                + depth * Math.Abs(scale * sinTilt + cosTilt);
            var far = Math.Max(distance, Math.Max(Fit(verticalScale), Fit(-verticalScale)));
            if (camera.Position.Z != far) camera.Position = new(0, 0, far);
            shadowScale.ScaleX = (0.32 + 0.68 * Math.Abs(cos)) * distance / far;
        }
        // The same strip of light crosses the sleeve again after a full turn.
        for (var i = 0; i < sleeves.Count; i++)
        {
            var face = i == 0 ? 1 : -1;
            if (face * cos <= 0) continue;
            var glass = sleeves[i];
            var at = 0.5 + Math.Sin(angle - 0.48) * face + (pitch - Tilt) / 100;
            var points = new PointCollection(4);
            foreach (var corner in glass.Positions) points.Add(new(corner.X * face * 0.78 + corner.Y * 0.32 + at, 0.5));
            glass.TextureCoordinates = points;
        }
    }

    // Far enough to be whole in any position.
    private void Frame()
    {
        if (art is null || ActualWidth < 1 || ActualHeight < 1) return;
        var half = Math.Tan(camera.FieldOfView * Math.PI / 360);
        double wide = Math.Sqrt(art.Width * art.Width + art.Depth * art.Depth), tall = art.Height * 1.1 + art.Depth * 0.3;
        verticalScale = ActualWidth / (half * ActualHeight) * 1.04;
        distance = Math.Max(wide * 1.16 / 2 / half, tall * 1.08 / 2 / (half * ActualHeight / ActualWidth)) + art.Depth / 2;
        var unit = ActualWidth / (2 * half * distance);
        (shadow.Width, shadow.Height) = (wide * unit * 1.1, art.Height * unit * 0.13);
        shadow.Margin = new Thickness(0, 0, 0, Math.Max(0, (ActualHeight - art.Height * unit) / 2 - shadow.Height * 0.72));
        Pose();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        e.Handled = true;
        Focus();
        CaptureMouse();
        (held, moved, speed, sampled) = (e.GetPosition(this), 0, 0, DateTime.UtcNow);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (held is not { } before) return;
        var now = e.GetPosition(this);
        var step = (now.X - before.X) * 0.7;
        moved += Math.Abs(now.X - before.X) + Math.Abs(now.Y - before.Y);
        held = now;
        if (moved < 4) return;
        yaw += step;
        pitch = Math.Clamp(pitch - (now.Y - before.Y) * 0.5, -Reach, Reach);
        var gone = (DateTime.UtcNow - sampled).TotalSeconds;
        if (gone > 0.004)
        {
            speed = speed * 0.6 + step / gone * 0.4;
            sampled = DateTime.UtcNow;
        }
        Pose();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (held is null) return;
        e.Handled = true;
        var click = moved < 4;
        ReleaseMouseCapture();
        if (click) OnClick();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (held is null) return;
        held = null;
        if (moved < 4) return;
        // It goes on for a moment, unless it was stopped before letting go.
        var push = (DateTime.UtcNow - sampled).TotalMilliseconds < 60 ? Math.Clamp(speed * 0.22, -200, 200) : 0;
        (yawGoal, pitchGoal, touched) = (yaw + push, pitch, DateTime.UtcNow);
        Settle();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Left or Key.Right)
        {
            e.Handled = true;
            yawGoal += e.Key == Key.Left ? -30 : 30;
            touched = DateTime.UtcNow;
            Settle();
            return;
        }
        base.OnKeyDown(e);
    }

    private Model3DGroup Build(BoxArt box)
    {
        double w = box.Width / 2, h = box.Height / 2, d = box.Depth / 2;
        var (corner, bevel) = box.Kind switch { BoxArt.Shape.Case => (0.019, 0.009), BoxArt.Shape.Cartridge => (0.03, 0.016), _ => (0.002, 0.002) };
        var line = Outline(w, h, corner, box.Kind == BoxArt.Shape.Cartridge ? 0.065 : 0);
        var all = new Model3DGroup();
        void Add(MeshGeometry3D mesh, Brush brush)
        {
            var model = new GeometryModel3D(mesh, new DiffuseMaterial(brush));
            all.Children.Add(model);
        }
        Brush Picture(BitmapSource image)
        {
            var brush = new ImageBrush(image) { ViewportUnits = BrushMappingMode.Absolute };
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
            RenderOptions.SetCachingHint(brush, CachingHint.Cache);
            brush.Freeze();
            return brush;
        }
        if (box.Edge is not null)
        {
            all.Children.Add(new DirectionalLight(Color.FromRgb(55, 58, 65), new Vector3D(1, -0.3, -0.2)));
            var plastic = new MaterialGroup();
            plastic.Children.Add(new DiffuseMaterial(Picture(box.Edge)));
            plastic.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromRgb(92, 92, 96)), 28));
            plastic.Freeze();
            all.Children.Add(new GeometryModel3D(Walls(line, d, bevel, split: true), plastic));
        }
        else Add(Walls(line, d, bevel, split: false), new SolidColorBrush(box.Body));
        Add(Cap(line, bevel, d, w, h, front: true), Picture(box.Front));
        Add(Cap(line, bevel, d, w, h, front: false), Picture(box.Back));
        if (box.Spine is not null)
        {
            // Over the left side, between its rounded edges.
            double top = h - corner, side = d - bevel, x = -w - 0.001;
            var spine = new MeshGeometry3D { Positions = { new(x, top, -side), new(x, -top, -side), new(x, -top, side), new(x, top, side) },
                TextureCoordinates = { new(0, 0), new(0, 1), new(1, 1), new(1, 0) }, TriangleIndices = { 0, 1, 2, 0, 2, 3 } };
            Add(spine, Picture(box.Spine));
        }
        sleeves.Clear();
        if (box.Kind != BoxArt.Shape.Cartridge) Sleeve(1);
        if (box.Kind == BoxArt.Shape.Case) Sleeve(-1);
        void Sleeve(int face)
        {
            double z = face * (d + 0.001), x = face * (w - bevel), y = h - bevel;
            var glass = new MeshGeometry3D { Positions = { new(-x, y, z), new(-x, -y, z), new(x, -y, z), new(x, y, z) }, TriangleIndices = { 0, 1, 2, 0, 2, 3 } };
            sleeves.Add(glass);
            all.Children.Add(new GeometryModel3D(glass, new EmissiveMaterial(Picture(Shine))));
        }
        return all;
    }

    // Around it, from the top left corner and against the clock. Cut: the corner that is missing in a cartridge.
    private static List<Point> Outline(double w, double h, double corner, double cut)
    {
        var points = new List<Point>();
        void Round(double x, double y, double from)
        {
            for (var step = 0; step <= 4; step++)
            {
                var angle = (from + step * 22.5) * Math.PI / 180;
                points.Add(new(x + Math.Cos(angle) * corner, y + Math.Sin(angle) * corner));
            }
        }
        Round(-w + corner, h - corner, 90);
        Round(-w + corner, -h + corner, 180);
        Round(w - corner, -h + corner, 270);
        if (cut > 0)
        {
            points.Add(new(w, h - cut));
            points.Add(new(w - cut, h));
        }
        else Round(w - corner, h - corner, 0);
        return points;
    }

    // Towards the middle, for the edge that is not sharp.
    private static Point In(Point point, double w, double h, double bevel) => new(point.X * (1 - bevel / w), point.Y * (1 - bevel / h));

    private static MeshGeometry3D Cap(List<Point> line, double bevel, double d, double w, double h, bool front)
    {
        var mesh = new MeshGeometry3D();
        var z = front ? d : -d;
        mesh.Positions.Add(new(0, 0, z));
        mesh.TextureCoordinates.Add(new(0.5, 0.5));
        foreach (var point in line)
        {
            var at = In(point, w, h, bevel);
            mesh.Positions.Add(new(at.X, at.Y, z));
            var u = (point.X + w) / (2 * w);
            mesh.TextureCoordinates.Add(new(front ? u : 1 - u, (h - point.Y) / (2 * h)));
        }
        for (var i = 0; i < line.Count; i++)
        {
            int one = i + 1, next = (i + 1) % line.Count + 1;
            foreach (var index in front ? new[] { 0, one, next } : [0, next, one]) mesh.TriangleIndices.Add(index);
        }
        for (var i = 0; i < mesh.Positions.Count; i++) mesh.Normals.Add(new(0, 0, front ? 1 : -1));
        mesh.Freeze();
        return mesh;
    }

    private static MeshGeometry3D Walls(List<Point> line, double d, double bevel, bool split)
    {
        double w = line.Max(point => point.X), h = line.Max(point => point.Y);
        var mesh = new MeshGeometry3D();
        // Cross section from the front to the back. The two lips turn inwards at the seam.
        (double z, double inset, double slope)[] rings = split
            ? [(d, bevel, 1.8), (d - bevel, 0, 0.25), (d * 0.2, 0, 0), (d * 0.08, bevel, -1),
               (0, bevel, 0), (-d * 0.08, bevel, 1), (-d * 0.2, 0, 0), (-d + bevel, 0, -0.25), (-d, bevel, -1.8)]
            : [(d, bevel, 0.7), (d - bevel, 0, 0), (-d + bevel, 0, 0), (-d, bevel, -0.7)];
        for (var i = 0; i < line.Count; i++)
        {
            Point one = line[i], next = line[(i + 1) % line.Count];
            var along = next - one;
            if (along.Length < 1e-9) continue;
            var out3 = new Vector3D(along.Y, -along.X, 0);
            out3.Normalize();
            var opening = split && one.X == w && next.X == w;
            if (opening)
            {
                // The thumb recess is deeper in the middle and fades into the straight edge.
                double[] stops = [one.Y, -0.32 * h, -0.25 * h, -0.18 * h, 0.18 * h, 0.25 * h, 0.32 * h, next.Y];
                for (var j = 1; j < stops.Length; j++) Strip(new(w, stops[j - 1]), new(w, stops[j]));
            }
            else Strip(one, next);

            void Strip(Point a, Point b)
            {
                var start = mesh.Positions.Count;
                foreach (var (z, inset, slope) in rings)
                    foreach (var point in new[] { a, b })
                    {
                        var at = In(point, w, h, inset);
                        if (opening)
                        {
                            var grip = Math.Clamp((0.32 - Math.Abs(point.Y / h)) / 0.14, 0, 1);
                            at.X -= 0.023 * grip * Math.Max(0, 1 - Math.Abs(z / d) * 1.5);
                        }
                        if (split) mesh.TextureCoordinates.Add(new((1 - z / d) / 2, opening ? (1 - point.Y / h) / 2 : 0.01));
                        mesh.Positions.Add(new(at.X, at.Y, z));
                        var normal = out3 + new Vector3D(0, 0, slope);
                        normal.Normalize();
                        mesh.Normals.Add(normal);
                    }
                for (var ring = 0; ring < rings.Length - 1; ring++)
                {
                    var from = start + ring * 2;
                    foreach (var index in new[] { from, from + 2, from + 1, from + 1, from + 2, from + 3 }) mesh.TriangleIndices.Add(index);
                }
            }
        }
        mesh.Freeze();
        return mesh;
    }

    private static BitmapSource MakeShine()
    {
        const int width = 256;
        var pixels = new byte[width * 4 * 4];
        for (var y = 0; y < 4; y++)
            for (var x = 0; x < width; x++)
            {
                // Two bands, a wide one and another thin beside it.
                double Band(double middle, double size) => Math.Max(0, 1 - Math.Abs(x / (double)width - middle) / size);
                var light = (byte)(Math.Min(1, Band(0.45, 0.16) * 0.75 + Band(0.7, 0.05) * 0.6) * 0x3C);
                for (var part = 0; part < 4; part++) pixels[(y * width + x) * 4 + part] = light;
            }
        var image = BitmapSource.Create(width, 4, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4);
        image.Freeze();
        return image;
    }
}
