using PKHeX.Core;
using static System.Buffers.Binary.BinaryPrimitives;

namespace LauncherDIY.Core;

// That of Pokémon Boundless Black 2: the one of Black 2, with more species, abilities, items and TMs than those that fit in it.
internal sealed class MelonUnovaSave : MelonSave
{
    // From the start of the save, as in the file.
    internal const int NamesOffset = 0, NamesLength = 0x3E0;
    internal const int BoxesOffset = 0x400, BoxStride = 0x1000;
    internal const int BagOffset = 0x18400;
    internal const int PartyOffset = 0x18E00, PartyLength = 8 + 6 * MemberSize;
    internal const int TrainerOffset = 0x19400, TrainerLength = 0x28;
    internal const int WalletOffset = 0x21100, WalletLength = 8;
    internal const int RecordsOffset = 0x1DA00, RecordsLength = 0x1E0;
    // Out of the save, in the memory of the game: which of its own TMs the player has, which list of them is good, and the list.
    internal const uint OwnMachines = 0x022088CC, MachinesTurn = 0x0220891C, MachinesList = 0x022144A0;
    private const int OwnMachinesLength = 13, ListStart = 0x10, ListLength = AzaharDeadItems.UnovaMachines * 4;
    private const int PocketOffset = 0x624, PocketPlaces = 109, FirstMachine = 1024, Machines = 100;
    private const int BoxTotal = 24, MemberSize = 220, BoxLength = AzaharDeadItems.Slots * StoredSize;

    // The money and the badges.
    public required byte[] Wallet { get; init; }
    // As it is in the memory of the game: whose bag it is, its turn and the TMs.
    public required byte[] List { get; init; }
    public required uint Start { get; init; }
    public required uint Turn { get; init; }
    public AzaharEvolutions? Species { get; init; }

    // The list is not in the save: its place is told as if it were.
    internal override IEnumerable<(int Offset, byte[] Data)> Pieces =>
    [
        .. Enumerable.Range(0, BoxTotal).Select(box => (BoxesOffset + box * BoxStride, Boxes.AsSpan(box * BoxLength, BoxLength).ToArray())), (NamesOffset, Names),
        (BagOffset, Bag[..AzaharDeadItems.UnovaBagLength]), ((int)(MachinesList - Start), List), (TrainerOffset, Trainer), (WalletOffset, Wallet), (PartyOffset, Party),
    ];

    // Read: the bytes of that address. Null when it could not.
    internal static MelonUnovaSave? From(Func<uint, int, byte[]?> read, uint start, AzaharEvolutions? species)
    {
        byte[]? At(int offset, int length) => read(start + (uint)offset, length);
        if (At(TrainerOffset, TrainerLength) is not { } trainer || At(WalletOffset, WalletLength) is not { } wallet || At(PartyOffset, PartyLength) is not { } party ||
            At(BagOffset, AzaharDeadItems.UnovaBagLength) is not { } bag || At(NamesOffset, NamesLength) is not { } names || At(BoxesOffset, BoxTotal * BoxStride) is not { } all ||
            read(OwnMachines, OwnMachinesLength) is not { } own || read(MachinesTurn, 4) is not { } turn || read(MachinesList, ListStart + ListLength) is not { } list) return null;
        var boxes = new byte[BoxTotal * BoxLength];
        for (int box = 0; box < BoxTotal; box++) all.AsSpan(box * BoxStride, BoxLength).CopyTo(boxes.AsSpan(box * BoxLength));
        uint now = ReadUInt32LittleEndian(turn);
        return new MelonUnovaSave
        {
            Trainer = trainer, Wallet = wallet, Party = party, Boxes = boxes, Names = names, List = list, Start = start, Turn = now, Species = species,
            Bag = [.. bag, .. Good(list, start, now) ? list[ListStart..] : Listed(bag, own)],
        };
    }

    private static bool Good(byte[] list, uint start, uint turn) => ReadUInt32LittleEndian(list) == start + BagOffset && ReadUInt32LittleEndian(list.AsSpan(4)) == turn;

