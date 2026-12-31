using System.Security.Cryptography;

namespace LauncherDIY.Core;

// HMs in the field without teaching them, in the Game Boy, Color and Advance games. The routines are in the MO folder.
internal static partial class PokemonFieldHms
{
    // Before is null where the game has free space.
    private sealed record Change(int Offset, string? Before, string After);

    // The SHA-256 of the game when it is one of those that have the change, or null.
    internal static string? FindGame(Platform platform, string path)
    {
        if (platform.Id is not ("gb" or "gbc" or "gba") || !File.Exists(path) ||
            new FileInfo(path).Length is not (0x100000 or 0x200000 or 0x1000000))
            return null;

        using var source = File.OpenRead(path);
        var game = Convert.ToHexString(SHA256.HashData(source));
        return Games.ContainsKey(game) ? game : null;
    }

    internal static void Apply(string path, string game)
    {
        var rom = File.ReadAllBytes(path);
        var advance = rom.Length == 0x1000000;
        foreach (var change in Games[game])
        {
            var after = Convert.FromHexString(change.After);
            if (change.Offset + after.Length > rom.Length)
                throw new InvalidDataException("La variante no coincide con el juego seleccionado.");
            var place = rom.AsSpan(change.Offset, after.Length);
            if (change.Before is null ? place.ContainsAnyExcept((byte)(advance ? 0xFF : 0))
                    : !place.SequenceEqual(Convert.FromHexString(change.Before)))
                throw new InvalidDataException("Otra modificación ocupa el código que necesitan las MO sin enseñarlas.");
            after.CopyTo(place);
        }

        if (advance)
            File.WriteAllBytes(path, rom);
        else
            PokemonGen1Patches.WriteGbRom(path, rom);
    }
}
