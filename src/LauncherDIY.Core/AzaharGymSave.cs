using System.Text;
using PKHeX.Core;
using static System.Buffers.Binary.BinaryPrimitives;

namespace LauncherDIY.Core;

// What "Equipo rotatorio" and "Ruleta de medallas" read and change of the game in memory (AzaharGymRun): the party,
// the boxes, the bag and the money, as they are in RAM. The rules change this copy and the session writes back only
// what is different, so none of them has to know about the emulator. Platinum's (MelonGymSave) is brought to this same shape.
public sealed class AzaharGymSave
{
    internal const int BoxCount = 31;
    internal const int BoxesLength = BoxCount * AzaharDeadItems.BoxLength;
    // Names of the boxes and, at UnlockedOffset, how many the player can open.
    internal const int LayoutLength = 0x440;
    internal const int UnlockedOffset = 0x43E;
    internal const int BoxNameSize = 0x22;
    // Box 8; in Platinum, box 18, the last one.
    // In Leyendas Pokémon: Arceus, box 8 too: the last one of those that are always open.
    internal int DeadBox => Platinum ? 17 : 7;
    // Trainer block (MyStatus6): numbers, version, gender, place, language and name.
    internal const int TrainerLength = 0x170;
    private uint MaximumMoney => Platinum ? 999_999u : 9_999_999u;
    private int BoxTotal => Boxes.Length / AzaharDeadItems.BoxLength;
    public int LastSpecies => Platinum ? 493 : Boundless ? BoundlessNumbers.LastSpecies : Hisui ? 905 : 721;
    public int LastAbility => Platinum ? 123 : Boundless ? 298 : 191;
    private AzaharDeadItems.Bag Kind => Hisui ? AzaharDeadItems.Bag.Hisui : Boundless ? AzaharDeadItems.Bag.Unova : Platinum ? AzaharDeadItems.Bag.Platinum : Kalos ? AzaharDeadItems.Bag.Kalos : AzaharDeadItems.Bag.Hoenn;

    public required bool Kalos { get; init; }
    public bool Platinum { get; init; }
    // Boundless Black 2: its species have here their national number; the abilities, the items and the moves, the one of the game.
    public bool Boundless { get; init; }
    // Leyendas Pokémon: Arceus: without abilities, held items or eggs, and not every species is in it.
    public bool Hisui { get; init; }
    // 260 bytes each: the stored record and the party stats, encrypted.
    public required List<byte[]> Party { get; init; }
    public required byte[] Boxes { get; init; }
    public required byte[] Layout { get; init; }
    public required byte[] Bag { get; init; }
    public required byte[] Trainer { get; init; }
    public uint Money { get; set; }
    // The variant has "Muerte permanente": box 8 is Muertos and the game itself does not let anyone out of it.
    public bool Permadeath { get; init; }

    // The variant's own numbers: base stats and abilities, and the PP and level-up moves.
    public AzaharEvolutions? Species { get; init; }
    public AzaharMoveReminder? Moves { get; init; }

    public sealed record Place(int Box, int Slot);
    public sealed record Stored(Place Place, PK6 Pokemon);

    public AzaharGymSave Copy() => new()
    {
        Kalos = Kalos, Platinum = Platinum, Boundless = Boundless, Hisui = Hisui, Party = [.. Party.Select(record => record.ToArray())], Boxes = [.. Boxes], Layout = [.. Layout], Bag = [.. Bag],
        Trainer = Trainer, Money = Money, Permadeath = Permadeath, Species = Species, Moves = Moves,
    };

    public bool Same(AzaharGymSave other) => Money == other.Money && Boxes.AsSpan().SequenceEqual(other.Boxes) && Layout.AsSpan().SequenceEqual(other.Layout) &&
        Bag.AsSpan().SequenceEqual(other.Bag) && Party.Count == other.Party.Count && Party.Zip(other.Party).All(pair => pair.First.AsSpan().SequenceEqual(pair.Second));

    // The pieces of this size that are different.
    internal static List<(int Offset, int Length)> Changes(byte[] before, byte[] after, int size)
    {
        var result = new List<(int, int)>();
        for (int offset = 0; offset < before.Length; offset += size)
        {
            int length = Math.Min(size, before.Length - offset);
            if (!before.AsSpan(offset, length).SequenceEqual(after.AsSpan(offset, length))) result.Add((offset, length));
        }
        return result;
    }

