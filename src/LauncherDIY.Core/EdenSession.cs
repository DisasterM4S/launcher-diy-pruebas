using System.Diagnostics;
using System.Globalization;
using LauncherDIY.Arceus;
using PKHeX.Core;
using static System.Buffers.Binary.BinaryPrimitives;

namespace LauncherDIY.Core;

// Leyendas Pokémon: Arceus running in Eden. Everything that its variants do while they are played is done from here, with the game going on.
public static class EdenSession
{
    private const int Poll = 350;

    // Whether the variant has something that does not work without following it.
    public static bool Needed(string romPath, bool exportShowdown) => exportShowdown || AzaharGymRun.Load(romPath) is not null || EdenRules.Needed(romPath);

    // The team and the boxes of the game that is open. Null: there is none, or nothing has been loaded in it.
    public static AzaharShowdownSession.Collection? ReadCollection(string romPath, int? processId = null)
    {
        if (!PokemonGames.IsArceus(romPath)) return null;
        try
        {
            foreach (var id in processId is { } known ? [known] : EdenMemory.Running())
            {
                using var memory = EdenMemory.Open(id);
                if (memory?.Find() != true) continue;
                for (int tries = 0; tries < 12; tries++, Thread.Sleep(25))
                    if (new EdenGame(id, romPath, null!, memory) is var game && game.Collect() is { } read) return read with { Here = game.Here() };
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException) { }
        return null;
    }

    public static async Task WatchAsync(int processId, string romPath, IGymScreen screen, IProgress<string> status, bool exportShowdown, CancellationToken cancellation)
    {
        try
        {
            var run = AzaharGymRun.Load(romPath);
            bool needed = Needed(romPath, exportShowdown);
            using var process = Process.GetProcessById(processId);
            // Closing the emulator also closes what was being asked. It is not disposed: the exit may come late.
            var closing = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            _ = process.WaitForExitAsync(cancellation).ContinueWith(_ => closing.Cancel(), TaskScheduler.Default);
            using var memory = EdenMemory.Open(processId);
            if (memory is null)
            {
                if (needed) status.Report("Windows no deja seguir la partida de Eden: las reglas de este randomizado no funcionarán.");
                return;
            }
            var game = new EdenGame(processId, romPath, screen, memory);
            _ = Task.Run(game.LoadMap, closing.Token);
            var watch = run is null ? null : new GymWatch(game, run, screen, status);
            var showdown = exportShowdown ? new MelonShowdown(romPath, game, status) : null;
            var stats = MelonStats.Open(romPath, game, status);
            var rules = EdenRules.Needed(romPath) ? new EdenRules(game, run, screen, status) : null;
            while (!process.HasExited)
            {
                await Task.Delay(memory.Found ? Poll : 1500, closing.Token).ConfigureAwait(false);
                if (!memory.Find()) continue;
                showdown?.Look();
                stats?.Look();
                if (rules is not null) await rules.LookAsync(closing.Token).ConfigureAwait(false);
                if (watch is not null) await watch.LookAsync(closing.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException) { } // The emulator exited before the watcher attached.
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            status.Report($"El seguimiento de la partida se detuvo. {error.Message}");
        }
    }
}

internal sealed class EdenGame(int processId, string romPath, IGymScreen screen, EdenMemory memory) : FrozenGame(processId, romPath, screen)
{
    // In the program: who has the team that the game is using, and what there is only while a battle goes on.
    private const long Player = 0x42A7000, Battle = 0x42ECDC0, BattleTeams = 0x42ECDE0;
    private const int BattleMembers = 0x08, BattleFoe = 0x40;
    private const int TeamOffset = 0xD0, PartyOffset = 0x58, MembersOffset = 0x58, CountOffset = 0x88, RecordOffset = 0x58, StatsOffset = 0x78;
    // The parts of what is saved that are only read.
    private const int Clock = 0x1D0, ClockOffset = 0x118, Marks = 0x1D8, MarksOffset = 0x1B8, Coordinates = 0x228, AreaOffset = 0x78, PositionOffset = 0xC0, Options = 0x1E0, OptionsOffset = 0x68;

    // Where each mark is: the game makes them all when it starts and only changes what they say.
    private readonly Dictionary<ulong, long> marks = [];
    private NamedMap? map;

    internal sealed record Spot(int Zone, float X, float Z, uint Trainer, byte Medals, int Played, string Area, float Y) : GymPlace(Zone, X, Z, Trainer, Medals, Played);

    public EdenMemory Memory => memory;
    // The wheel, the cards and the trades have changed something.
    public event Action<AzaharGymSave, AzaharGymSave>? Written;

    // HisuiSave's places, where they are now.
    private long Address(int offset)
    {
        int part = offset >> 16, within = offset & 0xFFFF;
        if (part < 0x1000) return memory.Part(part) is > 0 and var start ? start + within : 0;
        if (Party() is not (> 0 and var party)) return 0;
        if (part == HisuiSave.CountAt) return party + CountOffset;
        bool record = part < HisuiSave.StatsAt;
        long member = memory.Pointer(party + MembersOffset + (part - (record ? HisuiSave.MemberAt : HisuiSave.StatsAt)) * 8);
        return member == 0 ? 0 : memory.Pointer(member + (record ? RecordOffset : StatsOffset));
    }

    private long Party() => memory.Word(Player) is > 0 and var player && memory.Pointer(player + TeamOffset) is > 0 and var team ? memory.Pointer(team + PartyOffset) : 0;

    internal byte[]? Read(int offset, int length) => Address(offset) is > 0 and var at ? memory.Read(at, length) : null;

    internal HisuiSave? Raw() => HisuiSave.From(Read);

    // The speed of the text, in the lowest bits of the options: slow, normal or fast.
    internal bool HurryText()
    {
        if (memory.Part(Options) is not (> 0 and var part) || memory.Read(part + OptionsOffset, 1) is not [var options]) return false;
        return (options & 3) == 2 || memory.Write(part + OptionsOffset, [(byte)(options & ~3 | 2)]);
    }

    internal bool Fighting => memory.Word(Battle) != 0;

    // --- The story ---

    // Null: there is no game loaded.
    internal bool? Has(string mark)
    {
        ulong key = GameText.Hash(mark);
        // Hash, name and value, after the one that goes next.
        bool Here(long at, out bool on)
        {
            var node = memory.Read(at + 0x10, 9);
            on = node is not null && node[8] != 0;
            return node is not null && ReadUInt64LittleEndian(node) == key;
        }
        if (marks.TryGetValue(key, out var known) && Here(known, out var now)) return now;
        marks.Clear();
        long table = memory.Part(Marks) is > 0 and var part ? memory.Pointer(part + MarksOffset) : 0;
        if (table == 0) return null;
        long next = memory.Pointer(table + 0x30);
        for (int count = 0; next != 0 && count < 20000; count++)
        {
            if (memory.Read(next, 0x19) is not { } node) break;
            marks[ReadUInt64LittleEndian(node.AsSpan(0x10))] = next;
            next = ReadInt64LittleEndian(node);
        }
        return marks.TryGetValue(key, out known) && Here(known, out now) ? now : null;
    }

    // --- What the rules need ---

    // Null when nobody is walking. What is open over the world does not let them move.
    internal Spot? Where()
    {
        return Fighting ? null : Stands();
    }

    // Also in a battle.
    private Spot? Stands()
    {
        if (Now() is not { } now) return null;
        long at = memory.Part(Coordinates);
        if (at == 0 || memory.Read(at + AreaOffset, 0x20) is not { } area || memory.Read(at + PositionOffset, 12) is not { } place || Party() == 0) return null;
        int end = Array.IndexOf(area, (byte)0);
        var name = System.Text.Encoding.ASCII.GetString(area, 0, end < 0 ? area.Length : end);
        if (name.Length == 0) return null;
        int zone = name.Aggregate(17, (sum, letter) => sum * 31 + letter);
        return new(zone, ReadSingleLittleEndian(place), ReadSingleLittleEndian(place.AsSpan(8)), now.Trainer, now.Badges, now.Played, name, ReadSingleLittleEndian(place.AsSpan(4)));
    }

    private (uint Trainer, byte Badges, int Played)? Now()
    {
        if (Read(HisuiSave.TrainerAt, 0x80) is not { } trainer || HisuiSave.Id(trainer) is not (> 0 and var id) || Played() is not { } played || ArceusStory.Flags(Has) is not { } badges) return null;
        return (id, (byte)badges, played);
    }

    protected override bool Ready() => Where() is not null && Rules(Raw()) is not null;

    public override Task<GymPlace?> WhereAsync(CancellationToken cancellation) => Task.FromResult<GymPlace?>(Where());

    public override Task<IReadOnlyList<PK6>?> TeamAsync(GymPlace now, CancellationToken cancellation) => Task.FromResult<IReadOnlyList<PK6>?>(Team());

    internal List<PK6>? Team() => HisuiSave.Team(Read) is { } party ? HisuiSave.Team(party) : null;

    public override Task<bool> ChampionAsync(GymPlace now, CancellationToken cancellation) => Task.FromResult(Has(ArceusStory.LeagueMark) == true);

    public override Task<AzaharGymSave?> ReadAsync(GymPlace now, CancellationToken cancellation) => Task.FromResult(Rules(Raw()));

    public override Task<bool> WriteAsync(GymPlace now, AzaharGymSave before, AzaharGymSave after, CancellationToken cancellation)
    {
        bool done = Raw() is { } raw && Rules(raw) is { } current && current.Same(before) && Write(raw, (HisuiSave)raw.With(current, after));
        if (done) Written?.Invoke(before, after);
        return Task.FromResult(done);
    }

    internal AzaharGymSave? Look() => Rules(Raw());

    // With the emulator stopped for an instant, so that nothing moves meanwhile.
    internal bool Change(Action<Spot, AzaharGymSave> work) => memory.WhileStopped(() =>
    {
        if (Where() is not { } now || Raw() is not { } raw || Rules(raw) is not { } before) return false;
        var after = before.Copy();
        work(now, after);
        return after.Same(before) || Write(raw, (HisuiSave)raw.With(before, after));
    }) == true;

    // A number that changes when somebody comes, goes, falls or levels up, or when a Vial is used. Null: it cannot be read now.
    internal int? Glance()
    {
        if (Team() is not { } team || Read(HisuiSave.BoxesAt, HisuiSave.BoxesLength) is not { } boxes || Read(HisuiSave.CarriedAt, AzaharDeadItems.HisuiCarried * 4) is not { } carried ||
            Read(HisuiSave.StoredAt, AzaharDeadItems.HisuiStored * 4) is not { } stored) return null;
        var hash = new HashCode();
        foreach (var one in team)
        {
            hash.Add(one.EncryptionConstant);
            hash.Add(one.CurrentLevel);
            hash.Add(one.Stat_HPCurrent == 0);
        }
        // The number of each one is not encrypted.
        for (int at = 0; at < boxes.Length; at += HisuiSave.RecordLength) hash.Add(ReadUInt32LittleEndian(boxes.AsSpan(at)));
        hash.Add((vials?.Count(carried) ?? 0) + (vials?.Count(stored) ?? 0));
        return hash.ToHashCode();
    }

    private readonly AzaharVials? vials = AzaharVials.Load(romPath);

    // In the village or in a camp.
    internal bool Camp => Where() is { } now && (now.Area.StartsWith("ha_area00", StringComparison.Ordinal) || map?.At(now.Area, now.X, now.Y, now.Z) is { } place && GameReport.Camps.Contains(place));

    // The player's own, as they are in the battle that goes on.
    internal IReadOnlyList<(uint Constant, int Species, int Level, int Health, int Most)>? BattleTeam() => Fighters(BattleMembers, 6);
    internal (uint Constant, int Species, int Level, int Health, int Most)? Foe() => Fighters(BattleFoe, 1) is [var foe] ? foe : null;

    private List<(uint, int, int, int, int)>? Fighters(int offset, int most)
    {
        if (memory.Word(BattleTeams) is not (> 0 and var who) || memory.Pointer(who + 0x310) is not (> 0 and var teams) || memory.Pointer(teams + 8) is not (> 0 and var block) || memory.Read(block + offset, most * 8) is not { } list) return null;
        var found = new List<(uint, int, int, int, int)>();
        for (int place = 0; place < most; place++)
            if (ReadInt64LittleEndian(list.AsSpan(place * 8)) is > 0 and var one && memory.Read(one + 0x68, 0x18) is { } data && ReadUInt16LittleEndian(data.AsSpan(8)) is > 0 and <= 905 and var species)
                found.Add((ReadUInt32LittleEndian(data), species, data[0x14], ReadUInt16LittleEndian(data.AsSpan(0xC)), ReadUInt16LittleEndian(data.AsSpan(0xA))));
        return found.Count > 0 ? found : null;
    }

    internal bool Write(HisuiSave raw, HisuiSave wanted)
    {
        for (int tries = 0; tries < 3; tries++)
        {
            // What comes in goes before what goes out: interrupted halfway, something is repeated rather than lost.
            foreach (var ((offset, was), (_, data)) in raw.Pieces.Zip(wanted.Pieces))
                foreach (var (from, length) in AzaharGymSave.Changes(was, data, 4))
                    if (Address(offset) is > 0 and var at) memory.Write(at + from, data.AsSpan(from, length));
            if (Raw() is not { } written) return false;
            if (written.Same(wanted)) return true;
            raw = written;
        }
        return false;
    }

    // The game has none of its own: EdenRules keeps them.
    public override Task SetCapsAsync(AzaharGymRun run, GymPlace now, CancellationToken cancellation) => Task.CompletedTask;

    public override string StillPaused => "Eden sigue parado. Ciérralo y vuelve a abrir el juego.";

    // --- What the statistics, Showdown and the pages need ---

    internal override int? Played() => memory.Part(Clock) is > 0 and var at && memory.Read(at + ClockOffset, 4) is { } clock ? (ReadUInt16LittleEndian(clock) * 60 + clock[2]) * 60 + clock[3] : null;

    internal override (uint Trainer, byte Badges, int HallCount, List<PK6>? Team)? Progress() => Now() is { } now ? (now.Trainer, now.Badges, Has(ArceusStory.LeagueMark) == true ? 1 : 0, Team()) : null;

    internal override List<PK6> Dead() => Raw()?.Everybody() is { } all ? [.. all.Where(one => one.Box == RunDiary.DeadBoxName).Select(one => ArceusStory.ToSixth((PA8)one.Pokemon))] : [];

    internal AzaharShowdownSession.Collection? Collect() => Now() is { } now && Raw()?.Everybody() is { } all ? ArceusStory.Collect(all, now.Badges) : null;

    // The shapes of its places take a moment to read.
    internal void LoadMap()
    {
        lock (Maps)
            if (!Maps.TryGetValue(RomPath, out map) && PokemonRandomizer.ReadArceus(RomPath, GameReport.Map) is { } read) Maps[RomPath] = map = read;
    }

    private static readonly Dictionary<string, NamedMap> Maps = [];

    // The place whose catch would be spent here, with the near ones if they count as one.
    internal string? Here()
    {
        if (map is null) LoadMap();
        return Stands() is { } now && map?.At(now.Area, now.X, now.Y, now.Z) is > 0 and var number && WildPlaces.OfGame(RomPath) is { } places ? places.Names.GetValueOrDefault(places.At(number)) : null;
    }

    internal override string? PlaceName() => Where() is { } now && map?.At(now.Area, now.X, now.Y, now.Z) is > 0 and var number && WildPlaces.Of("Arceus") is { } places ? places.Names.GetValueOrDefault(places.At(number)) : null;
}
