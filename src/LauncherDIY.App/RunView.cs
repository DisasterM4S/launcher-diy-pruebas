using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LauncherDIY.Core;

namespace LauncherDIY.App;

// What the "Mi partida" page and its image show of a run.
internal sealed class RunView
{
    // Fresh: won since the last time it was shown.
    public sealed record Badge(bool Won, bool Fresh);

    public sealed record Fact(string Label, string Value, string Detail);

    public sealed record MemberCard(string Name, string Detail, string LevelText, string Item, string ShinyMark, ImageSource? Sprite, double Opacity = 1, string MenuName = "", string Key = "", int Species = 0, int Level = 0);

    public sealed record MilestoneCard(string Title, string Date, IReadOnlyList<MemberCard> Team);

    public sealed record Note(string Title, string Detail, string Mark, ImageSource? Sprite, double SpriteOpacity, string MenuName = "", string Key = "", int Place = -1, int Species = 0);

    // A rule of the player: how it goes, and whether only the player can tell.
    public sealed record ChallengeCard(Challenge Challenge, string Title, string Rule, string State, bool Broken, bool ByHand)
    {
        public string ButtonText => Broken ? "La sigo cumpliendo" : "La he roto";
        public string ButtonName => $"{Title}: {ButtonText.ToLowerInvariant()}";
    }

    private static readonly CultureInfo Spanish = new("es-ES");
    private static readonly Dictionary<int, ImageSource?> GreySprites = [];
    private readonly GameLook? look;