    // Place in the party of the first one that can fight.
    internal int FirstFighter => Math.Max(0, Enumerable.Range(0, Party.Count).Select(Member).ToList().FindIndex(member => !member.IsEgg && member.Stat_HPCurrent > 0));

    public PK6 Member(int slot) => new(Party[slot].ToArray());
    public IEnumerable<PK6> Members => Enumerable.Range(0, Party.Count).Select(Member);

    public string BoxName(int box)
    {
        var name = Encoding.Unicode.GetString(Layout, box * BoxNameSize, BoxNameSize).Split('\0')[0].Trim();
        return name.Length == 0 ? $"Caja {box + 1}" : name;
    }

    public bool HasDeadBox => BoxName(DeadBox) == "Muertos";
    private int Unlocked => Math.Clamp((int)Layout[UnlockedOffset], 1, BoxTotal);

    private Span<byte> Record(Place place) =>
        Boxes.AsSpan(place.Box * AzaharDeadItems.BoxLength + place.Slot * AzaharDeadItems.RecordSize, AzaharDeadItems.RecordSize);

    private static bool Empty(ReadOnlySpan<byte> record) => ReadUInt32LittleEndian(record) == 0 && ReadUInt16LittleEndian(record[8..]) == 0;

    // Everyone in a box, Muertos apart.
    public IEnumerable<Stored> Boxed() => Enumerable.Range(0, BoxTotal).Where(box => box != DeadBox || !HasDeadBox).SelectMany(InBox);

    public IEnumerable<Stored> Dead() => HasDeadBox ? InBox(DeadBox) : [];

    private IEnumerable<Stored> InBox(int box)
    {
        for (int slot = 0; slot < AzaharDeadItems.Slots; slot++)
        {
            var place = new Place(box, slot);
            if (Empty(Record(place))) continue;
            var pokemon = new PK6(Record(place).ToArray());
            if (pokemon.ChecksumValid && pokemon.Species is > 0 && pokemon.Species <= LastSpecies) yield return new Stored(place, pokemon);
        }
    }

    // The first gap the player can reach. Null when every box is full.
    public Place? Room() => Gaps().FirstOrDefault();

    // All of them, in order.
    public IEnumerable<Place> Gaps() => Gaps(Enumerable.Range(0, Unlocked).Where(box => box != DeadBox || !HasDeadBox && !Permadeath));

    private IEnumerable<Place> Gaps(IEnumerable<int> boxes) => boxes.SelectMany(box => Enumerable.Range(0, AzaharDeadItems.Slots).Select(slot => new Place(box, slot)))
        .Where(place => Empty(Record(place)));

    // Where someone who dies goes: Muertos if the run has it, or that box when it is free to become it. Otherwise, any gap.
    public Place? Grave()
    {
        if (HasDeadBox || Permadeath || InBox(DeadBox).FirstOrDefault() is null) return Gaps([DeadBox]).FirstOrDefault();
        return Room();
    }

    // Whether this many can die at once.
    public bool Graves(int count) => (HasDeadBox || Permadeath || InBox(DeadBox).FirstOrDefault() is null ? Gaps([DeadBox]) : Gaps()).Take(count).Count() == count;

    public void Bury(int slot)
    {
        Bury(Member(slot));
        Party.RemoveAt(slot);
    }

    // The same for someone in a box.
    public void Bury(Stored stored)
    {
        Bury(stored.Pokemon);
        Clear(stored.Place);
    }

    private void Bury(PK6 pokemon)
    {
        var place = Grave() ?? throw new InvalidOperationException("No queda sitio en las cajas.");
        if (place.Box == DeadBox && !HasDeadBox)
        {
            Layout.AsSpan(DeadBox * BoxNameSize, BoxNameSize).Clear();
            AzaharDeadItems.BoxName.CopyTo(Layout, DeadBox * BoxNameSize);
            Layout[UnlockedOffset] = (byte)Math.Max(Layout[UnlockedOffset], (byte)(DeadBox + 1));
        }
        // What it was holding stays with the player.
        if (pokemon.HeldItem != 0 && Give((ushort)pokemon.HeldItem)) pokemon.HeldItem = 0;
        Store(pokemon, place);
    }

    // From the team to a box, healed as in the PC.
    public void Shelve(int slot, Place place)
    {
        var leaving = Party[slot].ToArray();
        AzaharVials.Heal(leaving, BasePp);
        Store(new PK6(leaving), place);
        Party.RemoveAt(slot);
    }

