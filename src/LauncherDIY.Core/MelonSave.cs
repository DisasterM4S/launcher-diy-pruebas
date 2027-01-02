using System.Text;
using PKHeX.Core;
using static System.Buffers.Binary.BinaryPrimitives;

namespace LauncherDIY.Core;

// The save of a DS game as it is in RAM, and its translation: the rules of the badges (AzaharGymRun) work with sixth generation Pokémon,
// so everyone is brought to that shape and only what the rules changed is taken back to the original record.
internal abstract class MelonSave
{
    protected const int StoredSize = 136, NameSize = 0x28;

    public required byte[] Trainer { get; init; }
    public required byte[] Party { get; init; }
    public required byte[] Bag { get; init; }
    public required byte[] Boxes { get; init; }
    public required byte[] Names { get; init; }

    // The ones that With has given another number: before and after.
    internal List<(uint Before, uint After)> Renamed { get; } = [];

    // Where each part goes in the save.
    internal abstract IEnumerable<(int Offset, byte[] Data)> Pieces { get; }

    internal bool Same(MelonSave other) => Pieces.Zip(other.Pieces).All(pair => pair.First.Data.AsSpan().SequenceEqual(pair.Second.Data));

    // --- What each game does its own way ---

    protected virtual int Stored => StoredSize;
    protected abstract int BoxCount { get; }
    // How many the player can open.
    protected virtual int Open => BoxCount;
    protected virtual bool Empty(ReadOnlySpan<byte> record) => Vacant(record);
    // As the game leaves the place of somebody who is gone.
    protected virtual void Leave(Span<byte> record)
    {
        if (record.Length == Stored) Nobody.WriteEncryptedDataStored(record);
        else Nobody.WriteEncryptedDataParty(record);
    }
    protected abstract int PartySize { get; }
    protected abstract uint Money { get; set; }
    protected abstract PKM Nobody { get; }
    protected abstract PKM? OpenRecord(ReadOnlySpan<byte> record);
    protected abstract PK6 Translate(PKM old);
    // What the rules start from, still without anything in it: which game it is, who plays and what is in the bag.
    protected abstract AzaharGymSave Rules(List<byte[]> party, byte[] boxes, byte[] layout, AzaharEvolutions? species, AzaharMoveReminder? moves, bool permadeath);
    // Another one like this, with that bag.
    protected abstract MelonSave With(byte[] bag);
    protected abstract PKM Back(PK6 wanted, Source? source);
    protected abstract void GiveMail(ushort item);
    protected abstract void NoMail(PKM pokemon);
    protected abstract string Name(int box);
    protected abstract void Rename(int box, string name);

    // --- From the game to the rules ---

    // Null: somebody is being changed right now, or it is not a game in progress.
    protected static List<PK6>? Team(ReadOnlySpan<byte> party, int size, MelonSave save)
    {
        int count = ReadInt32LittleEndian(party[4..]);
        if (count is < 1 or > 6) return null;
        var team = new List<PK6>();
        for (int slot = 0; slot < count; slot++)
        {
            if (save.OpenRecord(party.Slice(8 + slot * size, size)) is not { } pokemon) return null;
            team.Add(save.Translate(pokemon));
        }
        return team;
    }

    internal List<PK6>? Team() => Team(Party, PartySize, this);

