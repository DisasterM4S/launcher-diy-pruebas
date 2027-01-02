using System.Globalization;
using static LauncherDIY.Core.PokemonOption;

namespace LauncherDIY.Core;

// The options of Leyendas Pokémon: Arceus that are not in its files: EdenSession and the app do them while it is played. What they need is left beside the variant,
// in the same notes that the engine of Java writes for the other games.
internal static class ArceusRules
{
    public static readonly IReadOnlySet<PokemonOption> Options = new HashSet<PokemonOption>
    {
        LevelCap, Permadeath, NuzlockeAssist, NuzlockeDuplicates, RotatingTeam, GymWheel, MedalCards, WonderTrades, FastText, ShowdownExport, SaveReminder, NearbyPlaces,
    };

    // The words of the note of the badges.
    public const string Capped = "tope", Dead = "muertos", Nuzlocke = "nuzlocke", NoRepeats = "repetidos", Text = "texto", Nearby = "juntas";
    private static readonly (PokemonOption Option, string Word)[] Words =
        [(LevelCap, Capped), (Permadeath, Dead), (RotatingTeam, "rotatorio"), (GymWheel, "ruleta"), (MedalCards, "cartas"), (NuzlockeAssist, Nuzlocke), (NuzlockeDuplicates, NoRepeats), (FastText, Text), (NearbyPlaces, Nearby)];

    // Strongest: of each milestone of the story and of its end. Species: GameReport.Species of the variant.
    public static void Write(string variant, IReadOnlySet<PokemonOption> options, IReadOnlyList<int> strongest, IReadOnlyList<string> species)
    {
        File.WriteAllText(AzaharLevelCaps.SidecarPath(variant), string.Join(' ', Caps(strongest, options.Contains(LeagueRules))));
        if (Words.Where(one => options.Contains(one.Option)).Select(one => one.Word).ToList() is { Count: > 0 } words) File.WriteAllLines(AzaharGymRun.SidecarPath(variant), words);
        if (options.Contains(Vials)) File.WriteAllText(AzaharVials.SidecarPath(variant), "viales 24 2");
        if (options.Contains(WonderTrades)) File.WriteAllLines(AzaharWonderTrades.PoolPath(variant), Pool(species));
    }

    // By milestones, 0 to 8. Some fights of the story are easier than the one before: the cap never goes down.
    internal static int[] Caps(IReadOnlyList<int> strongest, bool league)
    {
        var caps = new int[9];
        for (int at = 0; at < caps.Length; at++) caps[at] = Math.Clamp(strongest[at], at == 0 ? 1 : caps[at - 1], 100);
        caps[8] = league ? Math.Min(100, caps[8] + 3) : 100;
        return caps;
    }

    // Each species with the level from which it is found, the one at which it would have evolved and how strong its line gets.
    internal static List<string> Pool(IReadOnlyList<string> lines)
    {
        static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);
        // Of several forms, the first one that is in the game.
        var forms = new Dictionary<int, int>();
        foreach (var part in lines.Where(line => line.StartsWith("T ", StringComparison.Ordinal)).Select(line => line.Split(' '))) forms.TryAdd(Number(part[1]), Number(part[2]));
        bool Ours(string species, string form) => forms.GetValueOrDefault(Number(species), -1) == Number(form);
        var total = lines.Where(line => line.StartsWith("B ", StringComparison.Ordinal)).Select(line => line.Split(' ')).Where(part => Ours(part[1], part[2])).ToDictionary(part => Number(part[1]), part => part[3..9].Sum(Number));
        var steps = lines.Where(line => line.StartsWith("E ", StringComparison.Ordinal)).Select(line => line.Split(' ')).Where(part => Ours(part[1], part[2]) && forms.ContainsKey(Number(part[3])))
            .Select(part => (From: Number(part[1]), To: Number(part[3]), Level: part[5].StartsWith("LEVEL", StringComparison.Ordinal) && Number(part[6]) is > 1 and <= 100 and var level && part[5] is not ("LEVEL_WITH_MOVE" or "LEVEL_WITH_OTHER") ? level : 0)).ToList();
        var next = steps.ToLookup(step => step.From);
        var least = new Dictionary<int, int>();
        // Those that do not evolve by level count from the 30, or from the 20 if there is another one after it.
        int Reached((int From, int To, int Level) step) => Math.Max(step.Level > 0 ? step.Level : next[step.To].Any() ? 20 : 30, least.GetValueOrDefault(step.From, 1));
        void Settle(int species, HashSet<int> seen)
        {
            foreach (var step in next[species].Where(step => seen.Add(step.To)))
            {
                least[step.To] = Math.Min(least.GetValueOrDefault(step.To, 101), Reached(step));
                Settle(step.To, seen);
            }
        }
        var reached = steps.Select(step => step.To).ToHashSet();
        foreach (var first in forms.Keys.Where(species => !reached.Contains(species))) Settle(first, [first]);
        int Best(int species, HashSet<int> seen) => next[species].Where(step => seen.Add(step.To)).Select(step => Best(step.To, seen)).Append(total.GetValueOrDefault(species)).Max();
        return [.. forms.Keys.Order().Where(species => !AzaharWonderTrades.Legendary.Contains(species)).Select(species => string.Create(CultureInfo.InvariantCulture,
            $"{species} {least.GetValueOrDefault(species, 1)} {next[species].Select(step => (int?)Reached(step)).Min() ?? 101} {Best(species, [species])}"))];
    }

    public static bool Has(string romPath, string word)
    {
        var path = AzaharGymRun.SidecarPath(romPath);
        return File.Exists(path) && File.ReadLines(path).Any(line => line.Trim() == word);
    }
}
