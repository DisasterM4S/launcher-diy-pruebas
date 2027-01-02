using System.Numerics;
using PKHeX.Core;

namespace LauncherDIY.Core;

// What the card of a game shows of its last in-game save: the team, the badges and the time played.
public sealed record PokemonProgress(IReadOnlyList<PokemonProgress.Member> Team, int BadgeFlags, int BadgeSlots, double Seconds, int Deaths)
{
    // Its badges are the milestones of Leyendas Pokémon: Arceus.
    public bool Story { get; init; }
    public string BadgesOfAll => $"{Badges} de {BadgeSlots} {ArceusStory.Marks(BadgeSlots, Story)}";

    public sealed record Member(int Species, string Name, int Level, string? Icon = null, string? Key = null)
    {
        // Icon: the picture of the game itself, when it has species of its own. Level 0: it is not known.
        // Key: how the game calls the species, in those that do not number them (Species 0).
        public string Words => Level > 0 ? $"Nv. {Level}" : "";
        public string Label => Level > 0 ? $"{Name}, nivel {Level}" : Name;
    }

    private const int LargestSave = 0x200000;

    public int Badges => BitOperations.PopCount((uint)BadgeFlags);

    // mGBA and melonDS write the save next to the game, with its name.
    public static string SaveBeside(string romPath) => Path.ChangeExtension(romPath, ".sav");

    // Null when there is no save, it is blank or it cannot be understood.
    public static PokemonProgress? Read(string saveFile, string? game) => Open(saveFile, game) is { } save ? Of(save) : null;

    public static SaveFile? Open(string saveFile, string? game)
    {
        try
        {
            var info = new FileInfo(saveFile);
            if (!info.Exists || info.Length is < 0x8000 or > LargestSave) return null;
            byte[] data;
            // The emulator may be writing it at this moment.
            using (var stream = new FileStream(saveFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                data = new byte[stream.Length];
                stream.ReadExactly(data);
            }
            // mGBA adds the clock of the cartridge after the save itself.
            var plain = 1 << BitOperations.Log2((uint)data.Length);
            if (data.Length - plain is > 0 and <= 64) data = data[..plain];
            if (data.All(value => value is 0 or 0xFF)) return null;
            // The game is known, so its save needs no guessing where its layout does not depend on the language.
            return game switch
            {
                "Emerald" => new SAV3E(data), "Ruby" or "Sapphire" => new SAV3RS(data), "FireRed" or "LeafGreen" => new SAV3FRLG(data),
                "Sun" or "Moon" when data.Length == SaveUtil.SIZE_G7SM => new SAV7SM(data),
                "UltraSun" or "UltraMoon" when data.Length == SaveUtil.SIZE_G7USUM => new SAV7USUM(data),
                _ => SaveUtil.TryGetSaveFile(data, out var found) ? found : null,
            };
        }
        // A damaged save can fail anywhere inside the reader, and the card only does without it.
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return null;
        }
    }

    // Reading the parts of a damaged save can fail as well.
    public static PokemonProgress? Of(SaveFile save)
    {
        try
        {
            return Describe(save);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return null;
        }
    }

    // One bit per badge, and how many badges the game has: sixteen in Johto, none in Alola.
    public static (int Flags, int Slots) BadgesOf(SaveFile save) => save switch
    {
        SAV1 first => (first.Badges & 0xFF, 8),
        SAV2 second => (second.Badges & 0xFFFF, 16),
        SAV3E emerald => (emerald.Badges & 0xFF, 8),
        SAV3RS ruby => (ruby.Badges & 0xFF, 8),
        SAV3FRLG fire => (fire.Badges & 0xFF, 8),
        SAV4HGSS heart => (heart.Badges16 & 0xFFFF, 16),
        SAV4DP diamond => (diamond.Badges, 8),
        SAV4Pt platinum => (platinum.Badges, 8),
        SAV5 fifth => (fifth.Misc.Badges & 0xFF, 8),
        SAV6AO oras => (oras.Misc.Badges & 0xFF, 8),
        SAV6XY kalos => (kalos.Misc.Badges & 0xFF, 8),
        SAV8LA hisui => (ArceusStory.Flags(hisui), ArceusStory.Names.Count),
        _ => (0, 0),
    };

    private static PokemonProgress? Describe(SaveFile save)
    {
        var team = save.PartyData.Where(member => member is { Species: > 0, IsEgg: false }).Select(member =>
        {
            var species = SpeciesName.GetSpeciesName(member.Species, (int)LanguageID.Spanish);
            return new Member(member.Species, string.IsNullOrWhiteSpace(member.Nickname) ? species : member.Nickname, member.CurrentLevel);
        }).ToList();
        if (team.Count == 0) return null;
        var (flags, slots) = BadgesOf(save);
        return new(team, flags, slots, save.PlayedHours * 3600.0 + save.PlayedMinutes * 60 + save.PlayedSeconds, 0) { Story = save is SAV8LA };
    }

    public static PokemonProgress? Of(AzaharRun run) => run.IsEmpty ? null
        : new(run.Team.Where(member => !member.Egg).Select(member => new Member(member.Species, member.Name, member.Level)).ToList(),
            run.BadgeFlags, run.BadgeSlots, run.Seconds, run.Deaths.Count) { Story = run.Story };
}
