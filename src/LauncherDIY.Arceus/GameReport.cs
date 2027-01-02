using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Text;

namespace LauncherDIY.Arceus;

// The files of a variant over those of its original, as Eden puts them.
internal sealed class VariantFiles(IGameFiles original, string variant) : IGameFiles
{
    private readonly Dictionary<string, byte[]> changed = ArceusVariant.Files(variant);

    public byte[] Read(string path) => changed.TryGetValue(path, out var data) ? data : original.Read(path);
    public IReadOnlyList<string> List(string folder) => original.List(folder);
}

// Where one can be caught: the number that the game gives to the place, and how.
public sealed record WildSpot(int Species, int Form, int Place, string How, string When, int Low, int High);
public sealed record WildReport(IReadOnlyList<WildSpot> Spots, IReadOnlyList<(int Species, int Level)> Gifts, IReadOnlyList<int> Starters, IReadOnlyList<(int From, int To)> Steps);

// What a game or a variant is like, read from its own files.
public static class GameReport
{
    private static readonly string[] TypeNames = ["NORMAL", "FIGHTING", "FLYING", "POISON", "GROUND", "ROCK", "BUG", "GHOST", "STEEL", "FIRE", "WATER", "GRASS", "ELECTRIC", "PSYCHIC", "ICE", "DRAGON", "DARK", "FAIRY"];
    private static readonly string[] Times = ["mañana", "día", "tarde", "noche"];
    private const ulong Named = 0x0351C91B3FD84C97, Sphere = 0x645FB59E96A6F998, Box = 0xE6B50E272D8CD992;
    private const string PlaceNames = "bin/message/Spanish/common/place_name_indirect.tbl", Evolutions = "bin/pml/evolution/evolution_data_total.evobin";

    // The encounters of a quest that can be caught, and where.
    private static readonly Dictionary<string, int> Quests = new()
    {
        ["hikozaru_01"] = 7, ["mev002"] = 7, ["skunpuu01"] = 8, ["paras01"] = 19, ["perap01"] = 129, ["kabaldon01"] = 36, ["yukikaburi01"] = 101, ["regigigas01"] = 95, ["giratina02"] = 67,
        ["onigohri01"] = 11, ["beequen01"] = 22, ["zoroark01"] = 111, ["numelgon01"] = 104, ["harysen01"] = 105, ["dialga01"] = 109, ["palkia01"] = 109,
    };

    public static T Read<T>(string path, string original, EdenFolder eden, Func<IGameFiles, T> read)
    {
        using var game = new InstalledGame(original, eden);
        return read(ArceusVariant.Is(path) ? new VariantFiles(game, path) : game);
    }

    // The same lines that the randomizer of the other games writes.
    public static List<string> Species(IGameFiles files)
    {
        var lines = new List<string> { "DIY_GEN 8", "# Launcher DIY evoluciones 4" };
        FlatTable Open(string path, string root) => FlatTable.Read(files.Read(path), root);
        foreach (var file in files.List("bin/pml/waza"))
        {
            var move = Open("bin/pml/waza/" + file, "Waza");
            if (move["CanUseMove"] != 0 && move["MoveID"] > 0) lines.Add($"M {move["MoveID"]} {TypeNames[move["Type"]]} {(move["Category"] switch { 1 => "PHYSICAL", 2 => "SPECIAL", _ => "STATUS" })} {move["Power"]} {move["Accuracy"]} {move["PP"]}");
        }
        var taught = Open("bin/appli/wazaremember/bin/wazashop_table.bin", "MoveShopTable").List("Table").ConvertAll(row => row.Int("Move"));
        for (int at = 0; at < taught.Count; at++) lines.Add($"N TM {at + 1} {taught[at]}");
        var here = new HashSet<(int, int)>();
        foreach (var row in Open(Traits.Personal, "PersonalTable").List("Table").Where(row => row["IsPresentInGame"] != 0))
        {
            var (species, form) = (row.Int("DexIndexNational"), row.Int("Form"));
            here.Add((species, form));
            lines.Add($"T {species} {form} {TypeNames[row["Type1"]]} {TypeNames[row["Type2"]]}");
            lines.Add($"B {species} {form} " + string.Join(' ', Dex.Stats.Select(stat => row[stat])));
            ulong can = row.Id("MoveShop1") | row.Id("MoveShop2") << 32;
            var learns = Enumerable.Range(0, taught.Count).Where(at => (can >> at & 1) != 0).Select(at => $" TM{at + 1}");
            lines.Add($"C {species} {form}{string.Concat(learns)}");
        }
        foreach (var one in Open("bin/pml/waza_oboe/waza_oboe_total.wazaoboe", "Learnset").List("Table").Where(one => here.Contains((one.Int("Species"), one.Int("Form")))))
            lines.Add($"L {one["Species"]} {one["Form"]}{string.Concat(one.List("Arceus").Select(entry => $" {entry["Level"]}:{entry["Move"]}"))}");
        foreach (var (from, way) in Ways(files).Where(one => here.Contains((one.From.Int("Species"), one.From.Int("Form"))) && here.Contains((one.Way.Int("Species"), one.Way.Int("Form")))))
            if (Method(way) is var (type, extra)) lines.Add($"E {from["Species"]} {from["Form"]} {way["Species"]} {way["Form"]} {type} {extra}");
        lines.Add("DIY_END");
        return lines;
    }