    public void Store(PK6 pokemon, Place place)
    {
        pokemon.RefreshChecksum();
        pokemon.WriteEncryptedDataStored(Record(place));
    }

    public void Clear(Place place) => Blank.AsSpan(0, AzaharDeadItems.RecordSize).CopyTo(Record(place));

    // As the game leaves an empty place: zeros, encrypted.
    internal static readonly byte[] Blank = Encrypted(new PK6());

    private static byte[] Encrypted(PK6 pokemon)
    {
        var record = new byte[PokemonShowdownExport.PartyRecordSize];
        pokemon.WriteEncryptedDataParty(record);
        return record;
    }

    public void SetMember(int slot, PK6 pokemon)
    {
        pokemon.RefreshChecksum();
        Party[slot] = Encrypted(pokemon);
    }

    // The one in the box takes the place of the one in the party, who goes to the gap it leaves. Both are healed, as in the PC.
    public void Swap(int slot, Place place)
    {
        var entering = new PK6(Record(place).ToArray());
        var leaving = Party[slot].ToArray();
        AzaharVials.Heal(leaving, BasePp);
        Store(new PK6(leaving), place);
        entering.Status_Condition = 0;
        SetStats(entering, healed: true);
        var record = Encrypted(entering);
        AzaharVials.Heal(record, BasePp);
        Party[slot] = record;
    }

    // Its abilities go beyond 255, and the byte of the ability is not enough: the rest is in one that nothing else uses.
    public int AbilityOf(PK6 pokemon) => Boundless ? BoundlessNumbers.AbilityOf(pokemon) : pokemon.Ability;

    public void SetAbility(PK6 pokemon, int ability)
    {
        pokemon.Ability = ability & 0xFF;
        if (Boundless) pokemon.Fullness = (byte)(ability >> 8);
    }

    // How fast it levels up is that of the game being played.
    public int Level(PK6 pokemon) => Boundless ? Experience.GetLevel(pokemon.EXP, BoundlessNumbers.Growth(pokemon.Species)) : pokemon.CurrentLevel;

    // Whether the game has this species. Boundless says it on its own.
    public bool Plays(int species) => !Hisui || PersonalTable.LA.IsSpeciesInGame((ushort)species);

    // The first of its forms that is in the game: in Hisui, some species only have their own.
    private byte FormOf(int species) => !Hisui ? (byte)0 : (byte)Math.Max(0, Enumerable.Range(0, 3).ToList().FindIndex(form => PersonalTable.LA.IsPresentInGame((ushort)species, (byte)form)));

    public string ItemName(ushort item) => Hisui ? HisuiSave.ItemName(item) : Boundless ? BoundlessNumbers.ItemName(item) : AzaharDeadItems.Name(item);

    public string AbilityName(int ability) => Boundless ? BoundlessNumbers.AbilityName(ability)
        : GameInfo.GetStrings("es").Ability is var names && ability < names.Count ? names[ability] : $"habilidad {ability}";

    // The first one of its line.
    public int Family(int species) => Boundless && Species is not null ? Species.First(species).Species : Hisui ? EvolutionTree.Evolves8a.GetBaseSpeciesForm((ushort)species, FormOf(species)).Species : EvolutionTree.Evolves6.GetBaseSpeciesForm((ushort)species, 0).Species;

    private int? BasePp(int move) => Moves?.Find(move)?.PP;

    public int FullPp(PK6 pokemon, int move) => BasePp(move) is int pp and > 0 ? pp : pokemon.GetMovePP((ushort)move, 0);

    private int[] Bases(PK6 pokemon) => Species?.BaseStats(pokemon.Species, pokemon.Form) ?? Original(pokemon.Species, pokemon.Form);

    // The base stats it will have when it has finished evolving. With several ends, all of them count the same.
    private double[] Grown(PK6 pokemon)
    {
        var ends = Species?.Ends(pokemon.Species, pokemon.Form, pokemon.Gender) ?? Ends(pokemon.Species, pokemon.Form);
        var all = ends.Select(end => Species?.BaseStats(end.Species, end.Form) ?? Original((ushort)end.Species, (byte)end.Form)).ToList();
        return [.. Enumerable.Range(0, 6).Select(stat => all.Average(bases => bases[stat]))];
    }

