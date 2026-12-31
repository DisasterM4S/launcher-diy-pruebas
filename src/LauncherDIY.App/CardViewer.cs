using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using LauncherDIY.Core;
using static LauncherDIY.App.ConsoleIntro;

namespace LauncherDIY.App;

// One card as if it were in the hand: it leans after the pointer, turns over when it is dragged, and its foil shines as it moves.
// Which of its versions is seen, and whether it goes to the showcase, are chosen here.
internal sealed class CardViewer : UserControl
{
    private readonly CardAlbum album;
    private readonly Stage3D stage = new();
    private readonly TextBlock name, about, said;
    private readonly WrapPanel versions = new() { HorizontalAlignment = HorizontalAlignment.Center }, actions = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Button show;
    private CardAlbum.State now = new();
    private CardAlbum.Shown card;

    public CardViewer(CardAlbum album, CardAlbum.Shown card)
    {
        (this.album, this.card) = (album, card);
        AutomationProperties.SetName(this, "Cromo en grande");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 14;
        Background = new RadialGradientBrush(Color.FromRgb(0x33, 0x2C, 0x66), Color.FromRgb(0x10, 0x0F, 0x20)) { RadiusX = 0.7, RadiusY = 0.8 };
        name = White("", 24, FontWeights.SemiBold);
        about = White("", 13.5, FontWeights.Normal);
        about.Opacity = 0.8;
        said = Pieces.Text("", 13, "MintBrush", FontWeights.SemiBold, new Thickness(20, 4, 20, 0), TextAlignment.Center);
        AutomationProperties.SetLiveSetting(said, AutomationLiveSetting.Polite);
        said.Visibility = Visibility.Collapsed;
        show = Quiet("", Display);
        actions.Children.Add(show);
        actions.Children.Add(Quiet("_Dar la vuelta", stage.TurnOver));
        var close = Quiet("_Cerrar", () => Closed?.Invoke());
        close.IsCancel = true;
        actions.Children.Add(close);
        var foot = new StackPanel { Margin = new Thickness(0, 0, 0, 16), Children = { name, about, versions, said, actions } };
        var all = new Grid { RowDefinitions = { new RowDefinition(), new RowDefinition { Height = GridLength.Auto } }, Children = { stage, foot } };
        Grid.SetRow(foot, 1);
        Content = all;
        Loaded += (_, _) =>
        {
            Try(Fill);
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => show.Focus());
        };
        PreviewKeyDown += (_, e) =>
        {
            // The arrows lean the card; from one button to another, with the tabulator.
            if (e.Key is not (Key.Up or Key.Down or Key.Left or Key.Right) || !ByKeyboard(e)) return;
            stage.Lean(e.Key == Key.Left ? -1 : e.Key == Key.Right ? 1 : 0, e.Key == Key.Up ? -1 : e.Key == Key.Down ? 1 : 0);
            e.Handled = true;
        };
    }

    public event Action? Closed;

    // Its version or the showcase changed.
    public event Action? Changed;

    // Those that the pad sends move among the buttons, as everywhere.
    private static bool ByKeyboard(KeyEventArgs e) => Keyboard.IsKeyDown(e.Key);

    private static TextBlock White(string words, double size, FontWeight weight)
    {
        var text = Pieces.Text(words, size, "TextBrush", weight, new Thickness(20, 0, 20, 0), TextAlignment.Center);
        text.Foreground = Brushes.White;
        return text;
    }

    private static Button Quiet(string words, Action press)
    {
        var button = new Button { Content = words, MinHeight = 38, Padding = new Thickness(16, 7, 16, 8), Margin = new Thickness(4, 8, 4, 0), Background = Pieces.Glass(0x24), Foreground = Brushes.White, BorderThickness = new Thickness(0) };
        button.Click += (_, _) => press();
        return button;
    }

    private void Try(Action what)
    {
        try { what(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Say(error.Message); }
    }

    private void Say(string words)
    {
        said.Text = words;
        said.Visibility = words.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Fill()
    {
        now = album.Now;
        stage.Show(card, now);
        versions.Children.Clear();
        var species = CardFace.SpeciesName(card.Especie);
        if (card.Recuerdo is { } id)
        {
            if (now.Recuerdos.FirstOrDefault(memory => memory.Id == id) is not { } memory) return;
            name.Text = memory.Nombre.Length > 0 ? memory.Nombre : species;
            var level = memory.Nivel > 0 ? $"{species}, nivel {memory.Nivel}" : species;
            about.Text = $"{level} · " + (memory.Tipo == MemoryKind.Campeon ? $"Ganó la Liga en {memory.Juego}" : $"Cayó en {memory.Juego}{(memory.Lugar is { Length: > 0 } place ? $", {place}" : "")}") + $" · {memory.Partida} · {memory.Fecha.ToString("d 'de' MMMM 'de' yyyy", Pieces.Spanish)}";
        }
        else
        {
            name.Text = species;
            about.Text = $"N.º {card.Especie:000} · {CardFace.NameOf(CardAlbum.RarityOf(card.Especie))}{(card.Version == CardVersion.Normal ? "" : $" · {CardFace.NameOf(card.Version)}")}";
            var had = Enum.GetValues<CardVersion>().Where(version => now.Has(card.Especie, version)).ToList();
            if (had.Count > 1)
                foreach (var version in had)
                {
                    var chip = Pieces.Chip(CardFace.NameOf(version), version == card.Version, () => Choose(version));
                    (chip.Margin, chip.Tag) = (new Thickness(3, 8, 3, 0), version);
                    versions.Children.Add(chip);
                }
        }
        show.Content = now.Vitrina.Contains(card) ? "Quitar de la _vitrina" : "Poner en la _vitrina";
    }

    // The one chosen is also the one of the album.
    private void Choose(CardVersion version)
    {
        Try(() =>
        {
            album.Choose(card.Especie, version);
            card = card with { Version = version };
            Say("");
            Fill();
            Sounds.Play(Sounds.Kind.Choose);
            Changed?.Invoke();
            versions.Children.OfType<Button>().FirstOrDefault(button => (CardVersion)button.Tag == version)?.Focus();
        });
    }

    private void Display() => Try(() =>
    {
        var on = !now.Vitrina.Contains(card);
        if (!album.Display(card, on)) Say($"Tu vitrina está llena: caben {CardAlbum.ShowcaseSize} cromos. Quita antes uno.");
        else
        {
            Say(on ? "Ya está en tu vitrina. La verás en Inicio." : "Ya no está en tu vitrina.");
            Sounds.Play(on ? Sounds.Kind.Epic : Sounds.Kind.Back);
            Changed?.Invoke();
        }
        Fill();
    });

    // The card itself. One unit of the space is one of CardFace.
    private sealed class Stage3D : Grid
    {
        private const double Far = 640, Detail = 4, Round = 11;
        private readonly Viewport3D space = new() { IsHitTestVisible = false };
        private readonly AxisAngleRotation3D across = new(new(0, 1, 0), 0), down = new(new(1, 0, 0), 0);
        private readonly GeometryModel3D back = new(), paper = new(), foil = new(), glare = new(), figure = new(), words = new();
        private readonly MeshGeometry3D foilMesh = Plate(0.8), glareMesh = Plate(1.2);
        private readonly System.Windows.Shapes.Ellipse aura = new() { IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        private readonly FrameClock clock;
        private double time, still = 1;
        // Where it is, where it goes, and the side that is seen, in half turns.
        private double yaw = -70, pitch = 8, toYaw, toPitch;
        private int side;
        private bool dragging;
        private Point last;
        private double dragged;

        public Stage3D()
        {
            Background = Brushes.Transparent;
            Cursor = Cursors.Hand;
            var moves = new Transform3DGroup { Children = { new RotateTransform3D(down), new RotateTransform3D(across) } };
            // From behind to the front: what is transparent needs that order.
            space.Children.Add(new ModelVisual3D { Content = new Model3DGroup { Children = { new AmbientLight(Colors.White), back, paper, foil, glare, words, figure } }, Transform = moves });
            Children.Add(aura);
            Children.Add(space);
            back.Geometry = Sheet(-1, -0.4);
            paper.Geometry = Sheet(1, 0);
            figure.Geometry = Sheet(1, 15);
            words.Geometry = Sheet(1, 7);
            (foil.Geometry, glare.Geometry) = (foilMesh, glareMesh);
            back.Material = Paper(CardFace.BackPicture(Detail));
            glare.Material = Light(Glare());
            clock = new FrameClock(60, 40, Move);
            SizeChanged += (_, e) => Place(e.NewSize);
            Loaded += (_, _) => { if (Motion.Enabled) clock.Start(); else { (yaw, pitch) = (toYaw, toPitch); Turn(); } };
            Unloaded += (_, _) => clock.Stop();
        }

        public void Show(CardAlbum.Shown card, CardAlbum.State now)
        {
            Material? Layer(CardLayer layer)
            {
                if (CardFace.Of(card, now, layer: layer) is not { } face) return null;
                // So near, the pixels look better as they are.
                RenderOptions.SetBitmapScalingMode(face, BitmapScalingMode.NearestNeighbor);
                return Paper(CardFace.Picture(face, Detail));
            }
            (paper.Material, figure.Material, words.Material) = (Layer(CardLayer.Paper), Layer(CardLayer.Figure), Layer(CardLayer.Words));
            var rarity = CardAlbum.RarityOf(card.Especie);
            var memory = card.Recuerdo is { } id ? now.Recuerdos.FirstOrDefault(one => one.Id == id) : null;
            var kind = memory is not null ? memory.Tipo == MemoryKind.Campeon ? Foil.Gold : Foil.None : card.Version switch
            {
                CardVersion.Dorada => Foil.Gold, CardVersion.Variocolor => Foil.Rainbow, CardVersion.Completa => Foil.Full, _ => rarity == CardRarity.Legendario ? Foil.Soft : rarity == CardRarity.Epico ? Foil.White : Foil.None,
            };
            foil.Material = kind == Foil.None ? null : Light(Shine(kind));
            var tone = memory is null ? CardFace.ColorOf(rarity, card.Version) : memory.Tipo == MemoryKind.Campeon ? CardFace.ColorOf(CardRarity.Legendario) : Color.FromRgb(0x9A, 0xA2, 0xB4);
            aura.Fill = new RadialGradientBrush(Color.FromArgb(0x78, tone.R, tone.G, tone.B), Color.FromArgb(0, tone.R, tone.G, tone.B));
            Turn();
        }

        public void TurnOver()
        {
            Sounds.Play(Sounds.Kind.Flip);
            side++;
            (toYaw, toPitch, still) = (side * 180, 0, 0);
            Now();
        }

        // Step by step, with the keys.
        public void Lean(int right, int below)
        {
            toYaw = Math.Clamp(toYaw - side * 180 + right * 12, -48, 48) + side * 180;
            toPitch = Math.Clamp(toPitch + below * 10, -40, 40);
            still = 0;
            Now();
        }

        private void Now()
        {
            if (Motion.Enabled) return;
            (yaw, pitch) = (toYaw, toPitch);
            Turn();
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            (dragging, last, dragged) = (CaptureMouse(), e.GetPosition(this), 0);
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var at = e.GetPosition(this);
            still = 0;
            if (dragging)
            {
                dragged += Math.Abs(at.X - last.X) + Math.Abs(at.Y - last.Y);
                toYaw += (at.X - last.X) * 0.55;
                toPitch = Math.Clamp(toPitch + (at.Y - last.Y) * 0.4, -60, 60);
                last = at;
            }
            else
            {
                var half = Math.Max(1, Math.Min(ActualWidth, ActualHeight * 1.3) / 2);
                toYaw = side * 180 + Math.Clamp((at.X - ActualWidth / 2) / half, -1, 1) * 30;
                toPitch = Math.Clamp((at.Y - ActualHeight / 2) / half, -1, 1) * 24;
            }
            Now();
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!dragging) return;
            ReleaseMouseCapture();
            // Whatever side it was nearer to is the one that stays; a push without dragging turns it over.
            if (dragged < 5) TurnOver();
            else Settle();
            e.Handled = true;
        }

        protected override void OnLostMouseCapture(MouseEventArgs e) => dragging = false;
        protected override void OnMouseLeave(MouseEventArgs e) { if (!dragging) Settle(); }

        private void Settle()
        {
            side = (int)Math.Round(toYaw / 180);
            (toYaw, toPitch) = (side * 180, 0);
            Now();
        }

        private void Move(double gone)
        {
            time += gone;
            // Left alone, it sways by itself.
            still = dragging || IsMouseOver ? 0 : Math.Min(1, still + gone * 0.5);
            var calm = still * still;
            var near = 1 - Math.Exp(-gone * (dragging ? 22 : 9));
            yaw += (toYaw + Math.Sin(time * 0.9) * 17 * calm - yaw) * near;
            pitch += (toPitch + Math.Sin(time * 0.63 + 1) * 8 * calm - pitch) * near;
            Turn();
        }

        private void Turn()
        {
            (across.Angle, down.Angle) = (yaw, pitch);
            // How far it is from looking straight ahead: the lights go across the card with it.
            var lean = Math.IEEERemainder(yaw, 360);
            if (Math.Abs(lean) > 95) return;
            Slide(foilMesh, 0.25 + lean / 60 * 0.25, 0.25 + pitch / 60 * 0.25);
            Slide(glareMesh, 0.25 + lean / 34 * 0.25, 0.25 + pitch / 28 * 0.25);
        }

        private void Place(Size size)
        {
            if (size.Width <= 0 || size.Height <= 0) return;
            // The card, three quarters of what there is, and that leaning it does not cut it.
            var tall = Math.Max(CardFace.Tall / 0.8, CardFace.Wide / 0.7 * size.Height / size.Width);
            var wide = tall * size.Width / size.Height;
            space.Camera = new PerspectiveCamera(new Point3D(0, 0, Far), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), Math.Atan(wide / 2 / Far) * 2 * 180 / Math.PI);
            (aura.Width, aura.Height) = (CardFace.Wide * 2.1 * size.Height / tall, CardFace.Tall * 1.5 * size.Height / tall);
        }

        private static DiffuseMaterial Paper(ImageSource picture)
        {
            var brush = new ImageBrush(picture);
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
            return new(brush);
        }

        // It adds its light to what is under it. The picture is twice as big as the card, which looks at a part of it.
        private static EmissiveMaterial Light(ImageSource picture) => new(new ImageBrush(picture) { ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 1, 1), TileMode = TileMode.FlipXY });

        // Side: 1 looks at the front; -1, behind.
        private static MeshGeometry3D Sheet(int side, double near)
        {
            double wide = CardFace.Wide / 2 + CardFace.Edge, tall = CardFace.Tall / 2 + CardFace.Edge;
            return new()
            {
                Positions = [new(-wide * side, tall, near), new(-wide * side, -tall, near), new(wide * side, -tall, near), new(wide * side, tall, near)],
                TextureCoordinates = [new(0, 0), new(0, 1), new(1, 1), new(1, 0)], TriangleIndices = [0, 1, 2, 0, 2, 3],
            };
        }

        // The shape of the card, with its corners.
        private static MeshGeometry3D Plate(double near)
        {
            var mesh = new MeshGeometry3D();
            double wide = CardFace.Wide / 2 - 0.6, tall = CardFace.Tall / 2 - 0.6;
            mesh.Positions.Add(new(0, 0, near));
            foreach (var (x, y, from) in new[] { (1, 1, 0), (-1, 1, 1), (-1, -1, 2), (1, -1, 3) })
                for (var i = 0; i <= 6; i++)
                {
                    var angle = (from + i / 6.0) * Math.PI / 2;
                    mesh.Positions.Add(new(x * (wide - Round) + Math.Cos(angle) * Round, y * (tall - Round) + Math.Sin(angle) * Round, near));
                }
            var count = mesh.Positions.Count - 1;
            for (var i = 0; i < count; i++) foreach (var index in new[] { 0, i + 1, (i + 1) % count + 1 }) mesh.TriangleIndices.Add(index);
            return mesh;
        }

        private static void Slide(MeshGeometry3D mesh, double right, double below)
        {
            var points = new PointCollection(mesh.Positions.Count);
            foreach (var at in mesh.Positions) points.Add(new(right + (at.X / CardFace.Wide + 0.5) * 0.5, below + (0.5 - at.Y / CardFace.Tall) * 0.5));
            points.Freeze();
            mesh.TextureCoordinates = points;
        }

        private enum Foil { None, White, Soft, Rainbow, Full, Gold }

        private static readonly Dictionary<Foil, ImageSource> Foils = [];
        private static ImageSource? glareOf;

        private static ImageSource Shine(Foil kind)
        {
            if (Foils.TryGetValue(kind, out var known)) return known;
            return Foils[kind] = Paint(on =>
            {
                double wide = CardFace.Wide * 2, tall = CardFace.Tall * 2;
                Color[] tones = kind switch { Foil.White => [Colors.White], Foil.Gold => [Color.FromRgb(0xFF, 0xD0, 0x50), Color.FromRgb(0xFF, 0xF6, 0xD0), Color.FromRgb(0xFF, 0xB0, 0x30)], _ => CardFace.Rainbow[..^1] };
                var (strength, bands) = kind switch { Foil.White => (0.3, 5), Foil.Soft => (0.3, 12), Foil.Rainbow => (0.5, 18), Foil.Full => (0.36, 24), _ => (0.42, 12) };
                var brush = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 0.75) };
                for (var i = 0; i < bands; i++)
                {
                    var tone = tones[i % tones.Length];
                    brush.GradientStops.Add(new(Color.FromArgb(0, tone.R, tone.G, tone.B), (i + 0.02) / bands));
                    brush.GradientStops.Add(new(Color.FromArgb((byte)(strength * 255), tone.R, tone.G, tone.B), (i + 0.5) / bands));
                    brush.GradientStops.Add(new(Color.FromArgb(0, tone.R, tone.G, tone.B), (i + 0.98) / bands));
                }
                brush.Freeze();
                on.DrawRectangle(brush, null, new Rect(0, 0, wide, tall));
                // The glitter.
                var count = kind switch { Foil.White => 40, Foil.Soft => 90, Foil.Gold => 260, _ => 170 };
                for (var i = 0; i < count; i++)
                    CardFace.Spark(on, new(Chance(i, 31) * wide, Chance(i, 32) * tall), 1 + Chance(i, 33) * (i % 9 == 0 ? 7 : 2.6), Mix(tones[i % tones.Length], Colors.White, 0.5), 0.25 + Chance(i, 34) * 0.6);
            });
        }

        private static ImageSource Glare() => glareOf ??= Paint(on =>
        {
            var light = new RadialGradientBrush { GradientStops = { new(Color.FromArgb(0x66, 255, 255, 255), 0), new(Color.FromArgb(0x26, 255, 255, 255), 0.45), new(Color.FromArgb(0, 255, 255, 255), 1) } };
            light.Freeze();
            on.DrawEllipse(light, null, new(CardFace.Wide * 1.22, CardFace.Tall * 0.62), 118, 128);
        });

        private static RenderTargetBitmap Paint(Action<DrawingContext> draw)
        {
            const double scale = 2;
            var visual = new DrawingVisual();
            using (var on = visual.RenderOpen()) draw(on);
            var picture = new RenderTargetBitmap((int)(CardFace.Wide * 2 * scale), (int)(CardFace.Tall * 2 * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            picture.Render(visual);
            picture.Freeze();
            return picture;
        }
    }
}
