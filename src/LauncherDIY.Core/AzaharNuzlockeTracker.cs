using PKHeX.Core;
using static System.Buffers.Binary.BinaryPrimitives;

namespace LauncherDIY.Core;

// Omega Ruby, and Pokémon Y once Kalos is set (when Launcher DIY knows which game runs): Y keeps the mailbox and
// the ball lock past its own BSS end and its wild battle copies elsewhere, and has no zone banner.
public sealed class AzaharNuzlockeTracker(string romPath, bool duplicates)
{
    public bool Kalos { get; set; }
    internal const uint KalosAddress = 0x00660940;
    internal const uint KalosBallLockAddress = 0x006610E0;
    internal const uint KalosWildAddress = 0x081FEBA0;
    // Pokémon Y variants with the battle observer carry this word after it (as Omega Ruby's banner variants do).
    internal const uint KalosSignatureAddress = 0x0013CAF0;
    internal uint MailboxAddress => Kalos ? KalosAddress : Address;
    internal uint BallLockTarget => Kalos ? KalosBallLockAddress : BallLockAddress;
    internal uint Wild => Kalos ? KalosWildAddress : WildAddress;
    private int Zones => Kalos ? AzaharKalosZoneNames.Count : ZoneCount;
    private (int Location, string Label) Place(int zone) => Kalos ? LocateKalos(zone) : Locate(zone);

    internal const uint Address = 0x006AE640;
    internal const int Length = 16 + 8 * 240;
    internal const uint BallPocketOffset = 0x2D8;
    internal const int BallPocketLength = 0x640;
    internal const uint ZoneMapAddress = 0x006AF100;
    internal const int ZoneCount = 536;
    // The zone whose state the banner shows. The game only fills it in when walking from one zone to the next.
    internal const uint BannerZoneAddress = 0x006AF318;
    // Battle copies of the opposing Pokémon (stored format), one slot every 0x1E4 bytes: one in single wild
    // battles, two in wild doubles and five in hordes.
    internal const uint WildAddress = 0x081FEEC8;
    private const int WildStride = 0x1E4;
    private const int WildSlots = 5;
    internal const int WildLength = WildStride * (WildSlots - 1) + 232;
    // First byte of the battle medicine credit table: the patched DllBattle refuses Poké Balls while it is set.
    // The game clears it when every battle ends.
    internal const uint BallLockAddress = 0x006AEDE0;
    private static readonly int[] Routes =
    [
        101, 102, 103, 104, 104, 105, 106, 107, 108, 109, 110, 0,
        111, 0, 111, 112, 112, 113, 114, 115, 116, 117, 118, 119, 119, 120, 120,
        121, 122, 123, 124, 125, 126, 127, 128, 129, 130, 131, 132, 133, 134,
        107, 124, 126, 0, 128, 129, 130,
    ];

    private readonly PokemonNuzlockeJournal journal = OpenJournal(romPath);
    private uint sequence;
    private bool observedOwned;
    private readonly HashSet<uint> seenPids = [];
    private readonly HashSet<uint> ignoredPids = [];
    private readonly HashSet<uint> shinyPids = [];
    private bool attached;

    public bool NeedsOwned => duplicates && !observedOwned;
    public bool NeedsBalls => !journal.CapturesEnabled;

    // Capture state shown by the patched zone banner, one byte per zone: 0 hides the text,
    // 1 shows "capture available" and 2 "already caught". The game hides it in zones without wild encounters.
    public byte[] ZoneMap()
    {
        var map = new byte[ZoneCount];
        if (!journal.CapturesEnabled) return map;
        for (int zone = 0; zone < map.Length; zone++)
            map[zone] = journal.IsSpent(Place(zone).Location) ? (byte)2 : (byte)1;
        return map;
    }

    private (ushort Zone, ushort Banner)? lastBanner;

    // Flying, doors and caves load the zone without telling the banner, which then showed the state of the last zone
    // reached on foot. Returns the zone to write, or null when the banner is right: a value that has just changed
    // comes from the game itself, which is already announcing the zone being entered.
    internal ushort? BannerZone(ushort zone, ushort banner)
    {
        var last = lastBanner;
        bool stale = zone < ZoneCount && zone != banner &&
            (last is null || banner == 0 || zone != last.Value.Zone && banner == last.Value.Banner);
        lastBanner = (zone, stale ? zone : banner);
        return stale ? zone : null;
    }