    public RunView(AzaharRun run, string name, GameLook? look, IReadOnlyList<AzaharSaveCopies.Return>? returns = null, int freshBadges = 0,
        RunChallenges? rules = null, bool changedTypes = false)
    {
        this.look = look;
        Name = name;
        Game = look?.Title ?? "";
        Badges = Enumerable.Range(0, run.BadgeSlots).Select(badge => new Badge((run.BadgeFlags >> badge & 1) != 0, (freshBadges >> badge & 1) != 0)).ToList();
        Dead = run.Deaths.Select(death => death.Pokemon.Name).ToList();
        StagesTitle = $"Equipo de cada {ArceusStory.Marks(1, run.Story)}";
        BadgeText = run.BadgeSlots == 0 ? "" : $"{run.Badges} de {run.BadgeSlots} {ArceusStory.Marks(0, run.Story)}";
        var dead = run.Deaths.Select(death => death.Pokemon.Key).Where(key => key.Length > 0).ToHashSet();
        Team = run.Team.Select(member =>
        {
            var card = Card(member);
            if (member.Egg || member.Key.Length == 0) return card;
            return dead.Contains(member.Key) ? card with { Detail = "Caído", Opacity = 0.35 }
                : card with { MenuName = $"Apuntar sobre {member.Name}", Key = member.Key, Species = member.Species, Level = member.Level };
        }).ToList();
        TeamHeading = run.SavedAt is { } saved ? $"Equipo en tu último guardado ({Day(saved)}, {saved:HH:mm})" : "Equipo";
        Milestones = run.Milestones.Select(milestone =>
            new MilestoneCard(milestone.Title, Day(milestone.Date), milestone.Team.Select(Card).ToList())).ToList();

        int caught = run.Places.Count(place => place.Estado == NuzlockeCaptureStatus.Capturado);
        int lost = run.Places.Count - caught;
        PlacesHeading = $"Encuentros por zona ({run.Places.Count})";
        Places = run.Places.OrderBy(place => place.Lugar, StringComparer.Create(Spanish, CompareOptions.NumericOrdering))
            .Select(place => (place.Estado == NuzlockeCaptureStatus.Capturado
                ? new Note(place.Lugar, place.Pokemon, place.Mas switch { 0 => "", 1 => "Y otra captura más", _ => $"Y {place.Mas} capturas más" }, EvolutionPage.Sprite(place.Especie), 1)
                : place.Especie == 0 ? new Note(place.Lugar, "Sin captura", "", null, 1)
                : new Note(place.Lugar, place.Pokemon, "Se escapó", EvolutionPage.Sprite(place.Especie), 0.4)) with
                { MenuName = place.Zona >= 0 && (run.CanCorrectPlaces || place.Clave.Length > 0 && !dead.Contains(place.Clave)) ? $"Corregir {place.Lugar}" : "", Key = dead.Contains(place.Clave) ? "" : place.Clave, Place = place.Zona, Species = place.Especie }).ToList();
        GravesHeading = $"Cementerio ({run.Deaths.Count})";
        Graves = run.Deaths.Select(death => new Note(
            death.Pokemon.Name + (death.Pokemon.Level > 0 ? $" · Nv. {death.Pokemon.Level}" : ""),
            (death.Pokemon.Name == death.Pokemon.SpeciesName ? "" : death.Pokemon.SpeciesName + " · ") +
                (death.Place ?? (death.ByHand ? "Lo apuntaste tú" : "Lugar desconocido")),
            death.At is { } at ? $"Tras {AzaharRun.Duration(at)} de juego" : "", Grey(death.Pokemon.Species), 1,
            death.ByHand ? $"Corregir la muerte de {death.Pokemon.Name}" : "", death.Pokemon.Key)).ToList();
        Pending = run.Pending;
        PendingHeading = run.Pending.Count == 1 ? "Te queda una zona con captura" : $"Zonas que aún te dan captura ({run.Pending.Count})";
        Challenges = rules is null ? [] : rules.All.Select(rule =>
        {
            var broken = rules.BreakOf(rule.Reto);
            var byHand = !RunChallenges.Checks(rule.Reto, changedTypes);
            return new ChallengeCard(rule.Reto, RunChallenges.Title(rule), RunChallenges.Rule(rule.Reto),
                broken is null ? byHand ? "En pie · lo llevas tú" : "En pie" : (broken.Segundos >= 60 ? $"Roto a las {AzaharRun.Duration(broken.Segundos)} · " : "Roto · ") + broken.Motivo, broken is not null, byHand);
        }).ToList();

        var facts = new List<Fact>();
        if (run.BadgeSlots > 0) facts.Add(new(run.Story ? "Hitos" : "Medallas", $"{run.Badges} de {run.BadgeSlots}", run.LevelCap is { } cap ? $"Tope de nivel: {cap}" : ""));
        if (run.Seconds > 0) facts.Add(new("Tiempo jugado", AzaharRun.Duration(run.Seconds), ""));
        if (caught > 0 || !run.PlacesFromSaves && run.Places.Count > 0) facts.Add(new("Capturas", caught.ToString(Spanish),
            lost switch { 0 => "No se te ha escapado ninguno", 1 => "1 oportunidad perdida", _ => $"{lost} oportunidades perdidas" }));
        if (run.SavedAt is not null) facts.Add(new("En las cajas", run.InBoxes.ToString(Spanish), "Sin contar los caídos"));
        if (run.Deaths.Count > 0 || run.Places.Count > 0) facts.Add(new("Caídos", run.Deaths.Count.ToString(Spanish), DeadliestPlace(run)));
        if (run.LongestLived is { } veteran) facts.Add(new("El más veterano", veteran.Name,
            $"{AzaharRun.Duration(veteran.Seconds)}{(veteran.Alive ? " y sigue vivo" : " hasta que cayó")}"));
        // Going back to an older save is allowed, but it shows. Whoever died again no longer counts as saved.
        if (returns is { Count: > 0 })
        {
            var spared = AzaharSaveCopies.Undone(returns.SelectMany(back => back.Deshechas).Distinct().ToList(),
                run.Deaths.Select(death => death.Pokemon.Name).ToList());
            facts.Add(new("Vueltas atrás", returns.Count.ToString(Spanish),
                spared.Count == 0 ? "Sin deshacer ninguna muerte" : $"Deshizo la muerte de {string.Join(", ", spared)}"));
        }
        Facts = facts;
    }

    // Red, Blue, Gold… do not write where each Pokémon was caught.
    public static bool Forgetful(string romPath) => PokemonGames.Recognize(romPath) is "Red" or "Green" or "Blue" or "Yellow" or "Gold" or "Silver";

    public static string SpendWords(string romPath) => Forgetful(romPath) ? "Darla por gastada" : "Se me escapó: darla por gastada";

