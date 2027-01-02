using System.Diagnostics;
using System.Runtime.InteropServices;
using static System.Buffers.Binary.BinaryPrimitives;

namespace LauncherDIY.Core;

// Platinum (USA) and Pokémon Boundless Black 2 running in melonDS: its RAM, read and written from outside, because the emulator has no way to ask for it.
// Everything else that their variants do is in the ROM; this is for what needs a window: the wheel and the cards of the
// badges and the rotating team (GymWatch), the team for Showdown after each leader, the statistics of the run and what its pages read.
public static class MelonSession
{
    private const int Poll = 350;

    public static bool Supported(string executable) => Path.GetFileName(executable).Equals("melonDS.exe", StringComparison.OrdinalIgnoreCase);

    // Whether the variant has something that does not work without following it. The statistics are kept of any Platinum, and of no other.
    public static bool Needed(string romPath, bool exportShowdown) => exportShowdown || AzaharGymRun.Load(romPath) is not null;

    // The team, the boxes and the closed places of the game that is open. Null: there is none, or nothing has been loaded in it.
    public static AzaharShowdownSession.Collection? ReadCollection(string romPath, int? processId = null)
    {
        if (!PokemonGames.IsPlatinum(romPath)) return null;
        try
        {
            var open = processId is { } known ? [known] : Process.GetProcessesByName("melonDS").Select(process => { using (process) return process.Id; }).ToArray();
            foreach (var id in open)
            {
                using var memory = MelonMemory.Open(id, romPath);
                if (memory?.Find() != true) continue;
                for (int tries = 0; tries < 12; tries++, Thread.Sleep(25))
                    if (MelonGame.Collect(memory, RunDiary.ClosesPlaces(romPath)) is { } read) return read;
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
            bool needed = run is not null || exportShowdown, counted = PokemonGames.IsPlatinum(romPath);
            if (!needed && !counted) return;
            using var process = Process.GetProcessById(processId);
            // Closing the emulator also closes what was being asked. It is not disposed: the exit may come late.
            var closing = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            _ = process.WaitForExitAsync(cancellation).ContinueWith(_ => closing.Cancel(), TaskScheduler.Default);
            using var memory = MelonMemory.Open(processId, romPath);
            if (memory is null)
            {
                if (needed) status.Report("Windows no deja seguir la partida de melonDS: la ruleta, las cartas, el equipo rotatorio y Showdown no funcionarán.");
                return;
            }
            MelonPlay game = PokemonGames.IsBoundless(romPath) ? new MelonUnovaGame(processId, romPath, screen, memory) : new MelonGame(processId, romPath, screen, memory);
            var watch = run is null ? null : new GymWatch(game, run, screen, status);
            var showdown = exportShowdown ? new MelonShowdown(romPath, game, status) : null;
            var stats = game is MelonGame platinum && counted ? MelonStats.Open(romPath, platinum, status) : null;
            while (!process.HasExited)
            {
                await Task.Delay(memory.Found ? Poll : 1500, closing.Token).ConfigureAwait(false);
                if (!memory.Find()) continue;
                showdown?.Look();
                stats?.Look();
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

// The main memory of the console, 4 MB from 0x02000000, inside the memory of melonDS.
internal sealed class MelonMemory : IDisposable
{
    private const uint Start = 0x02000000;
    private const int Size = 0x400000;
    // The program of the game starts here; its header, which the console leaves at the end of the memory, says which game it is.
    private const int HeaderOffset = 0x3FFE00, HeaderLength = 0x70;
    private const int PlatinumCode = 0x800;
    private static readonly byte[] Platinum = Convert.FromHexString("01C3A0E308C28CE5B600DCE1000050E3FCFFFF1AA50000EB1300A0E300F021E1");

    private readonly IntPtr process;
    private readonly byte[] header, Code;
    private readonly int CodeOffset;
    private long place;
    // Where it was the last time, for whoever asks again: it saves looking through the whole emulator.
    private static long remembered;

    private MelonMemory(IntPtr process, byte[] header, byte[] code, int codeOffset) => (this.process, this.header, Code, CodeOffset) = (process, header, code, codeOffset);

    public static MelonMemory? Open(int processId, string romPath)
    {
        var header = new byte[HeaderLength];
        var (code, codeOffset) = (Platinum, PlatinumCode);
        using (var rom = File.OpenRead(romPath))
        {
            rom.ReadExactly(header);
            if (PokemonGames.IsBoundless(romPath) || PokemonGames.IsUnova2(romPath))
            {
                // Where the program is in the file, where it starts and where the console puts it.
                uint At(int offset) => ReadUInt32LittleEndian(header.AsSpan(offset));
                codeOffset = (int)(At(0x24) - Start);
                rom.Position = At(0x20) + At(0x24) - At(0x28);
                rom.ReadExactly(code = new byte[Platinum.Length]);
            }
        }
        // Query, operation, read and write.
        var process = OpenProcess(0x0400 | 0x0008 | 0x0010 | 0x0020, false, processId);
        return process == IntPtr.Zero ? null : new MelonMemory(process, header, code, codeOffset);
    }

    public bool Found => place != 0;

    // Looks for it, or makes sure that it is still there with this same game.
    public bool Find()
    {
        if (place != 0 && Here(place)) return true;
        place = 0;
        if (Interlocked.Read(ref remembered) is not 0 and var last && Here(last))
        {
            place = last;
            return true;
        }
        long address = 0;
        var buffer = new byte[1 << 20];
        while (VirtualQueryEx(process, (nint)address, out var region, Marshal.SizeOf<Region>()) != 0)
        {
            long start = region.Base, length = region.Length;
            // In use, that can be read and written, and not a guard page.
            bool usable = region.State == 0x1000 && (region.Protection & 0x100) == 0 && (region.Protection & 0xCC) != 0 && length >= Size;
            for (long offset = 0; usable && offset < length; offset += buffer.Length - Code.Length)
            {
                int wanted = (int)Math.Min(buffer.Length, length - offset);
                if (!ReadProcessMemory(process, (nint)(start + offset), ref buffer[0], wanted, out var read) || read != wanted) break;
                for (int from = 0; buffer.AsSpan(from, wanted - from).IndexOf(Code) is var at && at >= 0; from += at + 1)
                    if (Here(start + offset + from + at - CodeOffset))
                    {
                        place = start + offset + from + at - CodeOffset;
                        Interlocked.Exchange(ref remembered, place);
                        return true;
                    }
            }
            if (start + length <= address) break;
            address = start + length;
        }
        return false;
    }

    private bool Here(long at)
    {
        var found = new byte[HeaderLength];
        return Raw(at + HeaderOffset, found) && found.AsSpan().SequenceEqual(header) && Raw(at + CodeOffset, found.AsSpan(0, Code.Length)) && found.AsSpan(0, Code.Length).SequenceEqual(Code);
    }

    private bool Raw(long at, Span<byte> data) => ReadProcessMemory(process, (nint)at, ref MemoryMarshal.GetReference(data), data.Length, out var read) && read == data.Length;

    // Null: not there, or outside of the memory of the game.
    public byte[]? Read(uint address, int length)
    {
        var data = new byte[length];
        return place != 0 && Inside(address, length) && Raw(place + (address - Start), data) ? data : null;
    }

    public uint Pointer(uint address) => Read(address, 4) is { } data && ReadUInt32LittleEndian(data) is var pointer && Inside(pointer, 4) ? pointer : 0;

    public bool Write(uint address, ReadOnlySpan<byte> data) =>
        place != 0 && Inside(address, data.Length) && WriteProcessMemory(process, (nint)(place + (address - Start)), ref MemoryMarshal.GetReference(data), data.Length, out var written) && written == data.Length;

    private static bool Inside(uint address, int length) => address >= Start && address + (long)length <= Start + Size;

    public void Dispose() => CloseHandle(process);

    // MEMORY_BASIC_INFORMATION in 64 bits.
    [StructLayout(LayoutKind.Sequential)]
    internal struct Region
    {
        public long Base, Allocation;
        public uint AllocationProtection, Partition;
        public long Length;
        public uint State, Protection, Type, Padding;
    }

    [DllImport("kernel32.dll")]
    internal static extern IntPtr OpenProcess(uint access, bool inherit, int processId);

    [DllImport("kernel32.dll")]
    internal static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll")]
    internal static extern nint VirtualQueryEx(IntPtr process, nint address, out Region region, nint length);

    [DllImport("kernel32.dll")]
    internal static extern bool ReadProcessMemory(IntPtr process, nint address, ref byte data, nint length, out nint read);

    [DllImport("kernel32.dll")]
    internal static extern bool WriteProcessMemory(IntPtr process, nint address, ref readonly byte data, nint length, out nint written);
}

// A game whose memory is read and written from outside, and that waits with its whole emulator stopped.
internal abstract class FrozenGame(int processId, string romPath, IGymScreen screen) : GymGame(romPath, screen)
{
    private readonly AzaharMoveReminder? moves = AzaharMoveReminder.Load(romPath);
    private GameFreeze? freeze;
    public int ProcessId => processId;

    protected AzaharEvolutions? Species { get; } = AzaharEvolutions.Load(romPath);
    public bool Permadeath { get; } = Has(romPath, "muertos");
    public override int[]? Caps { get; } = Has(romPath, "tope") ? AzaharLevelCaps.Load(romPath) : null;

    protected static bool Has(string romPath, string word)
    {
        var path = AzaharGymRun.SidecarPath(romPath);
        return File.Exists(path) && File.ReadLines(path).Any(line => line.Trim() == word);
    }

    private protected AzaharGymSave? Rules(MelonSave? raw) => raw?.ForRules(Species, moves, Permadeath);

    // What Showdown needs: badges, times in the Hall of Fame and the team. Also inside a building or in the middle of a conversation.
    internal abstract (uint Trainer, byte Badges, int HallCount, List<PKHeX.Core.PK6>? Team)? Progress();
    // The badges, one bit each, in the order in which they are won.
    internal virtual byte InOrder(byte badges) => badges;

    // For the statistics. Seconds that the game says it has been played, or null when there is none.
    internal virtual int? Played() => null;
    // The ones in the box of the dead.
    internal virtual List<PKHeX.Core.PK6> Dead() => [];
    // The name of where the player is, as the game shows it when one arrives.
    internal virtual string? PlaceName() => null;
    // Changed on its own by a rule: the statistics and the diary keep it as the same one.
    public event Action<uint, uint>? Renamed;
    protected void Rename(uint before, uint after) => Renamed?.Invoke(before, after);

    // Somebody is walking and everything can be read.
    protected abstract bool Ready();

    // The whole emulator stops, with the window already in front: a program that is stopped does not give its place away.
    public override async Task<bool> PauseAsync(CancellationToken cancellation)
    {
        await Screen.CoverAsync().ConfigureAwait(false);
        // It may stop while the game is in the middle of something: then it goes on for an instant.
        for (int tries = 0; tries < 10; tries++)
        {
            if ((freeze = await GameFreeze.TryAsync(processId).ConfigureAwait(false)) is null) return false;
            if (Ready()) return true;
            Thaw();
            await Task.Delay(40, cancellation).ConfigureAwait(false);
        }
        return false;
    }

    private void Thaw()
    {
        freeze?.Dispose();
        freeze = null;
    }

    public override async Task<bool> ResumeAsync(bool paused)
    {
        try { await Screen.CloseAsync(Thaw).ConfigureAwait(false); }
        finally { Thaw(); }
        return true;
    }
}

// A game that is followed there, whichever it is.
internal abstract class MelonPlay(int processId, string romPath, IGymScreen screen, MelonMemory memory) : FrozenGame(processId, romPath, screen)
{
    private protected MelonMemory Memory => memory;

    private protected sealed record Place(int Zone, float X, float Z, uint Trainer, byte Medals, int Played, uint Save) : GymPlace(Zone, X, Z, Trainer, Medals, Played);

    // --- What each game does its own way. Save: where what is saved starts ---

    // Null when nobody is walking.
    private protected abstract Place? Where();
    private protected abstract MelonSave? Raw(uint save);
    private protected abstract int? Champion(uint save);
    private protected abstract byte[]? Party(uint save);
    private protected abstract List<PKHeX.Core.PK6>? Team(byte[] party);
    private protected abstract uint CapAddress(uint save);
    private protected virtual void Written(uint save) { }
    protected override bool Ready() => Where() is { } now && Rules(Raw(now.Save)) is not null;

    public override Task<GymPlace?> WhereAsync(CancellationToken cancellation) => Task.FromResult<GymPlace?>(Where());

    public override Task<IReadOnlyList<PKHeX.Core.PK6>?> TeamAsync(GymPlace now, CancellationToken cancellation) =>
        Task.FromResult<IReadOnlyList<PKHeX.Core.PK6>?>(Party(((Place)now).Save) is { } party ? Team(party) : null);

    public override Task<bool> ChampionAsync(GymPlace now, CancellationToken cancellation) => Task.FromResult(Champion(((Place)now).Save) > 0);

    public override Task<AzaharGymSave?> ReadAsync(GymPlace now, CancellationToken cancellation) => Task.FromResult(Rules(Raw(((Place)now).Save)));

    public override Task<bool> WriteAsync(GymPlace now, AzaharGymSave before, AzaharGymSave after, CancellationToken cancellation) => Task.FromResult(Write(((Place)now).Save, before, after));


    private bool Write(uint save, AzaharGymSave before, AzaharGymSave after)
    {
        if (Raw(save) is not { } raw || Rules(raw) is not { } current || !current.Same(before)) return false;
        var wanted = raw.With(current, after);
        for (int tries = 0; tries < 3; tries++)
        {
            // What comes in goes before what goes out: interrupted halfway, something is repeated rather than lost.
            foreach (var ((offset, was), (_, data)) in raw.Pieces.Zip(wanted.Pieces))
                foreach (var (from, length) in AzaharGymSave.Changes(was, data, 4))
                    memory.Write((uint)(save + offset + from), data.AsSpan(from, length));
            Written(save);
            if (Raw(save) is not { } written) return false;
            if (written.Same(wanted))
            {
                foreach (var (was, now) in wanted.Renamed) Rename(was, now);
                return true;
            }
            raw = written;
        }
        return false;
    }

    // It is a variable of the save, so it also goes away with it when another one is loaded.
    public override Task SetCapsAsync(AzaharGymRun run, GymPlace now, CancellationToken cancellation)
    {
        int change = Caps is null ? 0 : run.CapChange(now.Badges);
        ushort wanted = change == 0 ? (ushort)0 : (ushort)(now.Badges | (128 + change) << 8);
        uint address = CapAddress(((Place)now).Save);
        if (Caps is not null && memory.Read(address, 2) is { } data && ReadUInt16LittleEndian(data) != wanted) memory.Write(address, [(byte)wanted, (byte)(wanted >> 8)]);
        return Task.CompletedTask;
    }

    public override string StillPaused => "melonDS sigue parado. Ciérralo y vuelve a abrir el juego.";
}

internal sealed class MelonGame(int processId, string romPath, IGymScreen screen, MelonMemory memory) : MelonPlay(processId, romPath, screen, memory)
{
    // Pointers of the program: the save and the player in the world.
    private const uint SaveData = 0x021C0794, FieldSystem = 0x021C07DC;
    // In the save: a word that makes the next save write the boxes too, and where what is saved starts.
    private const uint FullSave = 0x0C, Body = 0x14;
    // What the ROM adds to the level cap: the badges it is for and, from 128, the change.
    private const uint CapVariable = 0xDAC + 0x6D * 2;

    // In the save: the flags of the events; the ROM closes the place number n in that of ZoneFlag + n.
    private const uint Flags = 0xDAC + 288 * 2;
    internal const int ZoneFlag = 2288, Zones = 128;
    // In the program: what each map is, 24 bytes for each one, with the number of its name.
    private const uint Maps = 0x020E601C, MapCount = 593, MapLength = 24, MapName = 18;

    private protected override Place? Where()
    {
        uint save = Memory.Pointer(SaveData), field = Memory.Pointer(FieldSystem);
        if (save == 0 || field == 0 || Memory.Read(field, 0x6C) is not { } world || ReadUInt32LittleEndian(world.AsSpan(0x0C)) != save) return null;
        // Something is going on (a menu, a conversation, a battle), or there is no map.
        if (ReadUInt32LittleEndian(world.AsSpan(0x10)) != 0 || ReadUInt32LittleEndian(world.AsSpan(0x68)) == 0) return null;
        uint avatar = ReadUInt32LittleEndian(world.AsSpan(0x3C));
        if (Memory.Read(ReadUInt32LittleEndian(world.AsSpan(0x1C)), 4) is not { } zone || Memory.Pointer(avatar + 0x30) is not (> 0 and var body) ||
            Memory.Read(body + 0x64, 12) is not { } at || Memory.Read(save + Body + MelonGymSave.TrainerOffset, MelonGymSave.TrainerLength) is not { } trainer) return null;
        return new Place(ReadInt32LittleEndian(zone), ReadInt32LittleEndian(at), ReadInt32LittleEndian(at.AsSpan(8)), MelonGymSave.Id(trainer), MelonGymSave.Medals(trainer),
            MelonGymSave.Played(trainer), save + Body);
    }

    private protected override MelonSave? Raw(uint save) => MelonGymSave.From((offset, length) => Memory.Read(save + (uint)offset, length));

    private protected override byte[]? Party(uint save) => Memory.Read(save + MelonGymSave.PartyOffset, MelonGymSave.PartyLength);

    private protected override List<PKHeX.Core.PK6>? Team(byte[] party) => MelonGymSave.Team(party);

    private protected override uint CapAddress(uint save) => save + CapVariable;

    private protected override void Written(uint save) => Memory.Write(save - Body + FullSave, [1, 0, 0, 0]);

    internal override byte InOrder(byte badges) => AzaharRivals.InOrder(badges);

    private protected override int? Champion(uint save) => Memory.Read(save + MelonGymSave.RecordsOffset, MelonGymSave.RecordsLength) is { } records ? MelonGymSave.HallCount(records) : null;

    // Null: there is no game loaded, or somebody is being changed right now.
    internal static AzaharShowdownSession.Collection? Collect(MelonMemory memory, bool places)
    {
        uint save = memory.Pointer(SaveData);
        if (save == 0 || memory.Pointer(FieldSystem) == 0 || MelonGymSave.From((offset, length) => memory.Read(save + Body + (uint)offset, length)) is not { } raw ||
            MelonGymSave.Id(raw.Trainer) == 0 || raw.Everybody() is not { } all) return null;
        var closed = places ? memory.Read(save + Body + Flags + ZoneFlag / 8, Zones / 8) : null;
        return MelonGymSave.Collect(all, MelonGymSave.Medals(raw.Trainer), closed is null ? null : Enumerable.Range(0, Zones).Where(zone => (closed[zone / 8] >> zone % 8 & 1) != 0).ToHashSet()) with { Here = PlaceName(memory) };
    }

    // Seconds that the game says it has been played, or null when there is none.
    internal override int? Played()
    {
        uint save = Memory.Pointer(SaveData);
        return save != 0 && Memory.Pointer(FieldSystem) != 0 && Memory.Read(save + Body + MelonGymSave.TrainerOffset, MelonGymSave.TrainerLength) is { } trainer && MelonGymSave.Id(trainer) > 0
            ? MelonGymSave.Played(trainer) : null;
    }

    // The ones in the last box, when it is that of the dead.
    internal override List<PKHeX.Core.PK6> Dead()
    {
        uint save = Memory.Pointer(SaveData);
        return save != 0 && MelonGymSave.From((offset, length) => Memory.Read(save + Body + (uint)offset, length))?.Everybody() is { } all
            ? all.Where(one => one.Box == RunDiary.DeadBoxName).Select(one => MelonGymSave.ToSixth((PKHeX.Core.PK4)one.Pokemon)).ToList() : [];
    }

    // The name of where the player is, as the game shows it when one arrives.
    internal override string? PlaceName() => PlaceName(Memory);

    private static string? PlaceName(MelonMemory memory)
    {
        uint field = memory.Pointer(FieldSystem), location = field == 0 ? 0 : memory.Pointer(field + 0x1C);
        if (location == 0 || memory.Read(location, 4) is not { } map || ReadUInt32LittleEndian(map) >= MapCount) return null;
        return memory.Read(Maps + ReadUInt32LittleEndian(map) * MapLength + MapName, 1) is { } name ? PlaceOf(name[0]) : null;
    }

    internal static string? PlaceOf(int name) =>
        PKHeX.Core.GameInfo.GetStrings("es").Gen4.Met0 is var names && name > 0 && name < names.Length && names[name].Length > 0 ? names[name] : null;

    internal override (uint Trainer, byte Badges, int HallCount, List<PKHeX.Core.PK6>? Team)? Progress()
    {
        uint save = Memory.Pointer(SaveData);
        if (save == 0 || Memory.Pointer(FieldSystem) == 0 || Memory.Read(save + Body + MelonGymSave.TrainerOffset, MelonGymSave.TrainerLength) is not { } trainer || Champion(save + Body) is not { } hall ||
            Memory.Read(save + Body + MelonGymSave.PartyOffset, MelonGymSave.PartyLength) is not { } party) return null;
        return MelonGymSave.Id(trainer) is > 0 and var id ? (id, MelonGymSave.Medals(trainer), hall, MelonGymSave.Team(party)) : null;
    }

    // The battle that is going on is the program that is open over the world: what starts it, and what it works with.
    private const uint BattleStart = 0x0203D1B9, Child = 4, Working = 0x1C;
    // In what it works with: its own copy of the team and those who are fighting, with the health and the state that they have now.
    private const uint Fighting = 0x30, OwnParty = 0x68, Fighters = 0x2D40;
    private const int FighterLength = 0xC0, FighterCount = 4;

    // The battle whose team has already been seen.
    private uint seen;

    // The team as it is now, also in a battle, for its window (LiveTeam).
    internal LiveTeam.Reading Live(IReadOnlyList<PKHeX.Core.PK6> saved)
    {
        uint programs = Memory.Pointer(Memory.Pointer(FieldSystem)), battle = programs == 0 ? 0 : Memory.Pointer(programs + Child);
        uint working = battle != 0 && Memory.Read(battle, 4) is { } start && ReadUInt32LittleEndian(start) == BattleStart ? Memory.Pointer(battle + Working) : 0;
        var team = working != 0 && Memory.Pointer(working + OwnParty) is > 0 and var party && Memory.Read(party, MelonGymSave.PartyLength) is { } records ? MelonGymSave.Team(records) : null;
        // It may be still getting ready. Later, it is that the game was looking at it: what was seen before goes on being true.
        bool ready = team?.Select(one => one.PID).SequenceEqual(saved.Select(one => one.PID)) == true;
        if (!ready && working != 0 && working == seen) return LiveTeam.Nothing(LiveTeam.Situation.Empty);
        seen = ready ? working : 0;
        var members = (ready ? team! : saved).Select(one => LiveTeam.Of(one) with { Ailment = LiveTeam.Bits(one.Status_Condition) }).ToList();
        if (ready && Memory.Pointer(working + Fighting) is > 0 and var context && Memory.Read(context + Fighters, FighterCount * FighterLength) is { } fighters)
            for (int slot = 0; slot < members.Count; slot++)
                for (int place = 0; place < FighterCount; place++)
                    if (!members[slot].Egg) members[slot] = Now(fighters.AsSpan(place * FighterLength, FighterLength), team![slot], members[slot]);
        return LiveTeam.Seen(members.Select(one => one.Health == 0 ? one with { Ailment = LiveTeam.Ailment.None } : one).ToList(), ready);
    }

    private static LiveTeam.Member Now(ReadOnlySpan<byte> fighter, PKHeX.Core.PK6 one, LiveTeam.Member member)
    {
        int health = ReadInt32LittleEndian(fighter[0x4C..]), most = ReadInt32LittleEndian(fighter[0x50..]), level = fighter[0x34];
        // The same Pokémon, and of the same trainer.
        if (ReadUInt32LittleEndian(fighter[0x68..]) != one.PID || ReadUInt16LittleEndian(fighter[0x74..]) != one.TID16 || most is < 1 or > 999 || health < 0 || health > most || level is 0 or > 100) return member;
        return member with { Health = health, MaxHealth = most, Level = level, Ailment = LiveTeam.Bits(ReadInt32LittleEndian(fighter[0x6C..])), Item = LiveTeam.ItemName(ReadUInt16LittleEndian(fighter[0x78..]), false) };
    }
}

// The team that began the battle against each leader and the last one of each League that the player wins, for Showdown.
internal sealed class MelonShowdown(string romPath, FrozenGame game, IProgress<string> status)
{
    private readonly Queue<(string Checkpoint, byte[][] Team)> pending = new();
    private (uint Trainer, byte Badges, int HallCount)? previous;
    private readonly BattleStartTeam battles = new();
    private bool told;

    public void Look()
    {
        // The number of each badge is that of the order in which they are won.
        if (Ordered() is { Team: { } team } now && Ordered() is { } again && (again.Trainer, again.Badges, again.HallCount) == (now.Trainer, now.Badges, now.HallCount))
        {
            byte[][] present = [.. team.Select(Record)];
            if (previous?.Trainer != now.Trainer) battles.Forget();
            battles.Look(present);
            if (previous is { } before && before.Trainer == now.Trainer)
                foreach (var checkpoint in AzaharShowdownSession.CompletedCheckpoints((before.Badges, before.HallCount), (now.Badges, now.HallCount)))
                    pending.Enqueue((checkpoint, battles.Take(present)));
            previous = (now.Trainer, now.Badges, now.HallCount);
        }
        while (pending.TryPeek(out var item))
        {
            try
            {
                var exported = PokemonShowdownExport.WriteCheckpoint(AzaharShowdownSession.ExportDirectory(romPath), item.Checkpoint, item.Team, game is MelonUnovaGame, game is EdenGame);
                pending.Dequeue();
                status.Report($"Equipo guardado para Showdown · {exported}");
                told = false;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (!told) status.Report($"No se pudo guardar el equipo para Showdown. {error.Message}");
                told = true;
                break;
            }
        }
    }

    private (uint Trainer, byte Badges, int HallCount, List<PKHeX.Core.PK6>? Team)? Ordered() =>
        game.Progress() is { } now ? (now.Trainer, game.InOrder(now.Badges), now.HallCount, now.Team) : null;

    private static byte[] Record(PKHeX.Core.PK6 pokemon)
    {
        var record = new byte[PokemonShowdownExport.PartyRecordSize];
        pokemon.WriteEncryptedDataParty(record);
        return record;
    }
}

// The statistics of the run (AzaharStats), as Azahar's session keeps them: time, team, deaths and the summary of the League.
internal sealed class MelonStats
{
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(3.5);
    private readonly AzaharStats stats;
    private readonly FrozenGame game;
    private readonly IProgress<string> status;
    private readonly Stopwatch second = new(), look = new();
    private int? played;
    private bool begun;

    private MelonStats(AzaharStats stats, FrozenGame game, IProgress<string> status) => (this.stats, this.game, this.status) = (stats, game, status);

    // Damaged statistics are left as they are.
    public static MelonStats? Open(string romPath, FrozenGame game, IProgress<string> status)
    {
        try
        {
            var stats = new AzaharStats(romPath);
            var watch = new MelonStats(stats, game, status) { begun = stats.Pokemon.Count > 0 };
            game.Renamed += watch.stats.Rename;
            game.Renamed += (before, after) => RunDiary.Rename(romPath, before, after);
            return watch;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    public void Look()
    {
        if (game.Played() is not { } now)
        {
            played = null;
            return;
        }
        // The clock of the game tells whether it is going: stopped by Launcher DIY or by the emulator, it does not count.
        if (played is null)
        {
            stats.Begin(now);
            second.Restart();
        }
        else if (played != now)
        {
            stats.AddTime(second.Elapsed);
            second.Restart();
        }
        played = now;
        if (look.IsRunning && look.Elapsed < Every) return;
        look.Restart();
        if (game.Progress() is not { Team: { } team } progress) return;
        stats.SeeTeam(team);
        // Whoever was already dead when the statistics began did not die here.
        if (game.Permadeath && game.Dead() is { } dead)
        {
            stats.SeeDead(dead, begun ? game.PlaceName() ?? "Lugar desconocido" : null);
            begun = true;
        }
        try
        {
            if (stats.ObserveHall(progress.HallCount, team) is { } summary) status.Report($"¡Campeón! Resumen de la partida guardado en {summary}");
            stats.Save();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