    // Journals written before zones had names say "Zona N"; they keep their keys and get the place name.
    internal static PokemonNuzlockeJournal OpenJournal(string romPath)
    {
        var journal = new PokemonNuzlockeJournal(Path.Combine(Path.GetDirectoryName(romPath)!,
            Path.GetFileNameWithoutExtension(romPath) + " - Nuzlocke.json"));
        journal.Relabel(location => location < 0x10000 ? Label(location) : null);
        return journal;
    }

    public static string Label(int zone) =>
        AzaharZoneNames.Of(zone) is { Length: > 0 } name ? name : $"Zona {zone}";

    // Kalos: every zone of a route, and every zone of one named place (floors of a cave, parts of a town), share
    // one capture chance. Locations stay above 0xFFFF so the Omega Ruby relabelling never touches them.
    public static (int Location, string Label) LocateKalos(int zone)
    {
        var name = AzaharKalosZoneNames.Of(zone);
        if (name.Length == 0) return (0x20000 + zone, $"Zona {zone}");
        if (System.Text.RegularExpressions.Regex.Match(name, @"^Ruta (\d+)$") is { Success: true } route)
            return (0x10000 + int.Parse(route.Groups[1].Value), name);
        int first = zone;
        while (first > 0 && AzaharKalosZoneNames.Of(first - 1) == name) first--;
        for (int other = 0; other < first; other++)
            if (AzaharKalosZoneNames.Of(other) == name) { first = other; break; }
        return (0x20000 + first, name);
    }

    // Zones of a route share one capture chance. Besides the main zones in the table, side zones the game
    // names "Ruta N" (under the Cycling Road, Route 104 near the woods, Route 123...) belong to that route.
    public static (int Location, string Label) Locate(int zone)
    {
        bool listed = zone >= 23 && zone - 23 < Routes.Length;
        int route = listed ? Routes[zone - 23] : 0;
        if (!listed && System.Text.RegularExpressions.Regex.Match(Label(zone), @"^Ruta (\d+)$") is { Success: true } named)
            route = int.Parse(named.Groups[1].Value);
        return route == 0 ? (zone, Label(zone)) : (0x10000 + route, $"Ruta {route}");
    }

    // Returns the ball lock for a newly started battle (1 refuses Poké Balls), or null when nothing changed.
    // The copies stay in memory after the battle, so only PIDs never seen before mean a new battle; whatever
    // is there when the watcher attaches is only remembered. Wild opponents already carry the player's
    // trainer ID; trainers' Pokémon do not. Hordes and wild doubles can never be caught and do not count.
    public byte? BallLock(byte[] data, int zone, uint playerId, IProgress<string> status)
    {
        if (data.Length != WildLength) return null;
        var opponents = new List<PK6>();
        for (int slot = 0; slot < WildSlots; slot++)
        {
            var stored = data.AsSpan(slot * WildStride, 232);
            if (stored[4] != 0 || stored[5] != 0) continue;
            var pokemon = new PK6(stored.ToArray());
            if (pokemon is { ChecksumValid: true, Species: > 0 and <= 721 } && !seenPids.Contains(pokemon.PID))
                opponents.Add(pokemon);
        }
        bool first = !attached;
        attached = true;
        if (opponents.Count == 0) return null;
        if (seenPids.Count > 4096) seenPids.Clear();
        foreach (var pokemon in opponents) seenPids.Add(pokemon.PID);
        if (first) return null;
        opponents.RemoveAll(pokemon => pokemon.ID32 != playerId);
        if (opponents.Count == 0) return null;
        var (location, label) = Place(zone);
        if (opponents.Count > 1)
        {
            foreach (var pokemon in opponents) ignoredPids.Add(pokemon.PID);
            if (journal.CapturesEnabled)
                status.Report($"Nuzlocke · {label} · {(opponents.Count == 2 ? "Combate doble" : "Horda")}: " +
                    "no se puede capturar y no gasta la oportunidad.");
            return 1;
        }
        if (!journal.CapturesEnabled || zone >= Zones) return 0;
        var wild = opponents[0];
        if (wild.IsShiny)
        {
            // A shiny can always be caught, and it does not spend the place's opportunity.
            ignoredPids.Add(wild.PID);
            shinyPids.Add(wild.PID);
            status.Report($"Nuzlocke · {label} · ¡Shiny! Se puede capturar y no gasta la oportunidad.");
            return 0;
        }
        var decision = journal.CaptureDecision(location, wild.Species, duplicates);
        if (decision == NuzlockeEncounterDecision.Eligible) return 0;
        var name = SpeciesName.GetSpeciesName(wild.Species, (int)LanguageID.Spanish);
        if (decision == NuzlockeEncounterDecision.DuplicateFamily)
        {
            // A repeated family: fleeing keeps the place's opportunity, catching it spends it.
            status.Report($"Nuzlocke · {label} · {name} pertenece a una familia ya capturada: " +
                "puedes huir sin gastar la oportunidad o capturarlo como la captura de la zona.");
            return 0;
        }
        status.Report($"Nuzlocke · {label} · Poké Balls bloqueadas: la oportunidad de captura ya se usó.");
        return 1;
    }
    public void ObserveBag(byte[] pocket)
    {
        if (HasBalls(pocket)) journal.EnableCaptures();
    }