    // The original game's, when those of the variant are not known.
    private List<(int Species, int Form)> Ends(int species, int form)
    {
        var tree = Hisui ? EvolutionTree.Evolves8a : EvolutionTree.Evolves6;
        var next = tree.Forward.GetEvolutions((ushort)species, (byte)form).Where(one => one.Species <= LastSpecies).ToList();
        var ends = next.Where(one => !tree.Forward.GetEvolutions(one.Species, one.Form).Any(more => more.Species <= LastSpecies))
            .Select(one => ((int)one.Species, (int)one.Form)).Distinct().ToList();
        return ends.Count > 0 ? ends : [(species, form)];
    }

    // Whether Attack suits it better than Special Attack, once evolved: a Deino is a future Hydreigon, whatever its own
    // stats and the moves of its first levels say. Only when both stats are close do the moves it knows today decide.
    public bool Physical(PK6 pokemon)
    {
        var bases = Grown(pokemon);
        // Huge Power and Pure Power.
        if (AbilityOf(pokemon) is 37 or 74) bases[1] *= 2;
        if (Math.Max(bases[1], bases[3]) >= 1.15 * Math.Min(bases[1], bases[3])) return bases[1] > bases[3];
        var known = new[] { pokemon.Move1, pokemon.Move2, pokemon.Move3, pokemon.Move4 }.Select(move => Moves?.Find(move)).ToList();
        int physical = known.Sum(move => move is { Physical: true } ? move.Power : 0), special = known.Sum(move => move is { Special: true } ? move.Power : 0);
        return bases[1] * (100 + physical) >= bases[3] * (100 + special);
    }

    // The one that suits how it attacks: the fast ones, faster; the rest, stronger.
    public Nature BestNature(PK6 pokemon) => (Physical(pokemon), Grown(pokemon)[5] >= 80) switch
    {
        (true, true) => Nature.Jolly, (true, false) => Nature.Adamant, (false, true) => Nature.Timid, _ => Nature.Modest,
    };

    // The one that takes from its best attack to give to the other.
    public Nature WorstNature(PK6 pokemon) => Physical(pokemon) ? Nature.Modest : Nature.Adamant;

    // Those that raise only one thing, and never at the cost of the attack it uses.
    public Nature SwiftNature(PK6 pokemon) => Physical(pokemon) ? Nature.Jolly : Nature.Timid;
    public Nature StrongNature(PK6 pokemon) => Physical(pokemon) ? Nature.Adamant : Nature.Modest;
    public Nature WallNature(PK6 pokemon) => Physical(pokemon) ? Nature.Impish : Nature.Calm;

    // The one that lowers its Defense to raise the attack it does not use.
    public Nature FragileNature(PK6 pokemon) => Physical(pokemon) ? Nature.Mild : Nature.Lonely;

    // The one that lowers its Speed to raise the attack it does not use.
    public Nature SlowNature(PK6 pokemon) => Physical(pokemon) ? Nature.Quiet : Nature.Brave;

    // The abilities its species can have in this variant, with the place of each one (1, 2 or 4, the hidden one).
    public IReadOnlyList<(int Ability, int Number)> Natural(PK6 pokemon)
    {
        if (Hisui) return [];
        var (normal, hidden) = Species?.Abilities(pokemon.Species, pokemon.Form) ?? ([], 0);
        if (normal.Count == 0)
        {
            if (Platinum)
            {
                var old = PersonalTable.Pt.GetFormEntry(pokemon.Species, pokemon.Form);
                return [.. new[] { old.Ability1, old.Ability2 }.Where(ability => ability > 0).Distinct().Select((ability, index) => (ability, 1 << index))];
            }
            var info = PersonalTable.AO.GetFormEntry(pokemon.Species, pokemon.Form);
            normal = [.. new[] { info.Ability1, info.Ability2 }.Where(ability => ability > 0).Distinct()];
            hidden = normal.Contains(info.AbilityH) ? 0 : info.AbilityH;
        }
        return [.. normal.Select((ability, index) => (ability, 1 << index)), .. hidden > 0 ? new[] { (hidden, 4) } : []];
    }

    // Whether it can still evolve: the game then gives it the ability that its new species has in the same place.
    public bool Evolves(PK6 pokemon) => Species?.Next(pokemon.Species, pokemon.Form).Count > 0;

