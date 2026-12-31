using System.Buffers.Binary;
using System.Security.Cryptography;

namespace LauncherDIY.Core;

internal static class PokemonGen3LevelCap
{
    private const int Cartridge = 0x08000000;
    private const int CodeOffset = 0xF00000;
    private const uint ThumbCode = Cartridge + CodeOffset;

    internal sealed record Hook(int Offset, string Signature);
    internal sealed record Profile(Hook Candy, Hook LevelUp, Hook BattleAward, Hook BattleContinue, int GetMonData,
        int SetMonData, int Species, int Growth, uint SaveBlock, bool Indirect, uint BadgeOffset, uint BadgeShift,
        byte[] Levels, Hook BagInitialization, uint BagOffset, uint CandyStacks);

    private static readonly Profile Ruby = new(
        new(0x3E5F0, "38210022FEF7B4FA642824D0"), new(0x40300, "70B581B0061C0B21"),
        new(0x202AE, "38211CF056FC642817D1"), new(0x20596, "38211CF0E2FA642838D0"),
        0x3CB60, 0x3D1FC, 0x1FEC18, 0x1FDF78, 0x02025734, false, 0x1320, 7,
        [15, 18, 23, 28, 31, 33, 42, 43], new(0x52F08, "50F004FCE6F084FEB9F040FD"), 0x560, 11);
    private static readonly Profile FireRed = new(
        new(0x4182C, "38210022FEF7DAF9642824D0"), new(0x43B90, "F0B581B0041C0B21"),
        new(0x21CF4, "38211DF077FF642812D1"), new(0x21FB0, "38211DF019FE64284BD0"),
        0x3FBE8, 0x4037C, 0x254784, 0x253AE4, 0x03005008, true, 0xFE4, 0,
        [14, 21, 24, 29, 43, 43, 47, 50], new(0x54B06, "45F0E9FB96F0A5FD47F041FE"), 0x310, 1);
    private static readonly Profile Emerald = new(
        new(0x6C174, "38210022FEF7CEF9642824D0"), new(0x6DF74, "70B582B0051C0B21"),
        new(0x4A5B8, "38211FF0ADFF642812D1"), new(0x4A888, "38211FF045FE64284BD0"),
        0x6A518, 0x6ACAC, 0x3203CC, 0x31F72C, 0x03005D8C, true, 0x137C, 7,
        [15, 19, 24, 29, 31, 33, 42, 46], new(0x8454E, "52F0A1FDE6F04FFCB2F097FC"), 0x560, 11);

    private static readonly Profile Sapphire = Ruby with { Species = 0x1FEBA8, Growth = 0x1FDF08 };
    private static readonly Profile LeafGreen = FireRed with
    {
        Species = 0x254760, Growth = 0x253AC0, BagInitialization = new(0x54B06, "45F0D3FB96F091FD47F02BFE"),
    };

    // Thumb routines: Rare Candy guard (0x00), daycare level increment (0x14),
    // a shared battle/candy level comparison (0xA2), and the badge lookup (0xC0).
    // The following literal table starts with eight levels and uses native data addresses.
    private static readonly byte[] Routines = Convert.FromHexString(
        "3821002200F04DF801D2424B1847424B184700BF" +
        "F0B583B004460B21002200F04BF8C0000146C908401A800037494018C07C6521484380003549451820463821002200F039F80646" +
        "20461921002200F033F8074600F034F80290B04200D2304680002858874206D9074601972046192101AA00F023F8" +
        "029886420DD20136B0002858874208D369460E70204638216A4600F014F8012000E0002003B0F0BC02BC0847" +
        "10B500F008F8044600F009F88442204610BC08BC1847124B1847124B1847" +
        "0C480D49002902D0006800280BD00B49415A0B48C14005A208231078490803D30132013BF9D16420704700BF");