    internal AzaharGymSave? ForRules(AzaharEvolutions? species, AzaharMoveReminder? moves, bool permadeath)
    {
        if (Team() is not { } team) return null;
        var boxes = new byte[BoxCount * AzaharDeadItems.BoxLength];
        for (int place = 0; place < BoxCount * AzaharDeadItems.Slots; place++)
        {
            var target = boxes.AsSpan(place * AzaharDeadItems.RecordSize, AzaharDeadItems.RecordSize);
            var record = Boxes.AsSpan(place * Stored, Stored);
            if (Empty(record)) AzaharGymSave.Blank.AsSpan(0, AzaharDeadItems.RecordSize).CopyTo(target);
            else if (OpenRecord(record) is { } pokemon) Translate(pokemon).WriteEncryptedDataStored(target);
            // A bad egg: it takes its place and nobody touches it.
            else target.Fill(0xFF);
        }
        var layout = new byte[AzaharGymSave.LayoutLength];
        for (int box = 0; box < BoxCount; box++)
            Encoding.Unicode.GetBytes(Name(box)).CopyTo(layout, box * AzaharGymSave.BoxNameSize);
        layout[AzaharGymSave.UnlockedOffset] = (byte)Open;
        return Rules([.. team.Select(Record)], boxes, layout, species, moves, permadeath);
    }

    // As in MyStatus6.
    protected static byte[] Player(ReadOnlySpan<byte> id, GameVersion version, byte gender, byte language, string name)
    {
        var trainer = new byte[AzaharGymSave.TrainerLength];
        id[..4].CopyTo(trainer);
        (trainer[4], trainer[5], trainer[0x2D]) = ((byte)version, gender, language);
        Encoding.Unicode.GetBytes(name).CopyTo(trainer, 0x48);
        return trainer;
    }

    // Everybody, with the name of the box; empty, the team. Null: the game is in the middle of something.
    protected List<(PKM Pokemon, string Box)>? All(Func<int, string> name)
    {
        int count = ReadInt32LittleEndian(Party.AsSpan(4));
        if (count is < 1 or > 6) return null;
        var all = new List<(PKM, string)>();
        for (int slot = 0; slot < count; slot++)
        {
            if (OpenRecord(Party.AsSpan(8 + slot * PartySize, PartySize)) is not { } member) return null;
            all.Add((member, ""));
        }
        for (int place = 0; place < BoxCount * AzaharDeadItems.Slots; place++)
            if (OpenRecord(Boxes.AsSpan(place * Stored, Stored)) is { } stored) all.Add((stored, name(place / AzaharDeadItems.Slots)));
        return all;
    }

    private static byte[] Record(PK6 pokemon)
    {
        var record = new byte[PokemonShowdownExport.PartyRecordSize];
        pokemon.WriteEncryptedDataParty(record);
        return record;
    }

    internal static bool Vacant(ReadOnlySpan<byte> record) => ReadUInt32LittleEndian(record) == 0 && ReadUInt16LittleEndian(record[6..]) == 0;

    // Null: the game has it open just now, or it is damaged.
    protected static byte[]? Decrypted(ReadOnlySpan<byte> record, int size)
    {
        if (Vacant(record) || (record[4] & 3) != 0) return null;
        var data = new byte[size];
        record.CopyTo(data);
        PokeCrypto.Decrypt45(data.AsSpan(0, record.Length));
        return data;
    }