    public string Name { get; }
    public IReadOnlyList<string> Dead { get; }
    public string Game { get; }
    public string StagesTitle { get; }
    public string BadgeText { get; }
    public string TeamHeading { get; }
    public string PlacesHeading { get; }
    public string GravesHeading { get; }
    public string PendingHeading { get; }
    public IReadOnlyList<AzaharRun.PendingPlace> Pending { get; }
    public IReadOnlyList<ChallengeCard> Challenges { get; }
    public IReadOnlyList<Badge> Badges { get; }
    public IReadOnlyList<Fact> Facts { get; }
    public IReadOnlyList<MemberCard> Team { get; }
    public IReadOnlyList<MilestoneCard> Milestones { get; }
    public IReadOnlyList<Note> Places { get; }
    public IReadOnlyList<Note> Graves { get; }

    public static Color PageColor(GameLook? look) => Mix(AccentOf(look), Color.FromRgb(0x17, 0x18, 0x2A), 0.92);

    // Colours of the game for the page and the image.
    public static void Paint(ResourceDictionary resources, GameLook? look) => Paint(resources, AccentOf(look));

    public static void Paint(ResourceDictionary resources, Color accent)
    {
        var night = Color.FromRgb(0x17, 0x18, 0x2A);
        var header = new LinearGradientBrush(Mix(accent, Colors.Black, 0.50), Mix(accent, night, 0.82), new Point(0, 0), new Point(1, 1));
        header.Freeze();
        resources["RunAccentBrush"] = Solid(accent);
        resources["RunPageBrush"] = Solid(Mix(accent, night, 0.92));
        resources["RunHeaderBrush"] = header;
    }

    public void Paint(ResourceDictionary resources) => Paint(resources, look);

    public void ShowArt(Image image) => ShowArt(image, look);

    public static void ShowArt(Image image, GameLook? look)
    {
        image.Source = look?.LegendFrame();
        RenderOptions.SetBitmapScalingMode(image, look?.IsPixelArt == true ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
    }

    private static MemberCard Card(AzaharRun.Member member) => new(member.Name,
        member.Egg ? "" : member.Name == member.SpeciesName ? $"Nv. {member.Level}" : $"{member.SpeciesName} · Nv. {member.Level}",
        member.Egg ? "" : $"Nv. {member.Level}",
        member.Item > 0 && !member.Egg ? AzaharDeadItems.Name((ushort)member.Item) : "", member.Shiny && !member.Egg ? "★" : "",
        member.Egg ? null : EvolutionPage.Sprite(member.Species));

    private static string DeadliestPlace(AzaharRun run)
    {
        if (run.Deaths.Count == 0) return "Todos siguen en pie";
        var worst = run.Deaths.Where(death => death.Place is not null).GroupBy(death => death.Place)
            .OrderByDescending(group => group.Count()).FirstOrDefault();
        return worst is not null && worst.Count() > 1 ? $"{worst.Count()} en {worst.Key}"
            : run.Deaths[^1].Place is { } last ? $"El último, en {last}" : "";
    }

    private static string Day(DateTime date) => date.ToString(date.Year == DateTime.Now.Year ? "d 'de' MMMM" : "d MMM yyyy", Spanish);

    // The dead lose their colour.
    public static ImageSource? Grey(int species)
    {
        if (GreySprites.TryGetValue(species, out var cached)) return cached;
        ImageSource? grey = null;
        if (EvolutionPage.Sprite(species) is BitmapSource sprite)
        {
            var source = new FormatConvertedBitmap(sprite, PixelFormats.Bgra32, null, 0);
            var stride = source.PixelWidth * 4;
            var pixels = new byte[stride * source.PixelHeight];
            source.CopyPixels(pixels, stride, 0);
            for (int i = 0; i < pixels.Length; i += 4)
                pixels[i] = pixels[i + 1] = pixels[i + 2] =
                    (byte)(0.114 * pixels[i] + 0.587 * pixels[i + 1] + 0.299 * pixels[i + 2]);
            grey = BitmapSource.Create(source.PixelWidth, source.PixelHeight, source.DpiX, source.DpiY, PixelFormats.Bgra32,
                null, pixels, stride);
            grey.Freeze();
        }
        return GreySprites[species] = grey;
    }

    public static Color AccentOf(GameLook? look) => (Color)ColorConverter.ConvertFromString(look?.Accent ?? "#BFEAA9");

    private static Color Mix(Color from, Color to, double amount) => Color.FromRgb(
        (byte)(from.R + (to.R - from.R) * amount), (byte)(from.G + (to.G - from.G) * amount), (byte)(from.B + (to.B - from.B) * amount));

    private static SolidColorBrush Solid(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
