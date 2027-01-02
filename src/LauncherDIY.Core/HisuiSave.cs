using System.Text;
using PKHeX.Core;
using static System.Buffers.Binary.BinaryPrimitives;

namespace LauncherDIY.Core;

// What is saved of Leyendas Pokémon: Arceus, as it is in the memory of the console, and its translation to what the rules of the badges understand.
internal sealed class HisuiSave : MelonSave
{
    // Where each part is: the object of EdenMemory.Part above, and the place in it below.
    internal const int BoxesAt = 0x1F0 << 16 | 0x68;
    private const int NamesAt = 0x1F8 << 16 | 0x68, PurseAt = 0x210 << 16 | 0x6C;
    internal const int TrainerAt = 0x218 << 16 | 0x68, CarriedAt = 0x230 << 16 | 0x68, StoredAt = 0x1E8 << 16 | 0x68;
    // Those of the team are apart, as the game uses them: what is saved of them is only a copy of the last time. One number for each.
    internal const int MemberAt = 0x1000, StatsAt = 0x1010, CountAt = 0x1020;
    private const int TrainerLength = 0x80, NamesLength = 32 * AzaharGymSave.BoxNameSize, MemberLength = 0x178;
    internal const int RecordLength = 0x168, BoxesLength = 32 * AzaharDeadItems.Slots * RecordLength;
    private const int Carried = AzaharDeadItems.HisuiCarried * 4;
    // In the block of the player.
    private const int IdOffset = 0x10, VersionOffset = 0x14, GenderOffset = 0x15, LanguageOffset = 0x17, NameOffset = 0x20;
    // Villa Jubileo: it is not one of the places where Pokémon are caught, so nobody who is given spends one.
    private const ushort Village = 6;

    public required byte[] Purse { get; init; }

    // In the order in which they are written: while the emulator is stopped, nobody sees them halfway.
    internal override IEnumerable<(int Offset, byte[] Data)> Pieces =>
        [(BoxesAt, Boxes), (NamesAt, Names), (CarriedAt, Bag[..Carried]), (StoredAt, Bag[Carried..]), (PurseAt, Purse), .. Enumerable.Range(0, 6).SelectMany<int, (int, byte[])>(slot =>
        [(MemberAt + slot << 16, Party[(8 + slot * MemberLength)..(8 + slot * MemberLength + RecordLength)]), (StatsAt + slot << 16, Party[(8 + slot * MemberLength + RecordLength)..(8 + (slot + 1) * MemberLength)])]),
        (CountAt << 16, Party[4..8])];

    internal static byte[]? Team(Func<int, int, byte[]?> read)
    {
        var party = new byte[8 + 6 * MemberLength];
        if (read(CountAt << 16, 4) is not { } count) return null;
        count.CopyTo(party, 4);
        for (int slot = 0; slot < 6; slot++)
        {
            if (read(MemberAt + slot << 16, RecordLength) is not { } record || read(StatsAt + slot << 16, MemberLength - RecordLength) is not { } stats) return null;
            record.CopyTo(party, 8 + slot * MemberLength);
            stats.CopyTo(party, 8 + slot * MemberLength + RecordLength);
        }
        return party;
    }

    internal static HisuiSave? From(Func<int, int, byte[]?> read) =>
        read(TrainerAt, TrainerLength) is { } trainer && Team(read) is { } party && read(BoxesAt, BoxesLength) is { } boxes && read(NamesAt, NamesLength) is { } names &&
        read(CarriedAt, Carried) is { } carried && read(StoredAt, AzaharDeadItems.HisuiStored * 4) is { } stored && read(PurseAt, 4) is { } purse
            ? new HisuiSave { Trainer = trainer, Party = party, Boxes = boxes, Names = names, Bag = [.. carried, .. stored], Purse = purse } : null;

    internal static List<PK6>? Team(byte[] party) => new HisuiSave { Trainer = [], Party = party, Boxes = [], Names = [], Bag = [], Purse = [] }.Team();

    internal static uint Id(ReadOnlySpan<byte> trainer) => ReadUInt32LittleEndian(trainer[IdOffset..]);

    internal static string ItemName(int item)
    {
        var names = Items.Value;
        // Some say which game they are of, because another one has one that is called the same.
        return item > 0 && item < names.Length && names[item].Length > 0 ? names[item].Replace(" (LA)", "") : $"objeto {item}";
    }

    private static readonly Lazy<string[]> Items = new(() => [.. GameInfo.GetStrings("es").GetItemStrings(EntityContext.Gen8a)]);

    // --- From the game to the rules ---

    protected override int Stored => RecordLength;
    protected override int BoxCount => 32;
    // Those that are always open; the rest are opened little by little.
    protected override int Open => 8;
    protected override int PartySize => MemberLength;
    protected override uint Money { get => ReadUInt32LittleEndian(Purse); set => WriteUInt32LittleEndian(Purse, value); }