    protected static PK6 Translate(PKM old, ushort species, int abilityNumber)
    {
        var pokemon = new PK6
        {
            // There is no other number that tells one from another.
            EncryptionConstant = old.PID, PID = old.PID, TID16 = old.TID16, SID16 = old.SID16, Species = species, Form = old.Form, Gender = old.Gender,
            EXP = old.EXP, Nature = old.Nature, Ability = old.Ability, HeldItem = old.HeldItem, IsEgg = old.IsEgg, IsNicknamed = old.IsNicknamed,
            Language = old.Language, Version = old.Version, Ball = old.Ball, MetLevel = old.MetLevel, OriginalTrainerFriendship = old.CurrentFriendship,
            Move1 = old.Move1, Move2 = old.Move2, Move3 = old.Move3, Move4 = old.Move4, Move1_PP = old.Move1_PP, Move2_PP = old.Move2_PP, Move3_PP = old.Move3_PP, Move4_PP = old.Move4_PP,
            Move1_PPUps = old.Move1_PPUps, Move2_PPUps = old.Move2_PPUps, Move3_PPUps = old.Move3_PPUps, Move4_PPUps = old.Move4_PPUps,
            IV_HP = old.IV_HP, IV_ATK = old.IV_ATK, IV_DEF = old.IV_DEF, IV_SPA = old.IV_SPA, IV_SPD = old.IV_SPD, IV_SPE = old.IV_SPE,
            EV_HP = old.EV_HP, EV_ATK = old.EV_ATK, EV_DEF = old.EV_DEF, EV_SPA = old.EV_SPA, EV_SPD = old.EV_SPD, EV_SPE = old.EV_SPE,
            Status_Condition = old.Status_Condition, Stat_Level = old.Stat_Level, Stat_HPMax = old.Stat_HPMax, Stat_HPCurrent = old.Stat_HPCurrent,
            Stat_ATK = old.Stat_ATK, Stat_DEF = old.Stat_DEF, Stat_SPA = old.Stat_SPA, Stat_SPD = old.Stat_SPD, Stat_SPE = old.Stat_SPE,
            Nickname = old.Nickname, OriginalTrainerName = old.OriginalTrainerName, OriginalTrainerGender = old.OriginalTrainerGender,
        };
        pokemon.AbilityNumber = abilityNumber;
        // Shiny is twice as likely in the sixth generation: here it would be so and in the game it is not.
        if (pokemon.IsShiny && !old.IsShiny) pokemon.SID16 ^= 0x8000;
        return pokemon;
    }

    // --- From the rules to the game ---

    protected sealed record Source(int Slot, int Place, PK6 Was, PKM Original);

    // What the save has to be so that after is true. Before: what ForRules gave from this one.
    internal MelonSave With(AzaharGymSave before, AzaharGymSave after)
    {
        var result = With([.. after.Bag]);
        result.Money = after.Money;

        var sources = new List<Source>();
        for (int slot = 0; slot < before.Party.Count; slot++) sources.Add(new(slot, -1, before.Member(slot), OpenRecord(Party.AsSpan(8 + slot * PartySize, PartySize))!));
        for (int place = 0; place < BoxCount * AzaharDeadItems.Slots; place++)
            if (OpenRecord(Boxes.AsSpan(place * Stored, Stored)) is { } stored) sources.Add(new(-1, place, new PK6(Boxed(before, place).ToArray()), stored));
        // The same one that was there, if it is still there; otherwise, wherever it was.
        Source? Of(PK6 pokemon, int slot, int place) => sources.Where(one => one.Was.EncryptionConstant == pokemon.EncryptionConstant && one.Was.Species == pokemon.Species && one.Was.EXP == pokemon.EXP)
            .OrderByDescending(one => one.Slot == slot && one.Place == place).FirstOrDefault()
            // A card may have made it another species.
            ?? sources.FirstOrDefault(one => one.Was.EncryptionConstant == pokemon.EncryptionConstant);

        for (int place = 0; place < BoxCount * AzaharDeadItems.Slots; place++)
        {
            var record = Boxed(after, place);
            if (record.SequenceEqual(Boxed(before, place))) continue;
            var target = result.Boxes.AsSpan(place * Stored, Stored);
            if (Gone(record)) result.Leave(target);
            else
            {
                var wanted = new PK6(record.ToArray());
                var pokemon = result.Known(Back(wanted, Of(wanted, -1, place)), Of(wanted, -1, place));
                // A letter does not fit in a box: the item goes back to the bag, without what was written.
                if (Mail(pokemon.HeldItem))
                {
                    result.GiveMail((ushort)pokemon.HeldItem);
                    pokemon.HeldItem = 0;
                }
                pokemon.RefreshChecksum();
                pokemon.WriteEncryptedDataStored(target);
            }
        }
        for (int slot = 0; slot < Math.Max(before.Party.Count, after.Party.Count); slot++)
        {
            var target = result.Party.AsSpan(8 + slot * PartySize, PartySize);
            if (slot >= after.Party.Count)
            {
                result.Leave(target);
                continue;
            }
            if (slot < before.Party.Count && after.Party[slot].AsSpan().SequenceEqual(before.Party[slot])) continue;
            var wanted = after.Member(slot);
            var source = Of(wanted, slot, -1);
            var pokemon = result.Known(Back(wanted, source), source);
            if (source is not { Slot: >= 0 } || Mail(source.Original.HeldItem) && !Mail(pokemon.HeldItem)) NoMail(pokemon);
            pokemon.RefreshChecksum();
            pokemon.WriteEncryptedDataParty(target);
        }
        WriteInt32LittleEndian(result.Party.AsSpan(4), after.Party.Count);
        for (int box = 0; box < BoxCount; box++)
        {
            int at = box * AzaharGymSave.BoxNameSize;
            if (before.Layout.AsSpan(at, AzaharGymSave.BoxNameSize).SequenceEqual(after.Layout.AsSpan(at, AzaharGymSave.BoxNameSize))) continue;
            result.Rename(box, Encoding.Unicode.GetString(after.Layout, at, AzaharGymSave.BoxNameSize).Split('\0')[0]);
        }
        return result;
    }

