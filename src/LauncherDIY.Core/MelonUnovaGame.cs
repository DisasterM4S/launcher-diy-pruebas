using PKHeX.Core;
using static System.Buffers.Binary.BinaryPrimitives;

namespace LauncherDIY.Core;

// Pokémon Boundless Black 2, for the rules of the badges and Showdown; and the games that it comes from, only to look at their team (LiveTeam).
internal sealed class MelonUnovaGame(int processId, string romPath, IGymScreen screen, MelonMemory memory) : MelonPlay(processId, romPath, screen, memory)
{
    // Pointer of the program: the game in progress, with what is going on (0, nothing), its data and the map.
    private const uint Going = 0x18, Data = 0x1C, Field = 0x20;
    private readonly uint System = PokemonGames.ByHeader(romPath) == "White2" ? 0x02141134u : 0x021410F4u;
    // In its data: the save, the player in the world and the time of play.
    private const uint Player = 0x114, Time = 0x2F0;
    // A variable that the game does not use and that is saved with the others.
    private const uint CapVariable = 0x0220BEDC + 2 * 0xA9;
    // Where a battle keeps its Pokémon (LiveBattle): Boundless, which has more program, further on than the games that it comes from.
    internal readonly uint BattleArea = PokemonGames.IsBoundless(romPath) ? 0x02280000u : 0x02240000u;
    internal const int BattleLength = 0x100000;

    // Where the data of the game are and where what is saved starts. Null: nothing has been loaded.
    private (uint System, uint Data, uint Save)? Open()
    {
        uint system = Memory.Pointer(System), data = system == 0 ? 0 : Memory.Pointer(system + Data), control = data == 0 ? 0 : Memory.Pointer(data),
            held = control == 0 ? 0 : Memory.Pointer(control + 0x10), save = held == 0 ? 0 : Memory.Pointer(held + 0x34);
        return save == 0 ? null : (system, data, save);
    }

    // A battle, a menu, a conversation: anything but walking.
    internal bool Busy => Memory.Pointer(System) is > 0 and var system && Memory.Read(system + Going, 4) is { } going && ReadUInt32LittleEndian(going) != 0;

    private protected override Place? Where()
    {
        if (Open() is not var (system, data, save) || Memory.Read(system + Going, 4) is not { } going || ReadUInt32LittleEndian(going) != 0 || Memory.Pointer(system + Field) == 0 ||
            Memory.Read(data + Player, 16) is not { } at || Memory.Pointer(data + Time) is not (> 0 and var clock) || Memory.Read(clock, 4) is not { } time ||
            Memory.Read(save + MelonUnovaSave.TrainerOffset, MelonUnovaSave.TrainerLength) is not { } trainer ||
            Memory.Read(save + MelonUnovaSave.WalletOffset, MelonUnovaSave.WalletLength) is not { } wallet) return null;
        return new Place(ReadUInt16LittleEndian(at), ReadInt32LittleEndian(at.AsSpan(4)), ReadInt32LittleEndian(at.AsSpan(12)), MelonUnovaSave.Id(trainer), MelonUnovaSave.Medals(wallet),
            (ReadUInt16LittleEndian(time) * 60 + time[2]) * 60 + time[3], save);
    }

    private protected override MelonSave? Raw(uint save) => MelonUnovaSave.From(Memory.Read, save, Species);

    private protected override int? Champion(uint save) =>
        Memory.Read(save + MelonUnovaSave.RecordsOffset, MelonUnovaSave.RecordsLength) is { } records ? MelonUnovaSave.HallCount(records) : null;

    private protected override byte[]? Party(uint save) => Memory.Read(save + MelonUnovaSave.PartyOffset, MelonUnovaSave.PartyLength);

    private protected override List<PK6>? Team(byte[] party) => MelonUnovaSave.Team(party, Species);

    private protected override uint CapAddress(uint save) => CapVariable;

    internal override (uint Trainer, byte Badges, int HallCount, List<PK6>? Team)? Progress()
    {
        if (Open() is not var (_, _, save) || Memory.Read(save + MelonUnovaSave.TrainerOffset, MelonUnovaSave.TrainerLength) is not { } trainer || MelonUnovaSave.Id(trainer) == 0 ||
            Memory.Read(save + MelonUnovaSave.WalletOffset, MelonUnovaSave.WalletLength) is not { } wallet || Champion(save) is not { } hall || Party(save) is not { } party) return null;
        return (MelonUnovaSave.Id(trainer), MelonUnovaSave.Medals(wallet), hall, Team(party));
    }
}
