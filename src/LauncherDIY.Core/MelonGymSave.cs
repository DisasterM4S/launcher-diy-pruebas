using PKHeX.Core;
using static System.Buffers.Binary.BinaryPrimitives;

namespace LauncherDIY.Core;

// Platinum's.
internal sealed class MelonGymSave : MelonSave
{
    // From the start of the save (SaveData.body): the same places as in the file.
    internal const int TrainerOffset = 0x68, TrainerLength = 0x28;
    internal const int PartyOffset = 0x98, PartyLength = 8 + 6 * MemberSize;
    internal const int BagOffset = 0x630;
    internal const int BoxesOffset = 0xCF30, BoxesLength = BoxTotal * AzaharDeadItems.Slots * StoredSize;
    internal const int NamesOffset = 0x1EE10, NamesLength = BoxTotal * NameSize;
    internal const int RecordsOffset = 0x61B0, RecordsLength = 444;
    private const int BoxTotal = 18, MemberSize = 236;
    // In the trainer's block.
    private const int IdOffset = 0x10, MoneyOffset = 0x14, GenderOffset = 0x18, LanguageOffset = 0x19, MedalsOffset = 0x1A, PlayedOffset = 0x22;
    // In the bag: twelve places for the mail.
    private const int MailPocket = 0x4EC, MailPlaces = 12;

    internal override IEnumerable<(int Offset, byte[] Data)> Pieces => [(BoxesOffset, Boxes), (NamesOffset, Names), (BagOffset, Bag), (TrainerOffset, Trainer), (PartyOffset, Party)];

    // Read: the bytes from that place of the save. Null when it could not.
    internal static MelonGymSave? From(Func<int, int, byte[]?> read) =>
        read(TrainerOffset, TrainerLength) is { } trainer && read(PartyOffset, PartyLength) is { } party && read(BagOffset, AzaharDeadItems.PlatinumBagLength) is { } bag &&
        read(BoxesOffset, BoxesLength) is { } boxes && read(NamesOffset, NamesLength) is { } names
            ? new MelonGymSave { Trainer = trainer, Party = party, Bag = bag, Boxes = boxes, Names = names } : null;

    internal static uint Id(ReadOnlySpan<byte> trainer) => ReadUInt32LittleEndian(trainer[IdOffset..]);
    internal static byte Medals(ReadOnlySpan<byte> trainer) => trainer[MedalsOffset];
    internal static int Played(ReadOnlySpan<byte> trainer) =>
        (ReadUInt16LittleEndian(trainer[PlayedOffset..]) * 60 + trainer[PlayedOffset + 2]) * 60 + trainer[PlayedOffset + 3];

    // Times in the Hall of Fame. The records are encrypted with a key that is at their end; the first one is not.
    internal static int HallCount(ReadOnlySpan<byte> records)
    {
        const int first = 4, entry = 71 * 4 + 2 * 2;
        uint key = ReadUInt32LittleEndian(records[(RecordsLength - 4)..]);
        for (int offset = first; ; offset += 2)
        {
            key = key * 0x41C64E6D + 0x6073;
            if (offset == entry) return ReadUInt16LittleEndian(records[offset..]) ^ (ushort)(key >> 16);
        }
    }

    // --- From the game to the rules ---

    protected override int BoxCount => BoxTotal;
    protected override int PartySize => MemberSize;
    protected override uint Money { get => ReadUInt32LittleEndian(Trainer.AsSpan(MoneyOffset)); set => WriteUInt32LittleEndian(Trainer.AsSpan(MoneyOffset), value); }
    protected override PKM Nobody => new PK4();
    protected override PKM? OpenRecord(ReadOnlySpan<byte> record) => Open(record);
    protected override PK6 Translate(PKM old) => ToSixth((PK4)old);

    internal static List<PK6>? Team(byte[] party) => new MelonGymSave { Trainer = [], Party = party, Bag = [], Boxes = [], Names = [] }.Team();

    protected override AzaharGymSave Rules(List<byte[]> party, byte[] boxes, byte[] layout, AzaharEvolutions? species, AzaharMoveReminder? moves, bool permadeath) => new()
    {
        Kalos = false, Platinum = true, Party = party, Boxes = boxes, Layout = layout, Bag = [.. Bag], Money = Money, Permadeath = permadeath, Species = species, Moves = moves,
        Trainer = Player(Trainer.AsSpan(IdOffset), GameVersion.Pt, Trainer[GenderOffset], Trainer[LanguageOffset], StringConverter4.GetString(Trainer.AsSpan(0, 16))),
    };

    internal List<(PKM Pokemon, string Box)>? Everybody() => All(box => BoxName(Name(box), box));

    // Those that nobody has renamed are «BOX 1»… in the game.
    internal static string BoxName(string name, int box) => name.Trim() is { Length: > 0 } own && own != $"BOX {box + 1}" ? own : $"Caja {box + 1}";