    // Three PP Ups on each move it knows, with the PP full.
    public void RaisePp(PK6 pokemon)
    {
        int Most(int move) => move == 0 ? 0 : FullPp(pokemon, move) is var pp && pp > 1 ? pp * 8 / 5 : pp;
        int Ups(int move) => move == 0 ? 0 : 3;
        (pokemon.Move1_PPUps, pokemon.Move2_PPUps, pokemon.Move3_PPUps, pokemon.Move4_PPUps) = (Ups(pokemon.Move1), Ups(pokemon.Move2), Ups(pokemon.Move3), Ups(pokemon.Move4));
        (pokemon.Move1_PP, pokemon.Move2_PP, pokemon.Move3_PP, pokemon.Move4_PP) = (Most(pokemon.Move1), Most(pokemon.Move2), Most(pokemon.Move3), Most(pokemon.Move4));
    }

    // The opposite: no PP Ups left on any.
    public void LowerPp(PK6 pokemon)
    {
        int Left(int move, int pp) => move == 0 ? 0 : Math.Min(pp, FullPp(pokemon, move));
        (pokemon.Move1_PPUps, pokemon.Move2_PPUps, pokemon.Move3_PPUps, pokemon.Move4_PPUps) = (0, 0, 0, 0);
        (pokemon.Move1_PP, pokemon.Move2_PP, pokemon.Move3_PP, pokemon.Move4_PP) = (Left(pokemon.Move1, pokemon.Move1_PP), Left(pokemon.Move2, pokemon.Move2_PP), Left(pokemon.Move3, pokemon.Move3_PP), Left(pokemon.Move4, pokemon.Move4_PP));
    }

    // Another species in its place, at the same level and with what that one has learnt by then. The rest is still its own: genes, EVs, nature, item and luck.
    public void Transform(PK6 pokemon, int species, Random random)
    {
        int level = Level(pokemon);
        (pokemon.Species, pokemon.Form, pokemon.Gender) = ((ushort)species, FormOf(species), GenderOf(species, random));
        SetLevel(pokemon, level);
        var natural = Natural(pokemon).Where(one => one.Number != 4).ToList();
        if (natural.Count > 0)
        {
            var (ability, which) = natural[random.Next(natural.Count)];
            SetAbility(pokemon, ability);
            pokemon.AbilityNumber = which;
        }
        Learn(pokemon, level);
        var name = NameOf(species, pokemon.Language);
        // Longer names came with later games.
        pokemon.Nickname = !Platinum && !Boundless || name.Length <= 10 ? name : name[..10];
        pokemon.IsNicknamed = false;
        SetStats(pokemon);
    }

    private string NameOf(int species, int language) => SpeciesName.GetSpeciesNameGeneration((ushort)species, language, (byte)(Platinum ? 4 : Boundless ? 5 : Hisui ? 8 : 6));

    internal void SetLevel(PK6 pokemon, int level)
    {
        if (Boundless) pokemon.EXP = Experience.GetEXP((byte)level, BoundlessNumbers.Growth(pokemon.Species));
        else pokemon.CurrentLevel = (byte)level;
    }

    private byte GenderOf(int species, Random random) => (Boundless ? BoundlessNumbers.Gender(species) : Hisui ? PersonalTable.LA.GetFormEntry((ushort)species, FormOf(species)).Gender : PersonalTable.AO[species].Gender) switch
    {
        PersonalInfo.RatioMagicGenderless => 2, PersonalInfo.RatioMagicFemale => 1, PersonalInfo.RatioMagicMale => 0,
        var ratio => (byte)(random.Next(252) < ratio ? 1 : 0),
    };

    // The last four moves its species learns up to this level, without PP Ups.
    private void Learn(PK6 pokemon, int level)
    {
        var known = (Moves?.Learnset(pokemon.Species, Hisui ? pokemon.Form : 0) ?? []).Where(entry => entry.Level <= level).Select(entry => entry.Move).Reverse().Distinct().Take(4).Reverse().ToList();
        if (known.Count == 0) known.Add(33); // Tackle.
        SetMoves(pokemon, known);
    }