    internal static bool HasBalls(byte[] pocket)
    {
        for (int offset = 0; offset + 4 <= pocket.Length; offset += 4)
        {
            if (ReadUInt16LittleEndian(pocket.AsSpan(offset)) is >= 1 and <= 16 &&
                ReadUInt16LittleEndian(pocket.AsSpan(offset + 2)) != 0) return true;
        }
        return false;
    }

    public void RegisterOwned(byte[][] team)
    {
        journal.RegisterOwned(team.Select(PokemonShowdownExport.ReadPokemon)
            .Where(pokemon => !pokemon.IsEgg).Select(pokemon => pokemon.Species));
        observedOwned = true;
    }

    public void Observe(byte[] data, IProgress<string> status)
    {
        if (data.Length != Length) return;
        uint latest = ReadUInt32LittleEndian(data);
        if (latest < sequence)
            sequence = 0;
        while (sequence != latest)
        {
            uint id = Math.Max(sequence + 1, latest > 8 ? latest - 7 : 1);
            int offset = 16 + (int)((id - 1) & 7) * 240;
            var entry = data.AsSpan(offset, 240);
            if (ReadUInt32LittleEndian(entry) != id) return;
            int zone = ReadUInt16LittleEndian(entry[4..]);
            var (location, label) = Place(zone);
            var pokemon = new PK6(entry[8..].ToArray());
            bool caught = entry[6] == 5;
            if (ignoredPids.Contains(pokemon.PID))
            {
                if (shinyPids.Contains(pokemon.PID) && caught && pokemon.ChecksumValid && pokemon.Species is > 0 and <= 721)
                {
                    journal.RegisterOwned([pokemon.Species]);
                    status.Report($"Nuzlocke · {label} · Shiny capturado: " +
                        $"{SpeciesName.GetSpeciesName(pokemon.Species, (int)LanguageID.Spanish)}.");
                }
                sequence = id;
                continue;
            }
            if ((journal.CapturesEnabled || caught) && zone < Zones && pokemon.ChecksumValid &&
                pokemon.Species is > 0 and <= 721)
            {
                if (caught) journal.EnableCaptures();
                var decision = journal.Record(location, label, pokemon.Species, caught, duplicates);
                var name = SpeciesName.GetSpeciesName(pokemon.Species, (int)LanguageID.Spanish);
                var detail = decision switch
                {
                    NuzlockeEncounterDecision.DuplicateFamily => $"{name} pertenece a una familia repetida: la oportunidad sigue libre.",
                    NuzlockeEncounterDecision.Spent => "La oportunidad de captura ya se usó.",
                    _ => caught ? $"{name} capturado." : $"Oportunidad gastada sin capturar a {name}.",
                };
                status.Report($"Nuzlocke · {label} · {detail}");
            }
            sequence = id;
        }
    }
}
