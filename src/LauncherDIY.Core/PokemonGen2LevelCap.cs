using System.Security.Cryptography;

namespace LauncherDIY.Core;

public static class PokemonGen2LevelCap
{
    internal sealed record Profile(int BattleGate, int BattleLimit, int AnimationLimit, int NextMon, int RareCandy,
        int DayCare1, int DayCare2, int BreedMon1, int BreedMon2, int JohtoBadges, int HallOfFame,
        int CalculateExperience, byte ExperienceHigh, int InitBag, int InitList);

    private static readonly (int Badge, byte Level)[] Johto =
        [(0, 9), (1, 16), (2, 20), (3, 25), (5, 30), (6, 31), (4, 35), (7, 40)];
    private static readonly (int Badge, byte Level)[] Kanto =
        [(4, 39), (0, 44), (2, 46), (3, 46), (1, 47), (5, 48), (6, 50), (7, 58)];

    private static readonly Profile Gold = new(
        0x3ECE1, 0x3ED7B, 0x3EFA8, 0x6EE2, 0x0EF78, 0x0E685, 0x0E6A0, 0xDC57, 0xDC90,
        0xD57C, 0xD571, 0x5550, 0xB6, 0x5C8E, 0x5D15);
    private static readonly Profile Silver = Gold with
    {
        RareCandy = Gold.RareCandy - 2, DayCare1 = Gold.DayCare1 - 2, DayCare2 = Gold.DayCare2 - 2,
    };
    private static readonly Profile Crystal = new(
        0x3EEAE, 0x3EF4F, 0x3F186, 0x70B9, 0x0EF24, 0x0E6AA, 0x0E6C5, 0xDF0C, 0xDF45,
        0xD857, 0xD84C, 0x4E47, 0xB4, 0x5C14, 0x5CA1);