    // The game makes the list when it needs it, in this same way: those of the pocket and then its own.
    private static byte[] Listed(byte[] bag, byte[] own)
    {
        var list = new byte[ListLength];
        int count = 0;
        for (int place = 0; place < PocketPlaces; place++)
        {
            var entry = bag.AsSpan(PocketOffset + place * 4, 4);
            if (ReadUInt16LittleEndian(entry) != 0) entry.CopyTo(list.AsSpan(4 * count++));
        }
        for (int machine = 0; machine < Machines && count < AzaharDeadItems.UnovaMachines; machine++)
        {
            if ((own[machine / 8] >> machine % 8 & 1) == 0) continue;
            WriteUInt16LittleEndian(list.AsSpan(4 * count), (ushort)(FirstMachine + machine));
            WriteUInt16LittleEndian(list.AsSpan(4 * count++ + 2), 1);
        }
        return list;
    }

    internal static uint Id(ReadOnlySpan<byte> trainer) => ReadUInt32LittleEndian(trainer[0x14..]);
    internal static byte Medals(ReadOnlySpan<byte> wallet) => wallet[4];

    // Times in the Hall of Fame. The records are encrypted with their own sum, byte by byte, which is behind them. Null: they are being changed.
    internal static int? HallCount(ReadOnlySpan<byte> records)
    {
        const int last = 0x1DC, count = 0x11C;
        uint key = ReadUInt32LittleEndian(records[last..]), sum = 0;
        int found = 0;
        for (int offset = 4; offset < last; offset += 2)
        {
            key = key * 0x41C64E6D + 0x6073;
            ushort value = (ushort)(ReadUInt16LittleEndian(records[offset..]) ^ (key >> 16));
            sum += (uint)(value & 0xFF) + (uint)(value >> 8);
            if (offset == count) found = value;
        }
        return (ushort)sum == ReadUInt16LittleEndian(records[last..]) ? found : null;
    }

    // --- From the game to the rules ---

    protected override int BoxCount => BoxTotal;
    protected override int PartySize => MemberSize;
    protected override uint Money { get => ReadUInt32LittleEndian(Wallet); set => WriteUInt32LittleEndian(Wallet, value); }
    protected override PKM Nobody => new PK5();
    protected override PKM? OpenRecord(ReadOnlySpan<byte> record) =>
        Decrypted(record, MemberSize) is { } data && new PK5(data) is { ChecksumValid: true } pokemon && BoundlessNumbers.National(pokemon.Species) > 0 ? pokemon : null;

    internal static List<PK6>? Team(byte[] party, AzaharEvolutions? species) =>
        new MelonUnovaSave { Trainer = [], Party = party, Bag = [], Boxes = [], Names = [], Wallet = [], List = [], Start = 0, Turn = 0, Species = species }.Team();

    protected override PK6 Translate(PKM old)
    {
        ushort species = BoundlessNumbers.National(old.Species);
        var pokemon = Translate(old, species, ((PK5)old).HiddenAbility ? 4 : Pair(species, old.Form) ? 1 << (int)(old.PID >> 16 & 1) : 1);
        pokemon.Fullness = (byte)(AbilityOf(old) >> 8);
        pokemon.RefreshChecksum();
        return pokemon;
    }

    private bool Pair(ushort species, byte form) => Species?.Abilities(species, form).Normal.Count > 1;

    // The byte of the ability does not go beyond 255: the game puts the rest where the original has nothing, with a mark.
    private static readonly byte[] AbilityMark = [0x42, 0x32, 0x41, 0x01];
    private const int AbilityPlace = 0x43;

    internal static int AbilityOf(PKM pokemon) =>
        pokemon.Data[0x15] | (pokemon.Data.Slice(AbilityPlace + 1, 4).SequenceEqual(AbilityMark) ? pokemon.Data[AbilityPlace] << 8 : 0);

    private static void SetAbility(PKM pokemon, int ability)
    {
        bool marked = AbilityOf(pokemon) > 0xFF;
        pokemon.Data[0x15] = (byte)ability;
        if (ability > 0xFF)
        {
            pokemon.Data[AbilityPlace] = (byte)(ability >> 8);
            AbilityMark.CopyTo(pokemon.Data[(AbilityPlace + 1)..]);
        }
        else if (marked) pokemon.Data.Slice(AbilityPlace, 5).Clear();
    }

    protected override AzaharGymSave Rules(List<byte[]> party, byte[] boxes, byte[] layout, AzaharEvolutions? species, AzaharMoveReminder? moves, bool permadeath) => new()
    {
        Kalos = false, Boundless = true, Party = party, Boxes = boxes, Layout = layout, Bag = [.. Bag], Money = Money, Permadeath = permadeath, Species = species, Moves = moves,
        Trainer = Player(Trainer.AsSpan(0x14), GameVersion.B2, Trainer[0x21], Trainer[0x1E], StringConverter5.GetString(Trainer.AsSpan(4, 16))),
    };

