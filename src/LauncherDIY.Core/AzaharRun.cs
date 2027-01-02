using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using PKHeX.Core;

namespace LauncherDIY.Core;

// Everything Launcher DIY knows about a run, for the "Mi partida" page: the team and badges of the last in-game save,
// the team that won each badge, the catches of each place and the dead. It only reads, so it works with the game closed.
public sealed class AzaharRun
{
    // Key: which Pokémon it is in the diary (RunDiary.KeyOf); empty when it comes from a list without it.
    public sealed record Member(ushort Species, string Nickname, int Level, int Item, bool Shiny, bool Egg, string Key = "")
    {
        public string SpeciesName => PKHeX.Core.SpeciesName.GetSpeciesName(Species, (int)LanguageID.Spanish);
        public string Name => Egg ? "Huevo" : Nickname.Length > 0 ? Nickname : SpeciesName;
    }

    // Seconds played when it was reached, if known.
    public sealed record Milestone(string Title, DateTime Date, IReadOnlyList<Member> Team, double? Seconds = null);

    // A place that still gives a capture. Number: that of the saves of the game.
    public sealed record PendingPlace(int Number, string Name);

    // Level 0 or Place null: not known (deaths seen only in the statistics, or only in the Muertos box).
    // ByHand: noted by the player, who can take it back.
    public sealed record Death(Member Pokemon, string? Place, double? At, bool ByHand = false);

    public sealed record Veteran(string Name, ushort Species, double Seconds, bool Alive);

    private const string DeadBoxName = "Muertos";

    public IReadOnlyList<Member> Team { get; private set; } = [];
    public IReadOnlyList<Milestone> Milestones { get; private set; } = [];
    public IReadOnlyList<NuzlockeCapture> Places { get; private set; } = [];
    // True when the places come from the saves: the player can correct them. The live journal closes them by itself.
    public bool PlacesFromSaves { get; private set; }
    // The game itself writes in the save which ones are spent, with or without a capture: there is nothing to correct.
    public bool PlacesFromGame { get; private set; }
    public bool CanCorrectPlaces => PlacesFromSaves && !PlacesFromGame;
    public IReadOnlyList<PendingPlace> Pending { get; private set; } = [];
    // The open game is a new run and the diary is still that of the one before.
    public bool NotSavedYet { get; private set; }
    // Those of the game with wild Pokémon.
    public int PlaceCount { get; private set; }
    public IReadOnlyList<Death> Deaths { get; private set; } = [];
    public Veteran? LongestLived { get; private set; }
    public DateTime? SavedAt { get; private set; }
    public int Badges { get; private set; }
    // One bit per badge, the first leader's the lowest.
    public int BadgeFlags { get; private set; }
    public int BadgeSlots { get; private set; } = 8;
    // Its badges are the milestones of Leyendas Pokémon: Arceus.
    public bool Story => Region == AzaharRivals.Region.Hisui;
    public bool LeagueWon => Milestones.Any(milestone => milestone.Title.StartsWith("Liga", StringComparison.Ordinal));
    public AzaharRivals.Region Region { get; private set; }
    // "Reglas de la Liga": the level cap follows each rival of the League.
    public bool LeagueRules { get; private set; }
    // The variant says it was made with "Límite de nivel", even when it does not carry its own caps.
    public bool Capped { get; private set; }
    public int InBoxes { get; private set; }
    public double Seconds { get; private set; }
    // Obedience cap with these badges, only for variants that carry their own caps.
    public int? LevelCap { get; private set; }
    // Parts that exist but could not be read, to tell the player instead of showing them as empty.
    public IReadOnlyList<string> Unreadable { get; private set; } = [];

    public bool IsEmpty => Team.Count + Milestones.Count + Places.Count + Deaths.Count == 0;