    internal static Profile? FindProfile(Platform platform, string path)
    {
        if (platform.Id is not ("gb" or "gbc") || !File.Exists(path) || new FileInfo(path).Length != 0x200000)
            return null;

        using var source = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(source)) switch
        {
            "FB0016D27B1E5374E1EC9FCAD60E6628D8646103B5313CA683417F52B97E7E4E" => Gold,
            "72B190859A59623CBEF6C49D601F8DE52C1D2331B4F08A8D2ACC17274FC19A8C" => Silver,
            "D6702E353DCBE2D2C69183046C878EF13A0DAE4006E8CDFF521CCA83DD1582FE" => Crystal,
            _ => null,
        };
    }

    public static int CapForBadges(byte johto, byte kanto, bool hallOfFame)
    {
        foreach (var (badge, level) in Johto)
            if ((johto & (1 << badge)) == 0)
                return level;
        if (!hallOfFame)
            return 50;
        foreach (var (badge, level) in Kanto)
            if ((kanto & (1 << badge)) == 0)
                return level;
        return 100;
    }

    internal static void Apply(string path, Profile profile, bool levelCap, bool startingCandies, bool faster = false)
    {
        var rom = File.ReadAllBytes(path);
        if (rom.Length != 0x200000)
            throw new InvalidDataException("La variante no coincide con la edición de Game Boy Color seleccionada.");

        if (levelCap)
            ApplyLevelCap(rom, profile, faster);
        if (startingCandies)
            PokemonGen1Patches.WriteStartingCandies(rom, profile.InitBag, profile.InitList, 0x7FC0, 0x20);

        PokemonGen1Patches.WriteGbRom(path, rom);
    }

    private static void ApplyLevelCap(byte[] rom, Profile profile, bool faster)
    {
        var high = profile.ExperienceHigh;
        var initializeMath = $"AFE0{high:X2}E0{high + 1:X2}";
        var resume = Word(Banked(profile.BattleGate + 5));
        var next = Word(profile.NextMon);
        // The EXP routine already stored the party pointer on the stack before awarding stat experience.
        Replace(rom, profile.BattleGate, initializeMath, "C3D07E0000");
        Install(rom, 0x3FED0, Hex($"E5F8022A666FD5111F0019CD607FBED1E1380A2808{initializeMath}C3{resume}C1C3{next}"));

        var calculateExperience = Word(profile.CalculateExperience);
        var loadVanillaLimit = $"166421{calculateExperience}";
        Replace(rom, profile.BattleLimit, loadVanillaLimit, "CD007F0000");
        Replace(rom, profile.AnimationLimit, loadVanillaLimit, "CD007F0000");
        Install(rom, 0x3FF00, Hex($"CD607F5721{calculateExperience}C9"));

        Replace(rom, profile.RareCandy, "7EFE64", "CD007F");
        Install(rom, 0x0FF00, Hex("CD807FC5477EB8C1C9"));

        // Clamp deposited Pokémon before the Day Care displays or returns them.
        Replace(rom, profile.DayCare1, $"FA{Word(profile.BreedMon1 + 31)}", "CD207F");
        Replace(rom, profile.DayCare2, $"FA{Word(profile.BreedMon2 + 31)}", "CD307F");
        Install(rom, 0x0FF20, Hex($"FA{Word(profile.BreedMon1 + 31)}21{Word(profile.BreedMon1 + 8)}C3407F"));
        Install(rom, 0x0FF30, Hex($"FA{Word(profile.BreedMon2 + 31)}21{Word(profile.BreedMon2 + 8)}C3407F"));
        Install(rom, 0x0FF40, Hex(
            $"47CD807FB8300178BA301657C5D5E521{calculateExperience}3E14CFE1" +
            $"F0{high:X2}22F0{high + 1:X2}22F0{high + 2:X2}77D1C178C9"));

        var capCode = MakeCapCode(profile, faster);
        Install(rom, 0x3FF60, capCode);
        Install(rom, 0x0FF80, capCode);

    }

    private static byte[] MakeCapCode(Profile profile, bool faster)
    {
        var code = new List<byte> { 0xC5, 0xFA, (byte)profile.JohtoBadges, (byte)(profile.JohtoBadges >> 8), 0x47 };
        var returnBranches = new List<int>();
        byte cleared = 0;
        foreach (var (badge, _) in Johto)
        {
            EmitBadge(badge, (byte)CapForBadges(cleared, 0, false));
            cleared |= (byte)(1 << badge);
        }

        code.AddRange([0xFA, (byte)profile.HallOfFame, (byte)(profile.HallOfFame >> 8), 0xCB, 0x77, 0x3E, Level(50), 0x28, 0]);
        returnBranches.Add(code.Count - 1);
        var kanto = profile.JohtoBadges + 1;
        code.AddRange([0xFA, (byte)kanto, (byte)(kanto >> 8), 0x47]);
        cleared = 0;
        foreach (var (badge, _) in Kanto)
        {
            EmitBadge(badge, (byte)CapForBadges(255, cleared, true));
            cleared |= (byte)(1 << badge);
        }

        code.AddRange([0x3E, 100]);
        foreach (var branch in returnBranches)
            code[branch] = (byte)(code.Count - branch - 1);
        code.AddRange([0xC1, 0xC9]);
        return code.ToArray();

        byte Level(byte level) => faster ? PokemonLevelCurve.Scale(level) : level;

        void EmitBadge(int badge, byte level)
        {
            code.AddRange([0xCB, (byte)(0x40 + badge * 8), 0x3E, Level(level), 0x28, 0]);
            returnBranches.Add(code.Count - 1);
        }
    }

    private static int Banked(int offset) => 0x4000 + (offset & 0x3FFF);
    private static string Word(int address) => $"{(byte)address:X2}{(byte)(address >> 8):X2}";
    private static byte[] Hex(string bytes) => Convert.FromHexString(bytes);

    private static void Replace(byte[] rom, int offset, string expected, string replacement)
    {
        var signature = Hex(expected);
        if (!rom.AsSpan(offset, signature.Length).SequenceEqual(signature))
            throw new InvalidDataException("La variante ya modifica el código que necesita el límite de nivel.");
        Hex(replacement).CopyTo(rom, offset);
    }

    private static void Install(byte[] rom, int offset, byte[] code)
    {
        if (rom.AsSpan(offset, code.Length).ContainsAnyExcept((byte)0))
            throw new InvalidDataException("La variante ocupa el espacio que necesita el límite de nivel.");
        code.CopyTo(rom, offset);
    }
}