    // These, with their PP full and without PP Ups.
    public void SetMoves(PK6 pokemon, IReadOnlyList<int> moves)
    {
        int At(int index) => index < moves.Count ? moves[index] : 0;
        int Pp(int index) => At(index) == 0 ? 0 : FullPp(pokemon, At(index));
        (pokemon.Move1, pokemon.Move2, pokemon.Move3, pokemon.Move4) = ((ushort)At(0), (ushort)At(1), (ushort)At(2), (ushort)At(3));
        (pokemon.Move1_PPUps, pokemon.Move2_PPUps, pokemon.Move3_PPUps, pokemon.Move4_PPUps) = (0, 0, 0, 0);
        (pokemon.Move1_PP, pokemon.Move2_PP, pokemon.Move3_PP, pokemon.Move4_PP) = (Pp(0), Pp(1), Pp(2), Pp(3));
    }

    // The party stats with the base ones of this variant, which may not be the original's. The damage taken stays.
    public void SetStats(PK6 pokemon, bool healed = false)
    {
        int[] bases = Bases(pokemon);
        int level = Level(pokemon);
        if (Hisui)
        {
            HisuiSave.SetStats(pokemon, bases, level, healed);
            return;
        }
        int hurt = healed ? 0 : pokemon.Stat_HPMax - pokemon.Stat_HPCurrent;
        bool fainted = !healed && pokemon.Stat_HPCurrent == 0;
        int Value(int index, int iv, int ev) => (2 * bases[index] + iv + ev / 4) * level / 100;
        // Nature: raises and lowers Attack, Defense, Speed, Sp. Atk and Sp. Def, in this order.
        int nature = (int)pokemon.Nature;
        ushort Stat(int index, int order, int iv, int ev)
        {
            int value = Value(index, iv, ev) + 5;
            if (nature / 5 != nature % 5 && nature < 25)
                value = nature / 5 == order ? value * 110 / 100 : nature % 5 == order ? value * 90 / 100 : value;
            return (ushort)value;
        }
        int health = pokemon.Species == (int)PKHeX.Core.Species.Shedinja ? 1 : Value(0, pokemon.IV_HP, pokemon.EV_HP) + level + 10;
        pokemon.Stat_Level = (byte)level;
        pokemon.Stat_HPMax = health;
        pokemon.Stat_HPCurrent = fainted ? 0 : Math.Clamp(health - hurt, 1, health);
        pokemon.Stat_ATK = Stat(1, 0, pokemon.IV_ATK, pokemon.EV_ATK);
        pokemon.Stat_DEF = Stat(2, 1, pokemon.IV_DEF, pokemon.EV_DEF);
        pokemon.Stat_SPA = Stat(3, 3, pokemon.IV_SPA, pokemon.EV_SPA);
        pokemon.Stat_SPD = Stat(4, 4, pokemon.IV_SPD, pokemon.EV_SPD);
        pokemon.Stat_SPE = Stat(5, 2, pokemon.IV_SPE, pokemon.EV_SPE);
    }

    private int[] Original(ushort species, byte form)
    {
        PersonalInfo info = Platinum ? PersonalTable.Pt.GetFormEntry(species, form) : Hisui ? PersonalTable.LA.GetFormEntry(species, form) : PersonalTable.AO.GetFormEntry(species, form);
        return [info.HP, info.ATK, info.DEF, info.SPA, info.SPD, info.SPE];
    }

    public bool Give(ushort item, int count = 1)
    {
        bool given = false;
        for (int i = 0; i < count; i++) given |= AzaharDeadItems.AddToBag(Bag, item, Kind) >= 0;
        return given;
    }

    // Only in Hisui. Those of the trunk first.
    public void Take(ushort item, int count)
    {
        foreach (var at in HisuiPlaces().Reverse().Where(at => ReadUInt16LittleEndian(Bag.AsSpan(at)) == item).ToList())
        {
            int had = ReadUInt16LittleEndian(Bag.AsSpan(at + 2)), less = Math.Min(had, count);
            count -= less;
            if (had == less) Bag.AsSpan(at, 4).Clear();
            else WriteUInt16LittleEndian(Bag.AsSpan(at + 2), (ushort)(had - less));
        }
    }

