using System.Text;
using System.Text.RegularExpressions;

namespace LauncherDIY.Arceus;

// What the people of the village and the settlements say when nothing is going on, in Spanish only. The phrases are those of the other games.
internal static partial class Neighbours
{
    // Who says it, at the end of the line, and what moves the text up after the second one.
    private const string Speaker = "\u0010\u0002\u0114", Scroll = "\u0010\u0001\uBE00";
    private const int Width = 46, MostLines = 4;
    private static readonly string[] Files = ["z_area00", "z_area01", "z_area02", "z_area03", "z_area04", "z_area05", "z_area06"];

    public static void Talk(OpenGame game, long seed)
    {
        var dice = new Dice(seed, "vecinos");
        var decks = Phrases().Select(side => dice.Shuffle(side)).ToList();
        var next = new int[decks.Count];
        foreach (var file in Files)
        {
            var path = $"bin/message/Spanish/script/{file}.dat";
            var data = game.Bytes(path);
            var lines = GameText.Read(data);
            for (int line = 0; line < lines.Count; line++)
            {
                if (!IsIdle(lines[line])) continue;
                int side = dice.Below(decks.Count);
                lines[line] = decks[side][next[side]++ % decks[side].Count] + lines[line][^4..];
            }
            game.Put(path, GameText.Write(data, lines));
        }
    }

    // A question that is answered, a sign, a cry or what helps to go on stays as it is.
    private static bool IsIdle(string line) => line.Length >= 45 && line.LastIndexOf(Speaker, StringComparison.Ordinal) == line.Length - 4 && !Useful().IsMatch(line);

    private static List<List<string>> Phrases()
    {
        using var stream = typeof(Neighbours).Assembly.GetManifestResourceStream("Frases.java")!;
        var text = new StreamReader(stream, Encoding.UTF8).ReadToEnd();
        return text.Split("static final String[]").Skip(1).Select(side => Quoted().Matches(side).Select(phrase => Wrap(Regex.Unescape(phrase.Groups[1].Value))).OfType<string>().ToList()).ToList();
    }

    private static string? Wrap(string phrase)
    {
        var lines = new List<string> { "" };
        foreach (var word in phrase.Split(' '))
            if (lines[^1].Length == 0) lines[^1] = word;
            else if (lines[^1].Length + 1 + word.Length <= Width) lines[^1] += " " + word;
            else lines.Add(word);
        return lines.Count <= MostLines ? string.Concat(lines.Select((line, index) => index == 0 ? line : (index > 1 ? Scroll : "") + "\n" + line)) : null;
    }

    [GeneratedRegex("^\\s*\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.Multiline)]
    private static partial Regex Quoted();

    [GeneratedRegex("Deberías|informa|¿Quieres|¿Necesitas|caja enorme|aparici|puedes\\nusar")]
    private static partial Regex Useful();
}