    private static IEnumerable<(FlatTable From, FlatTable Way)> Ways(IGameFiles files) =>
        FlatTable.Read(files.Read(Evolutions), "EvolutionTable").List("Table").SelectMany(set => set.List("Table").Select(way => (set, way)));

    // There are no trades to evolve in this game: the ones that are left in its files do nothing.
    private static (string Type, int Extra)? Method(FlatTable way)
    {
        int level = way.Int("Level"), what = way.Int("Argument");
        return way["Method"] switch
        {
            1 => ("HAPPINESS", 0), 2 => ("HAPPINESS_DAY", 0), 3 => ("HAPPINESS_NIGHT", 0), 4 => ("LEVEL", level), 5 or 6 => null, 8 => ("STONE", what),
            12 or 13 => ("LEVEL_LOW_PV", level), 17 => ("STONE_MALE_ONLY", what), 18 => ("STONE_FEMALE_ONLY", what), 21 => ("LEVEL_WITH_MOVE", what), 22 => ("LEVEL_WITH_OTHER", what),
            23 => ("LEVEL_MALE_ONLY", level), 24 => ("LEVEL_FEMALE_ONLY", level), 25 => ("LEVEL_ELECTRIFIED_AREA", 0), 26 => ("LEVEL_MOSS_ROCK", 0), 27 => ("LEVEL_ICY_ROCK", 0), 29 => ("HAPPINESS_MOVE_TYPE", what),
            31 => ("LEVEL_RAIN", level), 48 => ("STONE_DAY", what), 49 => ("STONE_NIGHT", what), 50 => ("STONE_FULL_MOON", what), 51 => ("AGILE_STYLE", 20), 52 => ("STRONG_STYLE", 20),
            53 => ("RECOIL_MALE_ONLY", 0), 54 => ("RECOIL_FEMALE_ONLY", 0), _ => level > 0 ? ("LEVEL", level) : ("OTHER", 0),
        };
    }