    // Omega Ruby, Alpha Sapphire, X and Y: the games whose saves and records are PK6.
    public static bool Supports(string romPath) =>
        AzaharSaves.ReadTitleId(romPath) is 0x0004000000055D00 or 0x0004000000055E00 or 0x000400000011C400 or 0x000400000011C500;

    // The games whose next rivals the engine can read.
    public static bool HasRivals(string romPath) => Supports(romPath) || PokemonGames.IsPlatinum(romPath) || PokemonGames.IsArceus(romPath);

    // Now: the Pokémon of the open game, for the places spent since the last save. Closed: those that the game itself says.
    public static AzaharRun Load(string romPath, string? saveFile, IReadOnlyList<PKM>? now = null, IReadOnlySet<int>? closed = null)
    {
        var run = new AzaharRun();
        var unreadable = new List<string>();
        void Try(string part, Action read)
        {
            try
            {
                read();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or
                InvalidDataException or ArgumentException or KeyNotFoundException or InvalidOperationException or FormatException)
            {
                unreadable.Add(part);
            }
        }

        var stem = Path.Combine(Path.GetDirectoryName(romPath)!, Path.GetFileNameWithoutExtension(romPath));
        var graves = new Dictionary<uint, Member>();
        double savedSeconds = 0;
        if (saveFile is not null && File.Exists(saveFile))
        {
            // A ROM that cannot be identified (moved, for example) may still be one of 3DS: its save tells.
            var game = PokemonGames.Recognize(romPath);
            Try("el guardado del juego", () => savedSeconds = game is null || Supports(romPath) ? run.ReadSave(saveFile, graves) : run.ReadOther(saveFile, game));
        }
        Try("los equipos de cada medalla", () => run.ReadMilestones(stem + " - Showdown", PokemonGames.IsArceus(romPath)));
        Try("el diario del Nuzlocke", () =>
        {
            if (File.Exists(stem + " - Nuzlocke.json"))
                run.Places = Numbered(new PokemonNuzlockeJournal(stem + " - Nuzlocke.json").Places);
        });
        AzaharStats? stats = null;
        Try("las estadísticas", () => stats = new AzaharStats(romPath));
        run.ReadStats(stats, graves);
        run.Seconds = stats is { Seconds: > 0 } ? stats.Seconds : savedSeconds;
        Try("el diario de la partida", () => run.ReadDiary(romPath, stem, now ?? [], closed));
        // The last badge team tells the badges when there is no save to read.
        if (run.SavedAt is null)
        {
            run.Badges = run.Milestones.Count(milestone => !milestone.Title.StartsWith("Liga", StringComparison.Ordinal));
            run.BadgeFlags = (1 << Math.Min(run.Badges, 8)) - 1;
        }
        if (File.Exists(AzaharLevelCaps.SidecarPath(romPath)))
            run.LevelCap = AzaharLevelCaps.Cap(romPath, run.Badges);
        var options = PokemonRandomizationCode.OfVariant(romPath)?.Options;
        bool platinum = PokemonGames.IsPlatinum(romPath);
        // The variants of Platinum and Arceus always write their caps, also when they do not have the option.
        bool arceus = PokemonGames.IsArceus(romPath);
        if (arceus && !ArceusRules.Has(romPath, ArceusRules.Capped)) run.LevelCap = null;
        if (platinum && options is not null && !options.Contains(PokemonOption.LevelCap)) run.LevelCap = null;
        run.Capped = run.LevelCap is not null || options?.Contains(PokemonOption.LevelCap) == true;
        run.LeagueRules = AzaharLeague.Load(romPath) is not null || (platinum || arceus) && options?.Contains(PokemonOption.LeagueRules) == true;
        run.Region = platinum ? AzaharRivals.Region.Sinnoh : arceus ? AzaharRivals.Region.Hisui
            : AzaharSaves.ReadTitleId(romPath) is 0x0004000000055D00 or 0x0004000000055E00 ? AzaharRivals.Region.Kalos : AzaharRivals.Region.Hoenn;
        run.Unreadable = unreadable;
        return run;
    }

