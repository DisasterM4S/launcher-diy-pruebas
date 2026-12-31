using System.Security.Cryptography;

namespace LauncherDIY.Core;

public static class PokemonGen1Patches
{
    internal sealed record Profile(byte[] GymLevels, int Badges, int BattleGate, int BattleLimit, int NextMon,
        int RareCandy, int DayCare, int DayCareLevel, int CalculateExperience, int InitBag, int InitEmptyList);

    private static readonly Profile RedBlue = new([14, 21, 24, 29, 43, 43, 47, 50],
        0xD356, 0x552A1, 0x5530B, 0x5436, 0x0DE88, 0x562F8, 0xDA62, 0x4F6A, 0xF874, 0x78A0);
    private static readonly Profile Yellow = new([12, 21, 28, 32, 50, 50, 54, 55],
        0xD355, 0x552B0, 0x5531A, 0x5445, 0x0DC88, 0x56300, 0xDA61, 0x4DC0, 0xF704, 0x7730);

    internal static Profile? FindProfile(Platform platform, string path)
    {
        if (platform.Id is not ("gb" or "gbc") || !File.Exists(path) || new FileInfo(path).Length != 0x100000)
            return null;

        using var source = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(source)) switch
        {
            "5CA7BA01642A3B27B0CC0B5349B52792795B62D3ED977E98A09390659AF96B7B" or
            "2A951313C2640E8C2CB21F25D1DB019AE6245D9C7121F754FA61AFD7BEE6452D" => RedBlue,
            "8CBAA499397E4F1A679C992EA9382A2DD7942AB398B48C19829C2D9529DE47BF" => Yellow,
            _ => null,
        };
    }

    public static int CapForBadges(byte badges, bool yellow = false) =>
        CapForBadges(badges, yellow ? Yellow : RedBlue);

    private static byte CapForBadges(byte badges, Profile profile)
    {
        for (var gym = 0; gym < profile.GymLevels.Length; gym++)
        {
            if ((badges & (1 << gym)) == 0)
                return profile.GymLevels[gym];
        }

        return 100;
    }

    internal static void Apply(string path, Profile profile, bool levelCap, bool startingCandies, bool faster = false)
    {
        var rom = File.ReadAllBytes(path);
        if (rom.Length != 0x100000)
            throw new InvalidDataException("El archivo generado no admite las modificaciones de Game Boy.");

        if (levelCap)
            ApplyLevelCap(rom, faster ? profile with { GymLevels = PokemonLevelCurve.Scale(profile.GymLevels) } : profile);
        if (startingCandies)
            WriteStartingCandies(rom, profile.InitBag, profile.InitEmptyList, 0x0FFC0, 0x28);

        WriteGbRom(path, rom);
    }

    internal static void WriteGbRom(string path, byte[] rom)
    {
        rom[0x14E] = 0;
        rom[0x14F] = 0;
        var checksum = rom.Sum(value => (int)value);
        rom[0x14E] = (byte)(checksum >> 8);
        rom[0x14F] = (byte)checksum;
        File.WriteAllBytes(path, rom);
    }

    private static void ApplyLevelCap(byte[] rom, Profile profile)
    {
        // Bank 0x15: skip ordinary EXP at/above the cap, preserving stat EXP already earned.
        Replace(rom, profile.BattleGate, "AFE096E097", "C3407F0000");
        var next = Word(profile.NextMon);
        var battleContinue = Word(BankedAddress(profile.BattleGate + 5));
        Install(rom, 0x57F40, Convert.FromHexString(
            $"E5D521070019CD807FBED1E1DA{next}CA{next}AFE096E097C3{battleContinue}"));
        // Clamp the EXP of a Pokémon crossing the cap using the game's own growth curve.
        var calculateExperience = Word(profile.CalculateExperience);
        Replace(rom, profile.BattleLimit, $"166421{calculateExperience}", "CD657F0000");
        Install(rom, 0x57F65, Convert.FromHexString($"CD807F5721{calculateExperience}C9"));

        // Bank 03: compare the current level with the cap before consuming a Rare Candy.
        Replace(rom, profile.RareCandy, "7EFE6428DD", "CD407F30DD");
        Install(rom, 0x0FF40, Convert.FromHexString("CD807FC5477EB8C1C9"));

        // Day Care clamps at inspection or withdrawal. Keep the deposit level if already above the cap.
        Replace(rom, profile.DayCare, "7AFE6438181664", "C3C07F00000000");
        Replace(rom, profile.DayCare + 27, "1664", "D100");
        var dayCareContinue = Word(BankedAddress(profile.DayCare + 7));
        var dayCareNoChange = Word(BankedAddress(profile.DayCare + 29));
        Install(rom, 0x57FC0, Convert.FromHexString(
            $"CD807F4F7AB9DA{dayCareNoChange}FA{Word(profile.DayCareLevel)}B930017957D5C3{dayCareContinue}"));

        // push bc; ld a,[badges]; ld b,a
        var capCode = new List<byte> { 0xC5, 0xFA, (byte)profile.Badges, (byte)(profile.Badges >> 8), 0x47 };
        for (var gym = 0; gym < profile.GymLevels.Length; gym++)
        {
            var skip = (byte)((profile.GymLevels.Length - gym - 1) * 6 + 2);
            var previousBadges = (byte)((1 << gym) - 1);
            capCode.AddRange([0x3E, CapForBadges(previousBadges, profile), 0xCB, 0x38, 0x30, skip]);
        }
        capCode.AddRange([0x3E, 100, 0xC1, 0xC9]); // ld a,100; pop bc; ret
        Install(rom, 0x57F80, capCode.ToArray());
        Install(rom, 0x0FF80, capCode.ToArray());
    }

    internal static void WriteStartingCandies(byte[] rom, int call, int initList, int routine, byte item)
    {
        Replace(rom, call, $"CD{Word(initList)}", $"CD{Word(BankedAddress(routine))}");
        Install(rom, routine,
        [
            0xC5, 0x3E, 11, 0x22, 0x06, 10, // push bc; set the bag count and number of full stacks
            0x3E, item, 0x22, 0x3E, 99, 0x22, 0x05, 0x20, 0xF7, // write ten Rare Candy stacks of 99
            0x3E, item, 0x22, 0x3E, 9, 0x22, 0x36, 0xFF, 0xC1, 0xC9, // final stack of 9 and list terminator
        ]);
    }

    private static int BankedAddress(int offset) => 0x4000 + (offset & 0x3FFF);

    private static string Word(int address) => $"{(byte)address:X2}{(byte)(address >> 8):X2}";

    private static void Replace(byte[] rom, int offset, string expected, string replacement)
    {
        var original = Convert.FromHexString(expected);
        if (!rom.AsSpan(offset, original.Length).SequenceEqual(original))
            throw new InvalidDataException("Otra modificación ocupa el código necesario para la regla elegida.");

        Convert.FromHexString(replacement).CopyTo(rom, offset);
    }

    private static void Install(byte[] rom, int offset, byte[] code)
    {
        if (rom.AsSpan(offset, code.Length).ContainsAnyExcept((byte)0))
            throw new InvalidDataException("Otra modificación ocupa el espacio necesario para la regla elegida.");

        code.CopyTo(rom, offset);
    }
}
