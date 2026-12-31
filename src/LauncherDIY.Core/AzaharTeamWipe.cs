using PKHeX.Core;

namespace LauncherDIY.Core;

// Permadeath in Omega Ruby and Pokémon Y: when the whole team faints the game returns to the title without saving. The last save
// then comes back with every Pokémon alive. Instead, the save on disk is changed before the game reads it again:
// every Pokémon that died since that save goes to the Muertos box, except one of the fallen team, who survives.
public static class AzaharTeamWipe
{
    public const int DeadBox = 7; // Box 8, "Muertos", as in the game's own permadeath patch.
    private const string DeadBoxName = "Muertos";

    public sealed record Outcome(byte[] Save, string? Survivor, IReadOnlyList<string> Dead, int WithoutRoom,
        IReadOnlyList<uint> Party);

    // team: the party that fell, in order. dead: every other Pokémon known to be dead (the Muertos box in memory).
    public static Outcome Apply(byte[] data, IReadOnlyList<PK6> team, IEnumerable<PK6> dead)
    {
        SAV6 sav = data.Length == SaveUtil.SIZE_G6XY ? new SAV6XY(data) : new SAV6AO(data);
        var fallen = team.Where(pokemon => !pokemon.IsEgg && pokemon.Species is > 0 and <= 721).Select(Key).ToList();
        var deadKeys = new HashSet<(uint, uint)>(fallen);
        foreach (var pokemon in dead)
            if (pokemon.Species is > 0 and <= 721) deadKeys.Add(Key(pokemon));

        // The survivor is the first of the fallen team (in its order) that is in the saved party.
        var party = Enumerable.Range(0, sav.PartyCount).Select(slot => (PK6)sav.GetPartySlotAtIndex(slot)).ToList();
        var savedKeys = party.Select(Key).ToList();
        (uint, uint)? survivor = fallen.Cast<(uint, uint)?>().FirstOrDefault(key => savedKeys.Contains(key!.Value));
        survivor ??= savedKeys.Cast<(uint, uint)?>().FirstOrDefault(key => !deadKeys.Contains(key!.Value));
        if (survivor is null && savedKeys.Count > 0) survivor = savedKeys[0];

        if (sav.BoxesUnlocked < DeadBox + 1) sav.BoxesUnlocked = DeadBox + 1;
        ((IBoxDetailName)sav).SetBoxName(DeadBox, DeadBoxName);
        var free = new Queue<int>(Enumerable.Range(0, sav.BoxSlotCount)
            .Where(slot => sav.GetBoxSlotAtIndex(DeadBox, slot).Species == 0));
        var moved = new List<string>();
        int withoutRoom = 0;

        bool Bury(PKM pokemon)
        {
            if (!free.TryDequeue(out int slot))
            {
                withoutRoom++;
                return false;
            }
            sav.SetBoxSlotAtIndex(pokemon, DeadBox, slot, EntityImportSettings.None);
            moved.Add(Name(pokemon));
            return true;
        }

        // Party first, in order (the Muertos box fills like the game does), then removed from the end.
        var buried = new List<int>();
        for (int slot = 0; slot < party.Count; slot++)
        {
            var key = savedKeys[slot];
            if (deadKeys.Contains(key) && key != survivor && Bury(party[slot]))
                buried.Add(slot);
        }
        foreach (var slot in buried.OrderDescending())
            sav.DeletePartySlot(slot);

        for (int box = 0; box < sav.BoxCount; box++)
        {
            if (box == DeadBox) continue;
            for (int slot = 0; slot < sav.BoxSlotCount; slot++)
            {
                var pokemon = sav.GetBoxSlotAtIndex(box, slot);
                if (pokemon.Species == 0 || !deadKeys.Contains(Key(pokemon))) continue;
                if (Bury(pokemon))
                    sav.SetBoxSlotAtIndex(sav.BlankPKM, box, slot, EntityImportSettings.None);
            }
        }

        string? survivorName = survivor is { } alive && party.FirstOrDefault(p => Key(p) == alive) is { } kept
            ? Name(kept) : null;
        var remaining = Enumerable.Range(0, sav.PartyCount).Select(slot => sav.GetPartySlotAtIndex(slot).PID).ToList();
        return new Outcome(sav.Write().ToArray(), survivorName, moved, withoutRoom, remaining);
    }

    private static (uint, uint) Key(PKM pokemon) => (pokemon.PID, pokemon.EncryptionConstant);

    private static string Name(PKM pokemon) => pokemon.IsNicknamed && pokemon.Nickname.Length > 0
        ? pokemon.Nickname
        : SpeciesName.GetSpeciesName(pokemon.Species, (int)LanguageID.Spanish);

    // Writes the new save next to the old one and swaps them, so the game never reads half a file.
    // The previous save is kept in backups (the last few), in case anything has to be undone.
    public static void Replace(string saveFile, byte[] data, string backups)
    {
        Directory.CreateDirectory(backups);
        File.Copy(saveFile, Path.Combine(backups, $"main-{DateTime.Now:yyyyMMdd-HHmmss}"), overwrite: true);
        foreach (var old in new DirectoryInfo(backups).GetFiles("main-*").OrderByDescending(file => file.Name).Skip(10))
            old.Delete();
        var temporary = saveFile + ".diy-nuevo";
        File.WriteAllBytes(temporary, data);
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                File.Move(temporary, saveFile, overwrite: true);
                return;
            }
            catch (Exception error) when (attempt < 20 && error is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(50);
            }
        }
    }
}
