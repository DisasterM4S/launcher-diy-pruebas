using System.Buffers.Binary;

namespace LauncherDIY.Core;

// Icons of the desktop and of the taskbar that open a game: what they tell the app, and their picture.
public static class GameLinks
{
    private const string Play = "--jugar";

    public static string Arguments(Guid game) => $"{Play} {game:D}";

    // The game asked for when the app was opened.
    public static Guid? Parse(IReadOnlyList<string> arguments)
    {
        for (var i = 0; i + 1 < arguments.Count; i++)
            if (arguments[i].Equals(Play, StringComparison.OrdinalIgnoreCase) && Guid.TryParse(arguments[i + 1], out var game)) return game;
        return null;
    }

    public static Guid? Parse(string arguments) => Parse(arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    // Where to leave the icon of a game: over the one it already had, and never over something else with the same name.
    // ArgumentsOf: what a link tells the program it opens, null if it cannot be read.
    public static string Place(string folder, string name, Guid game, Func<string, string?> argumentsOf)
    {
        var words = string.Concat(name.Select(letter => Path.GetInvalidFileNameChars().Contains(letter) ? ' ' : letter)).Trim(' ', '.');
        words = string.Join(' ', words.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (words.Length == 0) words = "Juego";
        if (words.Length > 100) words = words[..100].TrimEnd();
        for (var number = 1; ; number++)
        {
            var path = Path.Combine(folder, number == 1 ? $"{words}.lnk" : $"{words} ({number}).lnk");
            if (!File.Exists(path) && !Directory.Exists(path)) return path;
            if (argumentsOf(path) is { } arguments && Parse(arguments) == game) return path;
        }
    }

    // An .ico with the same picture in several sizes, each of them a PNG.
    public static byte[] Icon(IReadOnlyList<(int Size, byte[] Png)> pictures)
    {
        var head = 6 + 16 * pictures.Count;
        var all = new byte[head + pictures.Sum(picture => picture.Png.Length)];
        BinaryPrimitives.WriteUInt16LittleEndian(all.AsSpan(2), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(all.AsSpan(4), (ushort)pictures.Count);
        var at = head;
        for (var i = 0; i < pictures.Count; i++)
        {
            var (size, png) = pictures[i];
            var entry = all.AsSpan(6 + 16 * i, 16);
            // 256 is written as 0.
            entry[0] = entry[1] = (byte)size;
            BinaryPrimitives.WriteUInt16LittleEndian(entry[4..], 1);
            BinaryPrimitives.WriteUInt16LittleEndian(entry[6..], 32);
            BinaryPrimitives.WriteInt32LittleEndian(entry[8..], png.Length);
            BinaryPrimitives.WriteInt32LittleEndian(entry[12..], at);
            png.CopyTo(all, at);
            at += png.Length;
        }
        return all;
    }
}