    // The team and the boxes of a save, as the evolutions page reads them from the open game. Null when it cannot be read.
    public static AzaharShowdownSession.Collection? ReadCollection(string saveFile, string? romPath = null)
    {
        try
        {
            if (romPath is not null && PokemonGames.IsArceus(romPath))
                return PokemonProgress.Open(saveFile, "Arceus") is SAV8LA { ChecksumsValid: true } hisui && PokemonProgress.Of(hisui) is not null ? ArceusStory.Collect(hisui) : null;
            if (romPath is not null && PokemonGames.IsPlatinum(romPath))
                return PokemonProgress.Open(saveFile, "Platinum") is SAV4Pt { ChecksumsValid: true } platinum && PokemonProgress.Of(platinum) is not null ? OfPlatinum(platinum) : null;
            var sav = OpenSave(saveFile);
            var found = Enumerable.Range(0, sav.PartyCount).Select(slot => ("Equipo", sav.GetPartySlotAtIndex(slot))).ToList();
            for (int box = 0; box < sav.BoxCount; box++)
            {
                var name = ((IBoxDetailName)sav).GetBoxName(box);
                if (name == DeadBoxName) continue;
                for (int slot = 0; slot < sav.BoxSlotCount; slot++)
                    found.Add((name.Length == 0 ? $"Caja {box + 1}" : name, sav.GetBoxSlotAtIndex(box, slot)));
            }
            return new AzaharShowdownSession.Collection(found.Where(entry => entry.Item2 is PK6 { Species: > 0 and <= 721, IsEgg: false })
                .Select(entry => new AzaharShowdownSession.StoredPokemon(entry.Item1, (PK6)entry.Item2)).ToList(), BadgesOf(sav));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            return null;
        }
    }

    private static AzaharShowdownSession.Collection OfPlatinum(SAV4Pt save)
    {
        var all = save.PartyData.OfType<PK4>().Where(member => member is { Species: > 0, ChecksumValid: true }).Select(member => ((PKM)member, "")).ToList();
        for (int box = 0; box < save.BoxCount; box++)
            for (int slot = 0; slot < save.BoxSlotCount; slot++)
                if (save.GetBoxSlotAtIndex(box, slot) is PK4 { Species: > 0, ChecksumValid: true } stored) all.Add((stored, MelonGymSave.BoxName(save.GetBoxName(box), box)));
        return MelonGymSave.Collect(all, (byte)save.Badges, null);
    }

    private static byte BadgesOf(SAV6 sav) => (byte)(sav switch
    {
        SAV6AO oras => oras.Misc.Badges,
        SAV6XY kalos => kalos.Misc.Badges,
        _ => 0,
    });