    private static Span<byte> Boxed(AzaharGymSave save, int place) => save.Boxes.AsSpan(place * AzaharDeadItems.RecordSize, AzaharDeadItems.RecordSize);

    private static bool Gone(ReadOnlySpan<byte> record) => record.SequenceEqual(AzaharGymSave.Blank.AsSpan(0, AzaharDeadItems.RecordSize));

    private static bool Mail(int item) => item is >= 137 and <= 148;

    // One more in a pocket, if there is room.
    protected static void GiveMail(Span<byte> pocket, ushort item)
    {
        for (int place = 0; place + 4 <= pocket.Length; place += 4)
        {
            var entry = pocket.Slice(place, 4);
            var (id, count) = (ReadUInt16LittleEndian(entry), ReadUInt16LittleEndian(entry[2..]));
            if (id != 0 && (id != item || count is 0 or >= 999)) continue;
            WriteUInt16LittleEndian(entry, item);
            WriteUInt16LittleEndian(entry[2..], (ushort)(id == 0 ? 1 : count + 1));
            return;
        }
    }

    private PKM Known(PKM now, Source? source)
    {
        if (source is not null && source.Original.PID != now.PID) Renamed.Add((source.Original.PID, now.PID));
        return now;
    }

    // What the rules changed, in the original. The species, the nature and the ability are different in each game.
    protected static void Restore(PKM pokemon, PK6 was, PK6 wanted)
    {
        void Set<T>(Func<PK6, T> of, Action<T> to)
        {
            if (!EqualityComparer<T>.Default.Equals(of(was), of(wanted))) to(of(wanted));
        }
        Set(one => one.HeldItem, value => pokemon.HeldItem = value);
        Set(one => one.EXP, value => pokemon.EXP = value);
        Set(one => (one.Move1, one.Move2, one.Move3, one.Move4), value => (pokemon.Move1, pokemon.Move2, pokemon.Move3, pokemon.Move4) = value);
        Set(one => (one.Nickname, one.IsNicknamed), value => (pokemon.Nickname, pokemon.IsNicknamed) = value);
        Set(one => one.OriginalTrainerFriendship, value => pokemon.OriginalTrainerFriendship = value);
        Set(one => (one.IV_HP, one.IV_ATK, one.IV_DEF, one.IV_SPA, one.IV_SPD, one.IV_SPE),
            value => (pokemon.IV_HP, pokemon.IV_ATK, pokemon.IV_DEF, pokemon.IV_SPA, pokemon.IV_SPD, pokemon.IV_SPE) = value);
        Set(one => (one.EV_HP, one.EV_ATK, one.EV_DEF, one.EV_SPA, one.EV_SPD, one.EV_SPE),
            value => (pokemon.EV_HP, pokemon.EV_ATK, pokemon.EV_DEF, pokemon.EV_SPA, pokemon.EV_SPD, pokemon.EV_SPE) = value);
        Set(one => (one.Move1_PPUps, one.Move2_PPUps, one.Move3_PPUps, one.Move4_PPUps), value => (pokemon.Move1_PPUps, pokemon.Move2_PPUps, pokemon.Move3_PPUps, pokemon.Move4_PPUps) = value);
        Set(one => (one.Move1_PP, one.Move2_PP, one.Move3_PP, one.Move4_PP), value => (pokemon.Move1_PP, pokemon.Move2_PP, pokemon.Move3_PP, pokemon.Move4_PP) = value);
        // Someone who comes from a box has none: they are all written. The same for whoever had none before.
        pokemon.Status_Condition = wanted.Status_Condition;
        pokemon.Stat_Level = wanted.Stat_Level;
        (pokemon.Stat_HPMax, pokemon.Stat_HPCurrent) = (wanted.Stat_HPMax, wanted.Stat_HPCurrent);
        (pokemon.Stat_ATK, pokemon.Stat_DEF, pokemon.Stat_SPA, pokemon.Stat_SPD, pokemon.Stat_SPE) =
            ((ushort)wanted.Stat_ATK, (ushort)wanted.Stat_DEF, (ushort)wanted.Stat_SPA, (ushort)wanted.Stat_SPD, (ushort)wanted.Stat_SPE);
    }

