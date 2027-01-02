using PKHeX.Core;

namespace LauncherDIY.Core;

// «Editar Pokémon de las cajas»: puts other EVs in the save of a run.
public static class PokemonEvs
{
    // Evs: PS, Ataque, Defensa, At. Esp., Def. Esp. and Velocidad, as the IVs.
    public sealed record Change(PokemonBoxes.Mon Mon, IReadOnlyList<int> Evs);

    // In place of a generation, for the effort levels of Leyendas Pokémon: Arceus: from 0 to 10, as the game shows them.
    public const int Legends = 80;

    // Before the third generation they go up to 65535 and there is no limit for all of them. Later, more than 252 does nothing.
    public static int Highest(int generation) => generation == Legends ? 10 : generation >= 3 ? 252 : ushort.MaxValue;
    public static int? HighestTotal(int generation) => generation is >= 3 and not Legends ? 510 : null;
    // What makes a difference at level 100, or enough to notice it.
    public static int Step(int generation) => generation == Legends ? 1 : generation >= 3 ? 4 : 2560;

    // The levels that it was born with, for its IVs, cannot be taken away.
    public static int Least(PokemonBoxes.Mon mon, int stat, int generation) => generation == Legends ? ArceusStory.Effort(0, mon.Ivs[stat]) : 0;

    // The highest value that one can take with the others as they are. What the game already gave is never too much.
    public static int Most(PokemonBoxes.Mon mon, IReadOnlyList<int> now, int stat, int generation)
    {
        var alone = Math.Max(Highest(generation), mon.Evs[stat]);
        return HighestTotal(generation) is not { } total ? alone
            : Math.Clamp(Math.Max(total, mon.Evs.Sum()) - now.Where((_, other) => other != stat).Sum(), 0, alone);
    }

    // The game has to be closed, and copies keeps the save as it was. Stats: the base stats of a species in this game, null when they are not known.
    // Changed: the game is not the original one, so those that PKHeX knows are not to be trusted.
    public static void Write(string romPath, string saveFile, AzaharSaveCopies copies, IReadOnlyList<Change> changes, Func<int, int, int[]?>? stats, bool changed) =>
        copies.Change(before => Apply(romPath, saveFile, before, changes, stats, changed));

    private static byte[] Apply(string romPath, string saveFile, byte[] before, IReadOnlyList<Change> changes, Func<int, int, int[]?>? stats, bool changed)
    {
        if (AzaharRun.OpenAny(romPath, saveFile) is not { ChecksumsValid: true } save) throw new InvalidDataException("El guardado no se puede leer.");
        foreach (var change in changes) Put(save, change, stats, changed);
        var data = save.Write().ToArray();
        // What the emulator adds after the save, such as the clock of the cartridge.
        if (data.Length < before.Length) data = [.. data, .. before[data.Length..]];
        if (data.Length != before.Length) throw new InvalidDataException("El guardado no tiene el tamaño esperado.");
        Verify(romPath, saveFile, data, save);
        return data;
    }