    private static SAV6 OpenSave(string saveFile)
    {
        byte[] data;
        // Azahar may be writing it at this moment.
        using (var stream = new FileStream(saveFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            data = new byte[stream.Length];
            stream.ReadExactly(data);
        }
        SAV6 sav = data.Length == SaveUtil.SIZE_G6XY ? new SAV6XY(data)
            : data.Length == SaveUtil.SIZE_G6ORAS ? new SAV6AO(data)
            : throw new InvalidDataException("El guardado no tiene el tamaño esperado.");
        if (!sav.ChecksumsValid) throw new InvalidDataException("El guardado está a medias.");
        return sav;
    }

    // The save of any Pokémon game, or null when it is blank or cannot be understood.
    internal static SaveFile? OpenAny(string romPath, string saveFile)
    {
        var game = PokemonGames.Recognize(romPath);
        return game is null || Supports(romPath) ? OpenSave(saveFile)
            : PokemonProgress.Open(saveFile, game) is { } save && PokemonProgress.Of(save) is not null ? save : null;
    }

    private HashSet<string> placeNames = [];

    // Whether there is still a catch where the player is, as the list of places says. Null: nothing is caught there, or it is not known.
    public bool? CanCatchAt(string place)
    {
        // The live journal tells the floors of some caves apart.
        var name = Regex.Replace(place, @" \(\d+\)$", "");
        if (!placeNames.Contains(name)) return null;
        return PlacesFromSaves ? Pending.Any(one => one.Name == name) : Places.All(one => one.Lugar != place);
    }

    // What the saves told and the player noted, where the live journal, the graveyard and the badge teams do not reach.
    private void ReadDiary(string romPath, string stem, IReadOnlyList<PKM> now, IReadOnlySet<int>? closed)
    {
        var game = PokemonGames.Recognize(romPath);
        if (WildPlaces.OfGame(romPath) is not { } wild) return;
        placeNames = wild.Names.Values.ToHashSet();
        PlaceCount = wild.Names.Count;
        var diary = RunDiary.Open(romPath);
        PlacesFromSaves = !File.Exists(stem + " - Nuzlocke.json");
        PlacesFromGame = PlacesFromSaves && RunDiary.ClosesPlaces(romPath);
        if (PlacesFromSaves)
        {
            Places = diary.Zones.Where(zone => wild.Names.ContainsKey(zone.Key)).Select(zone => new NuzlockeCapture(wild.Names[zone.Key], (ushort)zone.Value.Especie,
                zone.Value.Especie == 0 ? "" : SpeciesName.GetSpeciesName((ushort)zone.Value.Especie, (int)LanguageID.Spanish),
                zone.Value.Clave.Length > 0 ? NuzlockeCaptureStatus.Capturado : NuzlockeCaptureStatus.SinCaptura) { Zona = zone.Key, Mas = zone.Value.Mas.Count, Clave = zone.Value.Clave }).ToList();
            (var gone, NotSavedYet) = diary.SpentWith(game!, now, closed);
            Pending = wild.Names.Where(place => !gone.Contains(place.Key)).Select(place => new PendingPlace(place.Key, place.Value)).ToList();
        }
        else
        {
            // The live journal numbers its zones in another way, but names them the same.
            var spent = Places.Select(place => Regex.Replace(place.Lugar, @" \(\d+\)$", "")).ToHashSet();
            Pending = wild.Names.Where(place => !spent.Contains(place.Value)).Select(place => new PendingPlace(place.Key, place.Value)).ToList();
        }
        // Statistics of older versions do not keep the level.
        Deaths = Deaths.Select(death => death.Pokemon.Level == 0 && diary.Dead.GetValueOrDefault(death.Pokemon.Key) is { } noted ? death with { Pokemon = death.Pokemon with { Level = noted.Nivel } } : death).ToList();
        var known = Deaths.Select(death => death.Pokemon.Key).ToHashSet();
        Deaths = [.. Deaths, .. diary.Dead.Where(fallen => !known.Contains(fallen.Key)).OrderBy(fallen => fallen.Value.Segundos)
            .Select(fallen => new Death(new Member((ushort)fallen.Value.Especie, fallen.Value.Mote, fallen.Value.Nivel, 0, false, false, fallen.Key), null, fallen.Value.Segundos, !fallen.Value.EnCaja))];
        // The fallen that are still in the boxes, other than their own one, were counted with the rest.
        InBoxes -= diary.Dead.Keys.Count(stored.Contains);
        if (Milestones.Count == 0)
            Milestones = diary.Stages.OrderBy(stage => stage.Numero).Select(stage => new Milestone(
                game is "Sun" or "Moon" or "UltraSun" or "UltraMoon" ? $"{stage.Numero}.ª isla" : game == "Arceus" ? ArceusStory.Name(stage.Numero) : $"{stage.Numero}.ª medalla", stage.Fecha,
                stage.Equipo.Select(member => Plain(new Member((ushort)member.Especie, member.Mote, member.Nivel, 0, false, false))).ToList(), stage.Segundos)).ToList();
    }

    private static Member Plain(Member member) => AzaharStats.IsSpecies(member.Nickname, member.SpeciesName) ? member with { Nickname = "" } : member;

    // Pokémon of the boxes that were counted.
    private readonly HashSet<string> stored = [];

    private double ReadSave(string saveFile, Dictionary<uint, Member> graves)
    {
        var sav = OpenSave(saveFile);

        Team = Enumerable.Range(0, sav.PartyCount).Select(slot => sav.GetPartySlotAtIndex(slot))
            .Where(pokemon => pokemon.Species > 0).Select(pokemon => Read(pokemon, pokemon.Stat_Level)).ToList();
        int inBoxes = 0;
        for (int box = 0; box < sav.BoxCount; box++)
        {
            bool dead = ((IBoxDetailName)sav).GetBoxName(box) == DeadBoxName;
            for (int slot = 0; slot < sav.BoxSlotCount; slot++)
            {
                var pokemon = sav.GetBoxSlotAtIndex(box, slot);
                if (pokemon.Species == 0 || pokemon.IsEgg) continue;
                if (dead) graves[pokemon.PID] = Read(pokemon, pokemon.CurrentLevel);
                else
                {
                    inBoxes++;
                    stored.Add(RunDiary.KeyOf(pokemon));
                }
            }
        }
        InBoxes = inBoxes;
        BadgeFlags = BadgesOf(sav);
        Badges = BitOperations.PopCount((uint)BadgeFlags);
        SavedAt = File.GetLastWriteTime(saveFile);
        return sav.PlayedHours * 3600 + sav.PlayedMinutes * 60 + sav.PlayedSeconds;
    }

    // The rest of the Pokémon games: team, badges, boxes and time. A save that is still blank is just no run yet.
    private double ReadOther(string saveFile, string? game)
    {
        // In Leyendas Pokémon: Arceus the player saves long before having a team.
        if (PokemonProgress.Open(saveFile, game) is not { } sav || sav is not SAV8LA && PokemonProgress.Of(sav) is null)
        {
            if (Blank(saveFile)) return 0;
            throw new InvalidDataException("El guardado no se entiende.");
        }
        // Items have other numbers before the fourth generation.
        Team = sav.PartyData.Where(pokemon => pokemon.Species > 0)
            .Select(pokemon => Read(pokemon, pokemon.CurrentLevel) with { Item = sav.Generation >= 4 ? pokemon.HeldItem : 0 }).ToList();
        for (int box = 0; box < sav.BoxCount; box++)
            for (int slot = 0; slot < sav.BoxSlotCount; slot++)
            {
                if (sav.GetBoxSlotAtIndex(box, slot) is not { Species: > 0, IsEgg: false } pokemon) continue;
                InBoxes++;
                stored.Add(RunDiary.KeyOf(pokemon));
            }
        (BadgeFlags, BadgeSlots) = PokemonProgress.BadgesOf(sav);
        Badges = BitOperations.PopCount((uint)BadgeFlags);
        SavedAt = File.GetLastWriteTime(saveFile);
        return sav.PlayedHours * 3600.0 + sav.PlayedMinutes * 60 + sav.PlayedSeconds;
    }

    // Emulators make the file when the game opens, before anything is saved in it.
    private static bool Blank(string saveFile)
    {
        using var stream = new FileStream(saveFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (stream.Length > 0x100000) return false;
        var data = new byte[stream.Length];
        stream.ReadExactly(data);
        return data.Count(value => value is not (0 or 0xFF)) < 64;
    }

    private static Member Read(PKM pokemon, int level) => new(pokemon.Species,
        pokemon.IsNicknamed ? pokemon.Nickname : "", level, pokemon.HeldItem, pokemon.IsShiny, pokemon.IsEgg, RunDiary.KeyOf(pokemon));

    // "<rom> - Showdown": one folder per badge or League victory with the team that won it.
    private void ReadMilestones(string directory, bool arceus)
    {
        if (!Directory.Exists(directory)) return;
        var found = new List<Milestone>();
        foreach (var folder in Directory.GetDirectories(directory))
        {
            var name = Path.GetFileName(folder);
            var file = Path.Combine(folder, "equipo.json");
            var dash = name.IndexOf('-');
            if (dash < 0 || !File.Exists(file) ||
                !int.TryParse(name[(dash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var number)) continue;
            var title = name[..dash] switch
            {
                "gimnasio" when arceus => ArceusStory.Name(number),
                "gimnasio" => $"{number}.ª medalla",
                "campeon" when arceus => $"Liga: {ArceusStory.League}",
                "campeon" => number == 1 ? "Liga Pokémon" : $"Liga Pokémon ({number}.ª vez)",
                _ => null,
            };
            if (title is null) continue;
            using var json = JsonDocument.Parse(File.ReadAllText(file));
            var team = json.RootElement.GetProperty("equipo").EnumerateArray().Select(pokemon =>
            {
                var species = pokemon.GetProperty("especie").GetUInt16();
                var nickname = pokemon.GetProperty("mote").GetString() ?? "";
                var member = new Member(species, nickname, pokemon.GetProperty("nivel").GetInt32(),
                    pokemon.GetProperty("objeto").GetInt32(), pokemon.GetProperty("variocolor").GetBoolean(),
                    pokemon.GetProperty("huevo").GetBoolean());
                return Plain(member);
            }).ToList();
            found.Add(new Milestone(title, json.RootElement.GetProperty("fechaUtc").GetDateTimeOffset().LocalDateTime, team));
        }
        Milestones = found.OrderBy(milestone => milestone.Date).ToList();
    }

    // Several zones of a cave can share its name: each one had its own chance, so they are numbered.
    private static List<NuzlockeCapture> Numbered(IReadOnlyCollection<NuzlockeCapture> places)
    {
        var repeated = places.GroupBy(place => place.Lugar).Where(group => group.Count() > 1)
            .ToDictionary(group => group.Key, _ => 0);
        return places.Select(place => repeated.ContainsKey(place.Lugar)
            ? place with { Lugar = $"{place.Lugar} ({++repeated[place.Lugar]})" } : place).ToList();
    }

    private void ReadStats(AzaharStats? stats, Dictionary<uint, Member> graves)
    {
        var deaths = new List<Death>();
        foreach (var (pid, entry) in stats?.Pokemon ?? new Dictionary<uint, AzaharStats.Entry>())
        {
            if (entry.Muerte is null) continue;
            var member = graves.Remove(pid, out var buried) ? buried : Described(entry) with { Key = pid.ToString("X8", CultureInfo.InvariantCulture) };
            deaths.Add(new Death(member, entry.Lugar, entry.Lugar is null ? null : entry.Muerte));
        }
        deaths.Sort((a, b) => Nullable.Compare(a.At, b.At));
        // Dead before the statistics existed, or while the game ran without Launcher DIY.
        deaths.InsertRange(0, graves.Values.Select(member => new Death(member, null, null)));
        Deaths = deaths;

        if (stats is null || stats.Pokemon.Count == 0) return;
        var longest = stats.Pokemon.Values.MaxBy(entry => (entry.Muerte ?? stats.Seconds) - entry.Desde)!;
        LongestLived = new Veteran(Described(longest).Name, longest.Especie,
            (longest.Muerte ?? stats.Seconds) - longest.Desde, longest.Muerte is null);
    }

    private static Member Described(AzaharStats.Entry entry) => Plain(new Member(entry.Especie, entry.Mote, entry.Nivel, 0, false, false));

    public static string Duration(double seconds)
    {
        var time = TimeSpan.FromSeconds(seconds);
        return time.TotalHours >= 1 ? $"{(int)time.TotalHours} h {time.Minutes} min" : $"{time.Minutes} min";
    }
}