    // The game leaves something written in the empty places of its boxes.
    protected override bool Empty(ReadOnlySpan<byte> record) => Vacant(record) || ReadUInt32LittleEndian(record) == 0 && new PA8(record.ToArray()).Species == 0;

    protected override void Leave(Span<byte> record)
    {
        if (record.Length == RecordLength)
            for (int place = 0; place < Boxes.Length; place += RecordLength)
                if (Boxes.AsSpan(place, RecordLength) is var other && !other.Overlaps(record) && Empty(other))
                {
                    other.CopyTo(record);
                    return;
                }
        var nobody = new PA8();
        nobody.Data.Clear();
        if (record.Length == RecordLength) nobody.WriteEncryptedDataStored(record);
        else nobody.WriteEncryptedDataParty(record);
    }

    protected override PKM Nobody => new PA8();

    protected override PKM? OpenRecord(ReadOnlySpan<byte> record) => OpenOne(record);

    private static PA8? OpenOne(ReadOnlySpan<byte> record)
    {
        if (Vacant(record)) return null;
        // Those of the boxes do not have the stats behind.
        var data = new byte[MemberLength];
        new PA8(record.ToArray()).Data.CopyTo(data);
        return new PA8(data) is { ChecksumValid: true, Species: > 0 and <= 905 } pokemon ? pokemon : null;
    }

    protected override PK6 Translate(PKM old) => ArceusStory.ToSixth((PA8)old);

    protected override AzaharGymSave Rules(List<byte[]> party, byte[] boxes, byte[] layout, AzaharEvolutions? species, AzaharMoveReminder? moves, bool permadeath) => new()
    {
        Kalos = false, Hisui = true, Party = party, Boxes = boxes, Layout = layout, Bag = [.. Bag], Money = Money, Permadeath = permadeath, Species = species, Moves = moves,
        Trainer = Player(Trainer.AsSpan(IdOffset), (GameVersion)Trainer[VersionOffset], Trainer[GenderOffset], Trainer[LanguageOffset], StringConverter8.GetString(Trainer.AsSpan(NameOffset, 0x1A))),
    };

    protected override string Name(int box) => StringConverter8.GetString(Names.AsSpan(box * AzaharGymSave.BoxNameSize, AzaharGymSave.BoxNameSize));

    internal List<(PKM Pokemon, string Box)>? Everybody() => All(box => Name(box).Trim());

    // --- From the rules to the game ---

    protected override MelonSave With(byte[] bag) => new HisuiSave { Trainer = [.. Trainer], Party = [.. Party], Boxes = [.. Boxes], Names = [.. Names], Bag = bag, Purse = [.. Purse] };

    protected override void Rename(int box, string name)
    {
        var place = Names.AsSpan(box * AzaharGymSave.BoxNameSize, AzaharGymSave.BoxNameSize);
        place.Clear();
        Encoding.Unicode.GetBytes(name.Length > 16 ? name[..16] : name).CopyTo(place);
    }

    // There are no letters.
    protected override void GiveMail(ushort item) { }
    protected override void NoMail(PKM pokemon) { }

    protected override PKM Back(PK6 wanted, Source? source)
    {
        if (source is null) return Newcomer(wanted);
        var (was, pokemon) = (source.Was, new PA8(source.Original.Data.ToArray()));
        void Set<T>(Func<PK6, T> of, Action<T> to)
        {
            if (!EqualityComparer<T>.Default.Equals(of(was), of(wanted))) to(of(wanted));
        }
        bool other = was.Species != wanted.Species;
        if (other) (pokemon.Species, pokemon.Form, pokemon.Gender) = (wanted.Species, wanted.Form, wanted.Gender);
        // How much it has of its level is only moved when the level is.
        if (other || was.CurrentLevel != wanted.CurrentLevel) pokemon.EXP = Experience.GetEXP(wanted.CurrentLevel, pokemon.PersonalInfo.EXPGrowth);
        // The one that counts for its stats and the one that it shows.
        Set(one => one.Nature, value => (pokemon.Nature, pokemon.StatAlignment) = (value, value));
        Set(one => (one.Nickname, one.IsNicknamed), value => (pokemon.Nickname, pokemon.IsNicknamed) = value);
        Set(one => one.OriginalTrainerFriendship, value => pokemon.CurrentFriendship = value);
        Abilities(pokemon, wanted);
        return pokemon;
    }