    // The nearest number that is good for this. How shiny it is stays the same, whatever the odds of the variant are.
    protected static uint Renumber(uint pid, Func<uint, bool> good)
    {
        uint shine = (pid >> 16) ^ (pid & 0xFFFF);
        for (uint more = 0; more <= 0xFFFF; more++)
        {
            uint low = (pid + more) & 0xFFFF, other = ((low ^ shine) << 16) | low;
            if (other != 0 && good(other)) return other;
        }
        return pid;
    }

    protected static int GenderOf(int ratio, uint pid) => ratio switch
    {
        PersonalInfo.RatioMagicGenderless => 2, PersonalInfo.RatioMagicFemale => 1, PersonalInfo.RatioMagicMale => 0,
        _ => (pid & 0xFF) < ratio ? 1 : 0,
    };

    // What an egg of the rules has in any game.
    protected static void Lay(PKM egg, PK6 wanted, uint pid, ushort species, GameVersion version)
    {
        (egg.PID, egg.Species, egg.TID16, egg.SID16, egg.EXP, egg.Gender) = (pid, species, wanted.TID16, wanted.SID16, wanted.EXP, wanted.Gender);
        (egg.Version, egg.Language, egg.Ball, egg.OriginalTrainerFriendship, egg.OriginalTrainerGender) = (version, wanted.Language, 4, wanted.OriginalTrainerFriendship, wanted.OriginalTrainerGender);
        (egg.Move1, egg.Move2, egg.Move3, egg.Move4) = (wanted.Move1, wanted.Move2, wanted.Move3, wanted.Move4);
        (egg.Move1_PP, egg.Move2_PP, egg.Move3_PP, egg.Move4_PP) = (wanted.Move1_PP, wanted.Move2_PP, wanted.Move3_PP, wanted.Move4_PP);
        (egg.IV_HP, egg.IV_ATK, egg.IV_DEF, egg.IV_SPA, egg.IV_SPD, egg.IV_SPE) = (wanted.IV_HP, wanted.IV_ATK, wanted.IV_DEF, wanted.IV_SPA, wanted.IV_SPD, wanted.IV_SPE);
        egg.EggMetDate = wanted.EggMetDate;
        egg.IsEgg = true;
        egg.Nickname = wanted.Nickname;
        egg.OriginalTrainerName = wanted.OriginalTrainerName;
    }

    protected static uint Number(uint seed, Func<uint, bool> good)
    {
        var random = new Random((int)seed);
        uint pid;
        do pid = (uint)random.NextInt64(1, uint.MaxValue);
        while (!good(pid));
        return pid;
    }
}
