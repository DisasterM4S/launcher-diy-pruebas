using System.Globalization;

namespace LauncherDIY.Arceus;

// The three first ones, and those of a quest or an event. The nobles and the legendaries are the story of the game and stay as they are.
internal static class Statics
{
    public const string Events = "bin/pokemon/data/poke_event_encount.bin", Gifts = "bin/pokemon/data/poke_add.bin";
    private const ulong Caught = 0xF9DCAFF7B9A4A1B5;
    private const int Choice = 135;
    private const string NewPage = "\u0010\u0001\uBE01\n", End = "\u0010\u0002\u0114\u0005";
    private static readonly string[] Starters = ["shoki3_kusa", "shoki3_honoo", "shoki3_mizu"];

    private static readonly HashSet<string> Changing =
    [
        "mev002", "warrgle01", "numelgon01", "harysen01", "zoroark01", "ringuma01", "ringuma02", "hikozaru_01", "skunpuu01", "yukikaburi01", "yukimenoko01", "aipom01", "yukinooh01",
        "kabaldon01", "perap01", "paras01", "onigohri01", "lucario01", "usokkie01", "beequen01", "iwaak01",
    ];

    public static void RandomizeStarters(OpenGame game, Dex dex, IReadOnlySet<ArceusOption> options, long seed)
    {
        var dice = new Dice(seed, "iniciales");
        var lines = dex.Lines.Where(line => !Dex.IsFish(line) && (!options.Contains(ArceusOption.TwoEvolutionStarters) || line.Left == 2)).ToList();
        var chosen = new List<Kind>();
        foreach (var line in dice.Shuffle(lines).Where(_ => chosen.Count < 3))
            if (!chosen.Any(other => other.Species == line.Species)) chosen.Add(line);
        var rows = game.Open(Gifts, "PokeAddArchive", change: true).List("Table");
        var before = new List<int>();
        foreach (var (name, kind) in Starters.Zip(chosen))
        {
            var row = rows.First(row => row.Text("Field_00") == name);
            before.Add(row.Int("Species"));
            Fill(row, kind);
        }
        Names(game, before, chosen.ConvertAll(kind => kind.Species));
        Models(game, before, chosen);
        Catches(game, before, chosen);
    }

    // The ones who show them say their names. The scenes keep the looks of the original three, so the professor tells who each one is before the choice.
    private static void Names(OpenGame game, List<int> before, List<int> after)
    {
        foreach (var language in new[] { "English", "French", "German", "Italian", "JPN", "JPN_KANJI", "Korean", "Simp_Chinese", "Spanish", "Trad_Chinese" })
        {
            var names = GameText.Read(game.Bytes($"bin/message/{language}/common/monsname.dat")).ConvertAll(name => name.TrimEnd('\0'));
            foreach (var file in new[] { "chap_00", "chap_01", "z_area00" })
            {
                var path = $"bin/message/{language}/script/{file}.dat";
                var data = game.Bytes(path);
                var lines = GameText.Read(data);
                var said = lines.ConvertAll(line => before.Zip(after).Aggregate(line, (text, pair) => text.Replace(names[pair.First], names[pair.Second], StringComparison.Ordinal)));
                if (file == "chap_01" && lines.Count > Choice && said[Choice].LastIndexOf(End, StringComparison.Ordinal) is >= 0 and var end)
                    said[Choice] = said[Choice].Insert(end, NewPage + $"{names[before[0]]} = {names[after[0]]}\n{names[before[1]]} = {names[after[1]]}" + NewPage + $"{names[before[2]]} = {names[after[2]]}");
                if (!said.SequenceEqual(lines)) game.Put(path, GameText.Write(data, said));
            }
        }
    }

    // The three that wait on the beach at the beginning are those of the first area, one in each place.
    private static void Models(OpenGame game, List<int> before, List<Kind> after)
    {
        foreach (var slot in game.Field("bin/encount/ha_area00/encount_data.bin", "EncounterDataArchive", change: true).List("Table").SelectMany(table => table.List("Table")))
        {
            int place = before.IndexOf(slot.Int("Species"));
            if (place < 0) continue;
            slot["Species"] = after[place].Species;
            slot["Form"] = after[place].Form;
            slot["Gender"] = Dex.GenderOf(after[place]);
        }
    }

    // The story goes on when those three have been caught.
    private static void Catches(OpenGame game, List<int> before, List<Kind> after)
    {
        foreach (var meta in game.Open($"{Things.Triggers}/trigger_chap0.bin", "TriggerTable", change: true).List("Table").Select(trigger => trigger.Table("Meta")).Where(meta => meta.Id("TriggerTypeID") == Caught))
            if (int.TryParse(meta.Text("TriggerMetaArg1"), out int species) && before.IndexOf(species) is >= 0 and var place) meta.SetText("TriggerMetaArg1", after[place].Species.ToString(CultureInfo.InvariantCulture));
    }

    public static void RandomizeEvents(OpenGame game, Dex dex, long seed)
    {
        var dice = new Dice(seed, "fijos");
        var used = new HashSet<Kind>();
        Kind Like(int species, int form, int level)
        {
            int total = dex.ByForm.TryGetValue((species, form), out var was) ? was.Total : 500;
            var ones = dex.All.Where(kind => !kind.IsLegend && !Dex.IsFish(kind) && !used.Contains(kind.First) && kind.From <= level).OrderBy(kind => Math.Abs(kind.Total - total)).ThenBy(kind => kind.Species).Take(25).ToList();
            var chosen = dice.Pick(ones);
            used.Add(chosen.First);
            if (used.Count > 60) used.Clear();
            return chosen;
        }

        // The same quest in its three difficulties has the same one.
        var chosen = new Dictionary<string, Kind>();
        foreach (var one in game.Open(Events, "EventEncountArchive", change: true).List("Table"))
        {
            var name = one.Text("EncounterName");
            bool dream = name.StartsWith("mut_", StringComparison.Ordinal);
            if (!dream && !Changing.Contains(name)) continue;
            int place = 0;
            foreach (var poke in one.List("Table"))
            {
                var key = (dream ? name[(name.IndexOf('_', 4) + 1)..] : name) + "/" + place++;
                if (Dex.Legends.Contains(poke.Int("Species")) || poke["Species"] == 201) continue;
                if (!chosen.TryGetValue(key, out var kind)) chosen[key] = kind = Like(poke.Int("Species"), poke.Int("Form"), poke.Int("Level"));
                Fill(poke, kind);
            }
        }
        // The one that is given for a quest.
        var gift = game.Open(Gifts, "PokeAddArchive", change: true).List("Table").First(row => row.Text("Field_00") == "event_092");
        Fill(gift, Like(gift.Int("Species"), gift.Int("Form"), gift.Int("Level")));
    }

    private static void Fill(FlatTable poke, Kind kind)
    {
        poke["Species"] = kind.Species;
        poke["Form"] = kind.Form;
        poke["Gender"] = Dex.GenderOf(kind);
        for (int move = 1; move <= 4; move++) { poke[$"Move{move}"] = 0; poke[$"Mastered{move}"] = 0; }
    }
}