    public static WildReport Places(IGameFiles files)
    {
        var pack = new GfPack(files.Read(OpenGame.FieldPack));
        List<FlatTable> Field(string path, string root) => path.Length > 0 && pack.IndexOf(path) is >= 0 and var at ? FlatTable.Read(pack.Read(at), root).List("Table") : [];
        List<FlatTable> Open(string path, string root) => FlatTable.Read(files.Read(path), root).List("Table");

        var map = Map(files);
        var usual = Open("bin/pokemon/data/poke_encount.bin", "EncounterMultiplierArchive").GroupBy(one => (one.Int("Species"), one.Int("Form"))).ToDictionary(one => one.Key, one => one.First());
        var boost = Open("bin/pokemon/data/poke_misc.bin", "PokeMiscTable").GroupBy(one => (one.Int("Species"), one.Int("Form"))).ToDictionary(one => one.Key, one => one.First().Int("OybnLevelIndex") >= 4 ? 20 : 15);
        var groups = Open("bin/field/encount/new_huge_outbreak_group.bin", "NewHugeOutbreakGroupArchive").ToLookup(one => one.Id("Group"));
        var lottery = Open("bin/field/encount/new_huge_outbreak_group_lottery.bin", "NewHugeOutbreakGroupLotteryArchive").ToLookup(one => one.Id("LotteryGroup"));
        var spots = new HashSet<WildSpot>();

        foreach (var area in Field("bin/field/resident/AreaSettings.bin", "AreaSettingsTable").Where(area => Wilds.Areas.Any(area.Text("Name").StartsWith)))
        {
            if (!map.Areas.TryGetValue(area.Text("Name"), out var places)) continue;
            var tables = Field(area.Text("Encounters"), "EncounterDataArchive").GroupBy(one => one.Id("TableID")).ToDictionary(one => one.Key, one => one.First());
            int At(FlatTable point) => NamedMap.At(places, Vector(point, "Coordinates"));

            void Add(ulong id, int place, string how, int more = 0, int most = 0)
            {
                if (!tables.TryGetValue(id, out var table)) return;
                foreach (var slot in table.List("Table").Where(slot => slot["Species"] > 0 && slot["BaseProbability"] > 0))
                {
                    var (species, form) = (slot.Int("Species"), slot.Int("Form"));
                    int low = slot["OverrideMinLevel"] > 0 ? slot.Int("OverrideMinLevel") : table.Int("MinLevel"), high = slot["OverrideMaxLevel"] > 0 ? slot.Int("OverrideMaxLevel") : table.Int("MaxLevel");
                    bool alpha = slot.Table("Oybn")["Oybn1"] != 0 || slot.Table("Oybn")["Oybn2"] != 0;
                    int plus = alpha ? boost.GetValueOrDefault((species, form), 15) : 0;
                    (low, high) = (Math.Clamp(Math.Min(low, high) + more + plus, 1, 100), Math.Clamp(high + most + plus, 1, 100));
                    bool Seen(int time)
                    {
                        float own = slot.Table("Eligibility").Real("TimeOfDayMultiplier_" + time);
                        return own >= 0 ? own > 0 : !usual.TryGetValue((species, form), out var rule) || rule.Real("TimeOfDayMultiplier_" + time) != 0;
                    }
                    var when = Enumerable.Range(0, 4).Where(Seen).ToList();
                    foreach (var time in when.Count == 4 ? [""] : when.Select(time => Times[time])) spots.Add(new(species, form, place, alpha ? how + " (alfa)" : how, time, low, high));
                }
            }

            foreach (var spawner in Field(area.Text("Spawners"), "PlacementSpawnerArchive"))
            {
                var point = spawner.List("Field_02")[0];
                int place = At(point);
                var flag = point.Text("ConditionArg1");
                foreach (var use in spawner.List("Field_20").Select(one => one.Id("EncounterTableID")))
                    if (lottery.Contains(use))
                        foreach (var table in lottery[use].SelectMany(one => one.List("TableCommon").Concat(one.List("TableRare1")).Concat(one.List("TableRare2"))).SelectMany(one => groups[one.Id("Group")])
                            .SelectMany(one => one.List("Table").Select(next => next.Id("EncounterTableID")).Append(one.Id("EncounterTableID"))).Distinct()) Add(table, place, "Aparición supermasiva");
                    else Add(use, place, flag.StartsWith("WSYS_MASS", StringComparison.Ordinal) ? "Aparición masiva" : spawner["IsSky"] != 0 ? "En el cielo" : spawner["IsWater"] != 0 ? "En el agua" : "A la vista");
            }
            foreach (var spawner in Field(area.Text("WormholeSpawners"), "PlacementSpawnerArchive"))
                foreach (var use in spawner.List("Field_20")) Add(use.Id("EncounterTableID"), At(spawner.List("Field_02")[0]), "Distorsión espaciotemporal", use.Int("BonusLevelMin"), use.Int("BonusLevelMax"));
            var inside = Field(area.Text("LandmarkItemSpawns"), "LandmarkItemSpawnTable").GroupBy(one => one.Id("LandmarkItemSpawnTableID")).ToDictionary(one => one.Key, one => one.First());
            foreach (var mark in Field(area.Text("LandmarkItems"), "LandmarkItemTable"))
                if (inside.TryGetValue(mark.Id("LandmarkItemSpawnTableID"), out var hidden) && hidden["ActivationRate"] > 0) Add(hidden.Id("EncounterTableID"), At(mark.List("Field_03")[0]), "Árbol o mena que se agita");
            foreach (var unown in Field(area.Text("UnownSpawners"), "PlacementUnnnTable")) spots.Add(new(201, 0, At(unown.List("Field_03")[0]), "Escondido", "", 25, 25));
        }
        foreach (var one in Open(Statics.Events, "EventEncountArchive"))
            if (Quests.TryGetValue(one.Text("EncounterName"), out var place))
                foreach (var poke in one.List("Table")) spots.Add(new(poke.Int("Species"), poke.Int("Form"), place, "Encuentro único", "", poke.Int("Level"), poke.Int("Level")));

        var gifts = Open(Statics.Gifts, "PokeAddArchive");
        return new([.. spots.OrderBy(spot => spot.Place)], [.. gifts.Where(one => one.Text("Field_00") is "event_092" or "arceus").Select(one => (one.Int("Species"), one.Int("Level")))],
            [.. gifts.Where(one => one.Text("Field_00").StartsWith("shoki3_", StringComparison.Ordinal)).Select(one => one.Int("Species"))],
            [.. Ways(files).Where(one => Method(one.Way) is not null).Select(one => (one.From.Int("Species"), one.Way.Int("Species"))).Distinct()]);
    }