    internal static Profile? FindProfile(Platform platform, string path)
    {
        if (platform.Id != "gba" || !File.Exists(path) || new FileInfo(path).Length != 0x1000000)
            return null;

        using var source = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(source)) switch
        {
            "53D591215DE2CAB847D14FBCF8C516F0128CFA8556F1236065E0535AA5936D4E" => Ruby,
            "C36C1B899503E8823EE7EB607EEA583ADCEF7EA92FF804838B193C227F2C6657" => Sapphire,
            "A9DEC84DFE7F62AB2220BAFAEF7479DA0929D066ECE16A6885F6226DB19085AF" => Emerald,
            "3D0C79F1627022E18765766F6CB5EA067F6B5BF7DCA115552189AD65A5C3A8AC" => FireRed,
            "78D310D557CEEBC593BD393ACC52D1B19A8F023FEC40BC200E6063880D8531FC" => LeafGreen,
            _ => null,
        };
    }

    internal static bool SupportsPermadeath(Profile? profile) => ReferenceEquals(profile, Emerald);

    internal static void Apply(string path, Profile profile, bool levelCap, bool startingCandies, bool permadeath, bool faster = false)
    {
        var rom = File.ReadAllBytes(path);
        if (rom.Length != 0x1000000)
            throw new InvalidDataException("La variante no coincide con la edición de Game Boy Advance seleccionada.");

        if (levelCap)
            ApplyLevelCap(rom, faster ? profile with { Levels = PokemonLevelCurve.Scale(profile.Levels) } : profile);
        if (startingCandies)
            ApplyStartingCandies(rom, profile);
        if (permadeath)
            ApplyPermadeath(rom, profile);
        File.WriteAllBytes(path, rom);
    }

    private static void ApplyPermadeath(byte[] rom, Profile profile)
    {
        if (!SupportsPermadeath(profile))
            throw new InvalidDataException("La variante no coincide con la edición compatible con la caja Muertos.");

        const int offset = CodeOffset + 0x800;
        using var resource = typeof(PokemonGen3LevelCap).Assembly.GetManifestResourceStream("LauncherDIY.Core.EmeraldPermadeath.bin")
            ?? throw new InvalidDataException("Falta el parche de muerte permanente.");
        var payload = new byte[resource.Length];
        resource.ReadExactly(payload);
        if (rom.AsSpan(offset, payload.Length).ContainsAnyExcept((byte)0xFF))
            throw new InvalidDataException("La variante ocupa el espacio que necesita el parche de muerte permanente.");

        InstallHook(rom, new(0x32768, "30B5054800688021"), RomAddress(offset));
        InstallHook(rom, new(0x570F4, "30B50006050E0F48"), RomAddress(offset + 2));
        InstallHook(rom, new(0x3DF70, "70B5204E30680225"), RomAddress(offset + 4));
        ReplacePermadeathCode(rom, 0x6BD28, "F0B557464E464546E0B491B0", "08B4014B1847C046");
        BinaryPrimitives.WriteUInt32LittleEndian(rom.AsSpan(0x6BD30), RomAddress(offset + 6, thumb: true));
        InstallHook(rom, new(0xC7770, "70B500200AF0D0FA"), RomAddress(offset + 8));
        InstallHook(rom, new(0xCF9EC, "30B5002309480168"), RomAddress(offset + 10));
        InstallHook(rom, new(0xC78F0, "00B50548C18D0220"), RomAddress(offset + 12));
        InstallHook(rom, new(0x6B490, "F0B5474680B48046"), RomAddress(offset + 14));
        // Normal PC transfers wrap at box 13. The full-storage check uses boxes 0–12 as well.
        ReplacePermadeathCode(rom, 0x6B51C, "0E2D", "0D2D");
        ReplacePermadeathCode(rom, 0xD225C, "0D2A", "0C2A");
        payload.CopyTo(rom, offset);
    }

    private static void ReplacePermadeathCode(byte[] rom, int offset, string expected, string replacement)
    {
        var bytes = Convert.FromHexString(expected);
        if (!rom.AsSpan(offset, bytes.Length).SequenceEqual(bytes))
            throw new InvalidDataException("Otra modificación ocupa el código necesario para la caja Muertos.");
        Convert.FromHexString(replacement).CopyTo(rom, offset);
    }

    private static void ApplyLevelCap(byte[] rom, Profile profile)
    {
        using var code = new MemoryStream();
        using var writer = new BinaryWriter(code);
        writer.Write(Routines);
        writer.Write(profile.Levels);
        writer.Write(profile.SaveBlock);
        writer.Write(profile.Indirect ? 1u : 0u);
        writer.Write(profile.BadgeOffset);
        writer.Write(profile.BadgeShift);
        writer.Write(RomAddress(profile.GetMonData, thumb: true));
        writer.Write(RomAddress(profile.SetMonData, thumb: true));
        writer.Write(RomAddress(profile.Species));
        writer.Write(RomAddress(profile.Growth));
        writer.Write(RomAddress(profile.Candy.Offset + 12, thumb: true));
        writer.Write(ConditionalTarget(profile.Candy));

        InstallHook(rom, profile.Candy, ThumbCode);
        InstallHook(rom, profile.LevelUp, ThumbCode + 0x14);
        // The EXP script checks once before showing the message and again for every remaining EXP grant.
        InstallBattleGate(rom, writer, profile.BattleAward, blockedOnBranch: false);
        InstallBattleGate(rom, writer, profile.BattleContinue, blockedOnBranch: true);

        var bytes = code.ToArray();
        if (rom.AsSpan(CodeOffset, bytes.Length).ContainsAnyExcept((byte)0xFF))
            throw new InvalidDataException("La variante ocupa el espacio que necesita el límite de nivel.");
        bytes.CopyTo(rom, CodeOffset);
    }

    private static void ApplyStartingCandies(byte[] rom, Profile profile)
    {
        const int routineOffset = CodeOffset + 0x400;
        var hook = profile.BagInitialization;
        // Replay the three native calls, adding candies immediately after ClearBag.
        // XOR with the zero quantity already in each cleared slot to retain its native encoding.
        using var code = new MemoryStream();
        using var writer = new BinaryWriter(code);
        writer.Write(Convert.FromHexString("0E4B00F01AF80E48"));
        writer.Write(profile.Indirect ? (ushort)0x6800 : (ushort)0x46C0);
        writer.Write(Convert.FromHexString(
            "0E4BC01844210D4B01804288012B01D0632100E00B494A40428004304421013BF2D1" +
            "084B00F004F8084B00F001F8074B1847"));
        writer.Write(ThumbCallTarget(rom, hook.Offset));
        writer.Write(profile.SaveBlock);
        writer.Write(profile.BagOffset);
        writer.Write(profile.CandyStacks);
        writer.Write(profile.CandyStacks == 1 ? 999u : 9u);
        writer.Write(ThumbCallTarget(rom, hook.Offset + 4));
        writer.Write(ThumbCallTarget(rom, hook.Offset + 8));
        writer.Write(RomAddress(hook.Offset + 12, thumb: true));

        var bytes = code.ToArray();
        if (rom.AsSpan(routineOffset, bytes.Length).ContainsAnyExcept((byte)0xFF))
            throw new InvalidDataException("La variante ocupa el espacio que necesitan los Caramelos Raros.");
        InstallHook(rom, hook, RomAddress(routineOffset));
        bytes.CopyTo(rom, routineOffset);
    }

    private static uint ThumbCallTarget(byte[] rom, int offset)
    {
        var first = BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(offset));
        var second = BinaryPrimitives.ReadUInt16LittleEndian(rom.AsSpan(offset + 2));
        var displacement = ((first & 0x7FF) << 12) | ((second & 0x7FF) << 1);
        if ((displacement & 0x400000) != 0)
            displacement -= 0x800000;
        return RomAddress(offset + 4 + displacement, thumb: true);
    }

    private static void InstallBattleGate(byte[] rom, BinaryWriter writer, Hook hook, bool blockedOnBranch)
    {
        var start = (int)writer.BaseStream.Position;
        var jump = 0xA2 - (start + 2 + 4);
        writer.Write((ushort)0x2138); // movs r1, #MON_DATA_LEVEL
        writer.Write((ushort)(0xF000 | ((jump >> 12) & 0x7FF)));
        writer.Write((ushort)(0xF800 | ((jump >> 1) & 0x7FF)));
        foreach (var instruction in new ushort[] { 0xD201, 0x4B01, 0x4718, 0x4B01, 0x4718 })
            writer.Write(instruction); // bhs blocked; ldr/bx continue; ldr/bx blocked

        var fallThrough = RomAddress(hook.Offset + 10, thumb: true);
        var branch = ConditionalTarget(hook);
        writer.Write(blockedOnBranch ? fallThrough : branch);
        writer.Write(blockedOnBranch ? branch : fallThrough);
        InstallHook(rom, hook, ThumbCode + (uint)start);
    }

    private static uint ConditionalTarget(Hook hook)
    {
        var signature = Convert.FromHexString(hook.Signature);
        return RomAddress(hook.Offset + signature.Length + 2 + 2 * unchecked((sbyte)signature[^2]), thumb: true);
    }

    private static uint RomAddress(int offset, bool thumb = false) => (uint)(Cartridge + offset + (thumb ? 1 : 0));

    private static void InstallHook(byte[] rom, Hook hook, uint routine)
    {
        var signature = Convert.FromHexString(hook.Signature);
        var entry = rom.AsSpan(hook.Offset, signature.Length);
        if (!entry.SequenceEqual(signature))
            throw new InvalidDataException("La variante ya modifica el código que necesita la regla elegida.");

        var aligned = (hook.Offset & 3) == 0;
        BinaryPrimitives.WriteUInt16LittleEndian(entry, aligned ? (ushort)0x4B00 : (ushort)0x4B01);
        BinaryPrimitives.WriteUInt16LittleEndian(entry[2..], 0x4718); // bx r3
        if (!aligned)
            BinaryPrimitives.WriteUInt16LittleEndian(entry[4..], 0x46C0);
        BinaryPrimitives.WriteUInt32LittleEndian(entry[(aligned ? 4 : 6)..], routine | 1);
    }
}