    protected override string Name(int box) => StringConverter5.GetString(Names.AsSpan(4 + box * NameSize, NameSize)) is var name && name.Length > 8 ? name[..8] : name;

    // --- From the rules to the game ---

    protected override MelonSave With(byte[] bag)
    {
        var list = List.ToArray();
        // Changed: from now on, the list is the good one. The game takes it to the bag when it saves.
        if (!bag.AsSpan(AzaharDeadItems.UnovaBagLength).SequenceEqual(Bag.AsSpan(AzaharDeadItems.UnovaBagLength)))
        {
            WriteUInt32LittleEndian(list, Start + BagOffset);
            WriteUInt32LittleEndian(list.AsSpan(4), Turn);
            bag.AsSpan(AzaharDeadItems.UnovaBagLength).CopyTo(list.AsSpan(ListStart));
        }
        return new MelonUnovaSave
        {
            Trainer = [.. Trainer], Wallet = [.. Wallet], Party = [.. Party], Bag = bag, Boxes = [.. Boxes], Names = [.. Names], List = list, Start = Start, Turn = Turn, Species = Species,
        };
    }

    protected override void Rename(int box, string name) =>
        StringConverter5.SetString(Names.AsSpan(4 + box * NameSize, 18), name, 8, (int)LanguageID.English, StringConverterOption.ClearFF);

    protected override void GiveMail(ushort item) => GiveMail(Bag.AsSpan(0, 310 * 4), item);

    // As the game leaves it when there is none.
    private static readonly byte[] BlankMail =
        Convert.FromHexString("00000000000217FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF000000000000FFFFFFFF0000FFFFFFFFFFFF0000FFFFFFFFFFFF0000FFFFFFFF0000000000000000");

    protected override void NoMail(PKM pokemon) => BlankMail.CopyTo(pokemon.Data[0x9C..]);

    protected override PKM Back(PK6 wanted, Source? source)
    {
        if (source is null) return Hatchling(wanted);
        var (was, pokemon) = (source.Was, new PK5(source.Original.Data.ToArray()));
        Restore(pokemon, was, wanted);
        if (was.Nature != wanted.Nature) pokemon.Nature = wanted.Nature;
        if (BoundlessNumbers.AbilityOf(was) != BoundlessNumbers.AbilityOf(wanted)) SetAbility(pokemon, BoundlessNumbers.AbilityOf(wanted));
        bool other = was.Species != wanted.Species;
        if (other) (pokemon.Species, pokemon.Form, pokemon.Gender) = (BoundlessNumbers.Own(wanted.Species), wanted.Form, wanted.Gender);
        else if (was.AbilityNumber == wanted.AbilityNumber) return pokemon;
        pokemon.HiddenAbility = wanted.AbilityNumber == 4;
        bool two = !pokemon.HiddenAbility && Pair(wanted.Species, wanted.Form);
        if (!two && !other) return pokemon;
        // Which of the two it is comes from its number, like the gender.
        var (old, ratio) = (pokemon.PID, BoundlessNumbers.Gender(wanted.Species));
        uint second = wanted.AbilityNumber == 2 ? 1u : 0u;
        int gender = other ? wanted.Gender : GenderOf(ratio, old);
        bool Good(uint pid) => (!two || (pid >> 16 & 1) == second) && GenderOf(ratio, pid) == gender;
        if (!Good(old)) pokemon.PID = Renumber(old, Good);
        return pokemon;
    }

    // The gender and the ability come from its number.
    private PK5 Hatchling(PK6 wanted)
    {
        var (ratio, two) = (BoundlessNumbers.Gender(wanted.Species), Pair(wanted.Species, wanted.Form));
        uint pid = Number(wanted.EncryptionConstant, pid => GenderOf(ratio, pid) == wanted.Gender && (!two || (pid >> 16 & 1) == (wanted.AbilityNumber == 2 ? 1u : 0u)));
        var egg = new PK5 { EggLocation = Locations.Daycare5 };
        Lay(egg, wanted, pid, BoundlessNumbers.Own(wanted.Species), GameVersion.B2);
        egg.Nature = wanted.Nature;
        egg.IsNicknamed = true;
        egg.HiddenAbility = wanted.AbilityNumber == 4;
        SetAbility(egg, BoundlessNumbers.AbilityOf(wanted));
        return egg;
    }
}