    // To what the player carries, not to the trunk. False: there is no place left.
    public bool Carry(ushort item, int count)
    {
        var places = HisuiPlaces().Take(AzaharDeadItems.HisuiCarried).ToList();
        int Of(int at) => ReadUInt16LittleEndian(Bag.AsSpan(at));
        int place = places.FindIndex(at => Of(at) == item);
        // Nobody knows here how many places they have bought: up to the last one in use, and those of the beginning.
        if (place < 0) place = places.FindIndex(at => Of(at) == 0 || Of(at + 2) == 0) is >= 0 and var free && (free < FirstPlaces || places.FindLastIndex(at => Of(at) != 0) > free) ? free : -1;
        if (place < 0) return false;
        int had = Of(places[place]) == item ? Of(places[place] + 2) : 0;
        WriteUInt16LittleEndian(Bag.AsSpan(places[place]), item);
        WriteUInt16LittleEndian(Bag.AsSpan(places[place] + 2), (ushort)(had + count));
        return true;
    }

    private const int FirstPlaces = 20;
    private IEnumerable<int> HisuiPlaces() => Enumerable.Range(0, Bag.Length / 4).Select(place => place * 4);

    public void Heal(int slot) => AzaharVials.Heal(Party[slot], BasePp);

    public void Take(IEnumerable<ushort> items) => AzaharDeadItems.TakeFromBag(Bag, items.ToHashSet(), Kind);

    public int Has(ushort item) => AzaharDeadItems.CountInBag(Bag, item, Kind);

    public bool RoomFor(ushort item) => AzaharDeadItems.AddToBag([.. Bag], item, Kind) >= 0;

    public void Pay(long money) => Money = (uint)Math.Clamp(Money + money, 0, MaximumMoney);
    public bool Rich => Money >= MaximumMoney;

    // An egg of the player, as if it came from the Day Care: random nature and IVs, three of them perfect. It hatches soon and
    // at this level, knowing what its species has learnt by then.
    public PK6 Egg(int species, int level, Random random)
    {
        byte language = Trainer[0x2D] is >= 1 and <= 8 and var own ? own : (byte)LanguageID.English;
        var egg = new PK6
        {
            Species = (ushort)species, EncryptionConstant = (uint)random.NextInt64(1, uint.MaxValue), PID = (uint)random.NextInt64(1, uint.MaxValue),
            TID16 = ReadUInt16LittleEndian(Trainer), SID16 = ReadUInt16LittleEndian(Trainer.AsSpan(2)), Version = (GameVersion)Trainer[4],
            OriginalTrainerGender = (byte)(Trainer[5] & 1), Region = Trainer[0x26], Country = Trainer[0x27], ConsoleRegion = Trainer[0x2C],
            Language = language, OriginalTrainerName = Encoding.Unicode.GetString(Trainer, 0x48, 0x18).Split('\0')[0],
            Nature = (Nature)random.Next(25), Ball = 4, EggLocation = 60002, IsEgg = true,
            EggMetDate = DateOnly.FromDateTime(DateTime.Today),
        };
        egg.Form = FormOf(species);
        SetLevel(egg, level);
        egg.Gender = GenderOf(species, random);
        var perfect = Enumerable.Range(0, 6).OrderBy(_ => random.Next()).Take(3).ToHashSet();
        int Iv(int index) => perfect.Contains(index) ? 31 : random.Next(32);
        (egg.IV_HP, egg.IV_ATK, egg.IV_DEF, egg.IV_SPA, egg.IV_SPD, egg.IV_SPE) = (Iv(0), Iv(1), Iv(2), Iv(3), Iv(4), Iv(5));
        var (normal, _) = Species?.Abilities(species, 0) ?? ([], 0);
        int which = normal.Count > 1 ? random.Next(2) : 0;
        egg.AbilityNumber = 1 << which;
        if (!Hisui) SetAbility(egg, normal.Count > 0 ? normal[which] : Platinum ? Natural(egg)[0].Ability : PersonalTable.AO[species].GetAbilityAtIndex(which));
        Learn(egg, level);
        // There are no eggs in Hisui: it comes already born.
        if (Hisui)
        {
            (egg.IsEgg, egg.EggLocation, egg.EggMetDate, egg.Ball, egg.MetLevel) = (false, 0, null, (byte)Ball.LAPoke, (byte)level);
            (egg.Nickname, egg.IsNicknamed, egg.OriginalTrainerFriendship) = (NameOf(species, language), false, 70);
            SetStats(egg, healed: true);
            return egg;
        }
        egg.Nickname = SpeciesName.GetEggName(language, (byte)(Platinum ? 4 : Boundless ? 5 : 6));
        egg.IsNicknamed = true;
        egg.OriginalTrainerFriendship = 1; // Cycles left to hatch.
        return egg;
    }
}