    private static void Put(SaveFile save, Change change, Func<int, int, int[]?>? stats, bool changed)
    {
        var (mon, evs) = change;
        var generation = save is SAV8LA ? Legends : save.Generation;
        if (mon.Egg || mon.Box < -1 || evs.Count != 6 || Enumerable.Range(0, 6).Any(stat => evs[stat] < Least(mon, stat, generation) || evs[stat] > Most(mon, evs, stat, generation)))
            throw new InvalidDataException(generation == Legends ? $"Esos niveles de esfuerzo no valen para {mon.Name}." : $"Esos EVs no valen para {mon.Name}.");
        var team = mon.Box < 0;
        if (team ? mon.Seat >= save.PartyCount : mon.Box >= save.BoxCount || mon.Seat >= save.BoxSlotCount) throw Moved();
        var pokemon = team ? save.GetPartySlotAtIndex(mon.Seat) : save.GetBoxSlotAtIndex(mon.Box, mon.Seat);
        if (pokemon.Species != mon.Species || !pokemon.ChecksumValid || RunDiary.KeyOf(pokemon) != mon.Key || !PokemonBoxes.EvsOf(pokemon).SequenceEqual(mon.Evs)) throw Moved();

        if (pokemon is PA8 hisui)
        {
            byte Given(int stat) => (byte)(evs[stat] - Least(mon, stat, generation));
            (hisui.GV_HP, hisui.GV_ATK, hisui.GV_DEF, hisui.GV_SPA, hisui.GV_SPD, hisui.GV_SPE) = (Given(0), Given(1), Given(2), Given(3), Given(4), Given(5));
        }
        else
        {
            (pokemon.EV_HP, pokemon.EV_ATK, pokemon.EV_DEF, pokemon.EV_SPE) = (evs[0], evs[1], evs[2], evs[5]);
            pokemon.EV_SPA = evs[3];
            // Before the third generation it is the same one.
            if (generation >= 3) pokemon.EV_SPD = evs[4];
        }
        if (!team)
        {
            // In the boxes there is nothing else: the game works out the stats when it is taken out.
            pokemon.RefreshChecksum();
            save.SetBoxSlotAtIndex(pokemon, mon.Box, mon.Seat, EntityImportSettings.None);
            return;
        }
        IBaseStat known = stats?.Invoke(mon.Species, mon.Form) is { Length: 6 } read ? new Base(read[0], read[1], read[2], read[3], read[4], read[5])
            : !changed ? pokemon.PersonalInfo : throw new InvalidDataException($"No se conocen las estadísticas de {mon.Kind} en este juego. Guárdalo antes en una caja.");
        var (health, whole) = (pokemon.Stat_HPCurrent, pokemon.Stat_HPMax);
        pokemon.SetStats(pokemon.GetStats(known));
        // The same damage as it had, and who had fainted goes on so.
        pokemon.Stat_HPCurrent = health <= 0 ? 0 : Math.Clamp(health + pokemon.Stat_HPMax - whole, 1, pokemon.Stat_HPMax);
        pokemon.RefreshChecksum();
        save.SetPartySlotAtIndex(pokemon, mon.Seat, EntityImportSettings.None);
    }

    private static InvalidDataException Moved() => new("La partida ha cambiado desde que se abrió esta página. Vuelve a entrar.");

    // Read again as the app would read it, before it takes the place of the good one.
    private static void Verify(string romPath, string saveFile, byte[] data, SaveFile wanted)
    {
        var trial = saveFile + ".diy-prueba";
        try
        {
            File.WriteAllBytes(trial, data);
            if (AzaharRun.OpenAny(romPath, trial) is not { ChecksumsValid: true } found || !Everybody(found).SequenceEqual(Everybody(wanted)))
                throw new InvalidDataException("El guardado nuevo no ha salido bien.");
        }
        finally
        {
            File.Delete(trial);
        }
    }

    private static IEnumerable<string> Everybody(SaveFile save)
    {
        for (var slot = 0; slot < save.PartyCount; slot++) yield return Bytes(save.GetPartySlotAtIndex(slot), party: true);
        for (var box = 0; box < save.BoxCount; box++)
            for (var slot = 0; slot < save.BoxSlotCount; slot++) yield return Bytes(save.GetBoxSlotAtIndex(box, slot), party: false);
    }

    private static string Bytes(PKM pokemon, bool party)
    {
        var data = new byte[party ? pokemon.SIZE_PARTY : pokemon.SIZE_STORED];
        if (party) pokemon.WriteDecryptedDataParty(data);
        else pokemon.WriteDecryptedDataStored(data);
        return Convert.ToHexString(data);
    }

    private sealed record Base(int HP, int ATK, int DEF, int SPA, int SPD, int SPE) : IBaseStat
    {
        int IBaseStat.HP { get => HP; set { } }
        int IBaseStat.ATK { get => ATK; set { } }
        int IBaseStat.DEF { get => DEF; set { } }
        int IBaseStat.SPA { get => SPA; set { } }
        int IBaseStat.SPD { get => SPD; set { } }
        int IBaseStat.SPE { get => SPE; set { } }
    }
}