    // The table that goes with a file of texts: the name of each line, in order.
    private static Dictionary<string, int> Names(byte[] data)
    {
        var names = new Dictionary<string, int>();
        for (int line = 0, at = 8; line < BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4)); line++)
        {
            int length = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at + 8));
            names.TryAdd(Encoding.UTF8.GetString(data, at + 10, length).TrimEnd('\0'), line);
            at += 10 + length;
        }
        return names;
    }

    // Who waits in each milestone of the story, in order: what has to be beaten in the field and the trainers; the last one, the end.
    private static readonly (string[] Events, string[] Trainers)[] Bosses =
    [
        (["ns001"], ["13_02"]), (["dredear01"], ["12_02"]), (["nsi_ex_06"], ["01_01", "02_01", "03_01"]), (["nsi_ex_04"], ["04_01", "13_03", "14_03"]), (["nsi_ex_03"], ["15_01", "16_01", "17_01"]),
        ([], ["09_01", "08_01", "21_01"]), (["dialga01", "palkia01"], []), (["nsi_ex_07", "nsi_ex_08"], []), ([], ["10_01", "giratina01"]),
    ];

    // The teams of each one. The level that counts for the cap is the highest one of them.
    public static IReadOnlyList<(IReadOnlyList<(int Species, int Form, int Level, int[] Moves)> Team, int Strongest)> Story(IGameFiles files)
    {
        var events = FlatTable.Read(files.Read(Statics.Events), "EventEncountArchive").List("Table").ToLookup(one => one.Text("EncounterName"));
        var story = new List<(IReadOnlyList<(int, int, int, int[])>, int)>();
        foreach (var (fights, trainers) in Bosses)
        {
            var wild = fights.SelectMany(name => events[name]).SelectMany(one => one.List("Table")).Select(one => (one.Int("Species"), one.Int("Form"), one.Int("Level"), Array.Empty<int>())).ToList();
            var teams = trainers.Select(name => FlatTable.Read(files.Read($"bin/trainer/trdata_{(name.StartsWith('g') ? "" : "trainer")}{name}.bin"), "TrainerData").List("Team")
                .Select(one => (one.Int("Species"), one.Int("Form"), one.Int("Level"), Enumerable.Range(1, 4).Select(place => one.Table($"Move_0{place}").Int("Move")).Where(move => move > 0).ToArray())).ToList()).ToList();
            // The end is one battle after another with the same trainer; the rest are only on the way to the fight.
            story.Add((wild.Count > 0 ? wild : trainers.Contains("giratina01") ? [.. teams.SelectMany(team => team)] : teams[0], wild.Concat(teams.SelectMany(team => team)).Max(one => one.Item3)));
        }
        return story;
    }

    // The camps, by the number of the place.
    public static readonly IReadOnlySet<int> Camps = new HashSet<int> { 28, 29, 47, 48, 65, 66, 69, 83, 87, 103, 107 };

    private static Vector3 Vector(FlatTable point, string field) => point.Table(field) is var three ? new(three.Real("X"), three.Real("Y"), three.Real("Z")) : default;

    // The places with a name of each area.
    public static NamedMap Map(IGameFiles files)
    {
        var pack = new GfPack(files.Read(OpenGame.FieldPack));
        List<FlatTable> Field(string path, string root) => path.Length > 0 && pack.IndexOf(path) is >= 0 and var at ? FlatTable.Read(pack.Read(at), root).List("Table") : [];
        var numbers = Names(files.Read(PlaceNames));
        var areas = new Dictionary<string, List<NamedMap.Place>>();
        foreach (var area in Field("bin/field/resident/AreaSettings.bin", "AreaSettingsTable").Where(area => Wilds.Areas.Any(area.Text("Name").StartsWith)))
        {
            var places = Field(area.Text("Locations"), "PlacementLocationArchive").Where(one => one.Id("LocationTypeID") == Named && numbers.ContainsKey(one.Text("LocationTypeArg1"))).Select(one =>
            {
                var own = one.List("ParameterSet")[0];
                return new NamedMap.Place(numbers[one.Text("LocationTypeArg1")], one.Id("ShapeID") == Sphere ? NamedMap.Shape.Sphere : one.Id("ShapeID") == Box ? NamedMap.Shape.Box : NamedMap.Shape.Whole,
                    Vector(own, "Coordinates"), Vector(own, "Rotation"), Vector(own, "Scale"), new(one.Real("SizeX"), one.Real("SizeY"), one.Real("SizeZ")));
            }).ToList();
            if (places.Count > 0) areas[area.Text("Name")] = places;
        }
        return new(areas);
    }
}