    // For the pages that work with the sixth generation.
    internal static AzaharShowdownSession.Collection Collect(IReadOnlyList<(PKM Pokemon, string Box)> all, byte badges, IReadOnlySet<int>? spent) => new(
        all.Where(one => !one.Pokemon.IsEgg && one.Box != RunDiary.DeadBoxName).Select(one => new AzaharShowdownSession.StoredPokemon(one.Box.Length == 0 ? "Equipo" : one.Box, ToSixth((PK4)one.Pokemon))).ToList(), badges)
        {
            Dead = all.Where(one => one.Box == RunDiary.DeadBoxName).Select(one => ToSixth((PK4)one.Pokemon)).ToList(), Originals = all.Select(one => one.Pokemon).ToList(), Spent = spent,
        };

    protected override string Name(int box) => StringConverter4.GetString(Names.AsSpan(box * NameSize, NameSize)) is var name && name.Length > 8 ? name[..8] : name;

    internal static new PK4? Open(ReadOnlySpan<byte> record) =>
        Decrypted(record, MemberSize) is { } data && new PK4(data) is { ChecksumValid: true, Species: > 0 and <= 493 } pokemon ? pokemon : null;

    internal static PK6 ToSixth(PK4 old)
    {
        var pokemon = Translate(old, old.Species, Pair(old.Species, old.Form) ? 1 << (int)(old.PID & 1) : 1);
        pokemon.RefreshChecksum();
        return pokemon;
    }

    private static bool Pair(ushort species, byte form) => PersonalTable.Pt.GetFormEntry(species, form) is { Ability2: > 0 } info && info.Ability2 != info.Ability1;

    // --- From the rules to the game ---

    internal new MelonGymSave With(AzaharGymSave before, AzaharGymSave after) => (MelonGymSave)base.With(before, after);

    protected override MelonSave With(byte[] bag) => new MelonGymSave { Trainer = [.. Trainer], Party = [.. Party], Bag = bag, Boxes = [.. Boxes], Names = [.. Names] };

    protected override void Rename(int box, string name) =>
        StringConverter4.SetString(Names.AsSpan(box * NameSize, NameSize), name, 8, (int)LanguageID.English, StringConverterOption.ClearFF);

    protected override void GiveMail(ushort item) => GiveMail(Bag.AsSpan(MailPocket, MailPlaces * 4), item);

    // As Mail_Reset leaves it, without a ball capsule.
    protected override void NoMail(PKM pokemon)
    {
        var tail = pokemon.Data[0x9C..MemberSize];
        tail.Clear();
        (tail[5], tail[6], tail[7]) = ((byte)LanguageID.English, (byte)GameVersion.Pt, 0xFF);
        tail.Slice(8, 16).Fill(0xFF); // Name of who wrote it.
        tail.Slice(24, 6).Fill(0xFF); // Drawings.
        for (int sentence = 0; sentence < 3; sentence++)
        {
            var words = tail.Slice(32 + sentence * 8, 8);
            words.Fill(0xFF);
            words[2..4].Clear();
        }
        pokemon.Data[0x8D] = 0;
    }

    // The original with what the rules changed. Without one, it is new: an egg from the wheel or the cards.
    protected override PKM Back(PK6 wanted, Source? source)
    {
        if (source is null) return Hatchling(wanted);
        var (was, pokemon) = (source.Was, new PK4(source.Original.Data.ToArray()));
        Restore(pokemon, was, wanted);
        bool other = was.Species != wanted.Species;
        if (other) (pokemon.Species, pokemon.Form, pokemon.Gender) = (wanted.Species, wanted.Form, wanted.Gender);
        if (was.Ability != wanted.Ability) pokemon.Ability = wanted.Ability;
        bool two = Pair(pokemon.Species, pokemon.Form);
        // Both are in the same number.
        if (other || was.Nature != wanted.Nature || two && was.AbilityNumber != wanted.AbilityNumber)
        {
            var (old, ratio) = (pokemon.PID, PersonalTable.Pt[pokemon.Species].Gender);
            uint slot = two ? wanted.AbilityNumber == 2 ? 1u : 0u : old & 1;
            pokemon.PID = Renumber(old, pid => pid % 25 == (uint)wanted.Nature && (pid & 1) == slot && GenderOf(ratio, pid) == (other ? wanted.Gender : GenderOf(ratio, old)));
        }
        return pokemon;
    }

    // The nature, the gender and the ability come from its number.
    private static PK4 Hatchling(PK6 wanted)
    {
        bool two = Pair(wanted.Species, wanted.Form);
        int ratio = PersonalTable.Pt[wanted.Species].Gender;
        uint pid = Number(wanted.EncryptionConstant, pid => pid % 25 == (uint)wanted.Nature && GenderOf(ratio, pid) == wanted.Gender && (!two || (pid & 1) == (wanted.AbilityNumber == 2 ? 1u : 0u)));
        var egg = new PK4 { Ability = wanted.Ability, EggLocation = Locations.Daycare4 };
        Lay(egg, wanted, pid, wanted.Species, GameVersion.Pt);
        egg.IsNicknamed = false;
        return egg;
    }
}