    // What both have in the same way.
    private static void Abilities(PA8 pokemon, PK6 wanted)
    {
        (pokemon.Move1, pokemon.Move2, pokemon.Move3, pokemon.Move4) = (wanted.Move1, wanted.Move2, wanted.Move3, wanted.Move4);
        (pokemon.Move1_PP, pokemon.Move2_PP, pokemon.Move3_PP, pokemon.Move4_PP) = (wanted.Move1_PP, wanted.Move2_PP, wanted.Move3_PP, wanted.Move4_PP);
        (pokemon.IV_HP, pokemon.IV_ATK, pokemon.IV_DEF, pokemon.IV_SPA, pokemon.IV_SPD, pokemon.IV_SPE) = (wanted.IV_HP, wanted.IV_ATK, wanted.IV_DEF, wanted.IV_SPA, wanted.IV_SPD, wanted.IV_SPE);
        static byte Effort(int ev) => (byte)Math.Min(10, ev / ArceusStory.EffortStep);
        (pokemon.GV_HP, pokemon.GV_ATK, pokemon.GV_DEF, pokemon.GV_SPA, pokemon.GV_SPD, pokemon.GV_SPE) =
            (Effort(wanted.EV_HP), Effort(wanted.EV_ATK), Effort(wanted.EV_DEF), Effort(wanted.EV_SPA), Effort(wanted.EV_SPD), Effort(wanted.EV_SPE));
        (pokemon.Status_Condition, pokemon.Stat_Level, pokemon.Stat_HPMax, pokemon.Stat_HPCurrent) = (wanted.Status_Condition, wanted.Stat_Level, wanted.Stat_HPMax, wanted.Stat_HPCurrent);
        (pokemon.Stat_ATK, pokemon.Stat_DEF, pokemon.Stat_SPA, pokemon.Stat_SPD, pokemon.Stat_SPE) = (wanted.Stat_ATK, wanted.Stat_DEF, wanted.Stat_SPA, wanted.Stat_SPD, wanted.Stat_SPE);
    }

    // Somebody that the wheel or the cards give.
    private static PA8 Newcomer(PK6 wanted)
    {
        var random = new Random((int)wanted.EncryptionConstant);
        byte Size() => (byte)(random.Next(0x81) + random.Next(0x80));
        var pokemon = new PA8
        {
            EncryptionConstant = wanted.EncryptionConstant, PID = wanted.PID, TID16 = wanted.TID16, SID16 = wanted.SID16, Species = wanted.Species, Form = wanted.Form, Gender = wanted.Gender,
            Nature = wanted.Nature, StatAlignment = wanted.Nature, Version = GameVersion.PLA, Language = wanted.Language, Ball = (byte)Ball.LAPoke, FatefulEncounter = false,
            OriginalTrainerName = wanted.OriginalTrainerName, OriginalTrainerGender = wanted.OriginalTrainerGender, OriginalTrainerFriendship = wanted.OriginalTrainerFriendship,
            MetLocation = Village, MetLevel = wanted.CurrentLevel, MetDate = DateOnly.FromDateTime(DateTime.Today),
            HeightScalar = Size(), WeightScalar = Size(), Nickname = wanted.Nickname, IsNicknamed = wanted.IsNicknamed,
        };
        pokemon.Scale = pokemon.HeightScalar;
        pokemon.EXP = Experience.GetEXP(wanted.CurrentLevel, pokemon.PersonalInfo.EXPGrowth);
        pokemon.Ability = pokemon.PersonalInfo.Ability1;
        pokemon.AbilityNumber = 1;
        Abilities(pokemon, wanted);
        pokemon.ResetHeight();
        pokemon.ResetWeight();
        return pokemon;
    }

    // Stats with the formula of this game, which has nothing to do with that of the others. Bases: HP, Attack, Defense, Special Attack, Special Defense and Speed.
    internal static void SetStats(PK6 pokemon, int[] bases, int level, bool healed)
    {
        int hurt = healed ? 0 : pokemon.Stat_HPMax - pokemon.Stat_HPCurrent;
        bool fainted = !healed && pokemon.Stat_HPCurrent == 0 && pokemon.Stat_HPMax > 0;
        int Part(int index, int iv, int ev) => PA8.GetGanbaruStat(bases[index], iv, (byte)Math.Min(10, ev / ArceusStory.EffortStep), (byte)level);
        ushort Stat(int index, int order, int iv, int ev) => (ushort)(PA8.GetStat(bases[index], (byte)level, pokemon.Nature, order) + Part(index, iv, ev));
        int health = PA8.GetStatHp(bases[0], (byte)level) + Part(0, pokemon.IV_HP, pokemon.EV_HP);
        (pokemon.Stat_Level, pokemon.Stat_HPMax, pokemon.Stat_HPCurrent) = ((byte)level, health, fainted ? 0 : Math.Clamp(health - hurt, 1, health));
        pokemon.Stat_ATK = Stat(1, 0, pokemon.IV_ATK, pokemon.EV_ATK);
        pokemon.Stat_DEF = Stat(2, 1, pokemon.IV_DEF, pokemon.EV_DEF);
        pokemon.Stat_SPA = Stat(3, 3, pokemon.IV_SPA, pokemon.EV_SPA);
        pokemon.Stat_SPD = Stat(4, 4, pokemon.IV_SPD, pokemon.EV_SPD);
        pokemon.Stat_SPE = Stat(5, 2, pokemon.IV_SPE, pokemon.EV_SPE);
    }
}