// The places with a name, with their shapes: the smallest one that has a point inside is where it is.
public sealed record NamedMap(IReadOnlyDictionary<string, List<NamedMap.Place>> Areas)
{
    // Whole: the area itself, that has no shape of its own.
    public enum Shape { Whole, Sphere, Box }

    public sealed record Place(int Number, Shape Shape, Vector3 Middle, Vector3 Turn, Vector3 Scale, Vector3 Size)
    {
        internal float Volume => Shape == Shape.Sphere ? 4.19f * MathF.Pow(MathF.Abs(Size.X), 3) : MathF.Abs(Size.X * Size.Y * Size.Z);

        internal bool Contains(Vector3 point)
        {
            var apart = point - Middle;
            if (Shape == Shape.Sphere) return apart.Length() <= MathF.Abs(Size.X);
            if (Shape != Shape.Box) return false;
            var turn = Turn * (MathF.PI / 180);
            apart = Vector3.Abs(Vector3.Transform(apart, Quaternion.Conjugate(Quaternion.CreateFromYawPitchRoll(turn.Y, turn.X, turn.Z))));
            var half = Vector3.Abs(Scale * Size) / 2;
            return apart.X <= half.X && apart.Y <= half.Y && apart.Z <= half.Z;
        }
    }

    internal static int At(List<Place> places, Vector3 point) => (places.Where(one => one.Contains(point)).MinBy(one => one.Volume) ?? places[0]).Number;

    // 0: there is no such area.
    public int At(string area, float x, float y, float z) =>
        (Areas.GetValueOrDefault(area) ?? Areas.FirstOrDefault(one => area.StartsWith(one.Key, StringComparison.Ordinal) || one.Key.StartsWith(area, StringComparison.Ordinal)).Value) is { } places ? At(places, new(x, y, z)) : 0;
}
