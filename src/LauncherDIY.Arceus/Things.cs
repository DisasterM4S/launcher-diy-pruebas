using System.Buffers.Binary;
using System.Globalization;

namespace LauncherDIY.Arceus;

// What is picked up, given, dropped and sold. Nothing of the story is touched: neither plates, nor recipes, nor charms.
internal static class Things
{
    private const int RareCandy = 50, PokeBall = 1710, UltraBall = 1712, JetBall = 1747, HyperPotion = 25;
    internal const int Vial = 24;
    // That of the village and those of the camps.
    private static readonly ulong[] Shops = [0x149C0319263E1EB2, 0x0A4D011D71950B53];
    private const ulong Give = 0x6D35E2EAB45C0F6E, AddPokemon = 0x82E032DE25CE78E0;
    public const string Triggers = "bin/event/event_progress/trigger";
    private const string Data = "bin/pml/item/item.dat", Shop = "bin/appli/shop/bin/ha_shop_data.bin";

    private static readonly int[] Common =
    [
        17, 26, 27, 28, 54, 149, 150, 151, 152, 153, 154, 155, 158, 164, 166, 168, 1754, 1613, 1628, 1681, 1682, 1679, 1638, 1651, 1684, 1686, 1687, 1688, 1689, 1690, 1694, 1695, 1696,
        1701, 1702, 1703, 1704, 1705, 1708, 1709, 1632, 1633, 1634, 1635, 1636, 1620, 1710, 1711, 1713, 1746, 1749, 1716, 1717, 1693, 1724, 1725, 1726, 1727, 1728, 1630, 1631, 1614, 1759,
    ];
    private static readonly int[] Good =
    [
        23, 24, 25, 29, 39, 41, 50, 90, 91, 92, 583, 1125, 1126, 1127, 1128, 1756, 1757, 1758, 1616, 1615, 1617, 1618, 1619, 1712, 1747, 1748, 1750, 1755, 1760, 1761, 1762,
        80, 81, 82, 83, 84, 85, 107, 108, 109, 110, 233, 252, 321, 322, 323, 324, 325, 326, 327, 849, 1611, 1691, 1692,
        1231, 1232, 1233, 1234, 1235, 1236, 1237, 1238, 1239, 1240, 1241, 1242, 1243, 1244, 1245, 1246, 1247, 1248, 1249, 1250, 1251,
    ];
    // What a Poké Ball is made of: it has to be easy to find.
    private static readonly HashSet<int> ForBalls = [1613, 1628];
    private static readonly HashSet<int> Usual = [.. Common, .. Good];

    public static void ChangeField(OpenGame game, long seed)
    {
        foreach (var area in game.Field("bin/field/resident/AreaSettings.bin", "AreaSettingsTable").List("Table").Where(area => Wilds.Areas.Contains(area.Text("Name"))))
        {
            var path = area.Text("LandmarkItemSpawns");
            var dice = new Dice(seed, "mapa " + path);
            foreach (var table in game.Field(path, "LandmarkItemSpawnTable", change: true).List("Table"))
            {
                var taken = new HashSet<int>();
                foreach (var entry in table.List("Field_03").Where(entry => Usual.Contains(entry.Int("ItemId"))))
                {
                    int item = entry.Int("ItemId");
                    if (!ForBalls.Contains(item) || dice.Chance(50))
                        item = Other(entry["Probability"] >= 15 ? Common : Good, taken, dice);
                    taken.Add(item);
                    entry["ItemId"] = item;
                }
                // The game looks for them in order.
                table.SetList("Field_03", table.List("Field_03").GroupBy(entry => entry["ItemId"]).Select(same => same.First()).OrderBy(entry => entry["ItemId"]).ToList());
            }
        }
    }

    private static int Other(int[] pool, HashSet<int> taken, Dice dice)
    {
        int item;
        do item = dice.Pick(pool); while (taken.Contains(item));
        return item;
    }

    public static void ChangeDrops(OpenGame game, long seed)
    {
        var dice = new Dice(seed, "botín");
        foreach (var row in game.Open("bin/pokemon/data/poke_drop_item.bin", "PokeDropItemArchive", change: true).List("Table"))
        {
            if (Usual.Contains(row.Int("RegularItem"))) row["RegularItem"] = dice.Pick(Common);
            if (Usual.Contains(row.Int("RareItem"))) row["RareItem"] = dice.Pick(Good);
        }
    }

    // What the neighbours and the quests give, the field that is harvested and what is paid for the wisps.
    public static void ChangeGifts(OpenGame game, long seed)
    {
        var dice = new Dice(seed, "regalos");
        // Many of something is always of what there is a lot; the Poké Balls that are given to be able to go on stay.
        ChangeGifts(game, (item, count) => item == PokeBall || !Usual.Contains(item) ? null
            : count > 10 ? (dice.Pick(Common), count) : dice.Chance(35) ? (dice.Pick(Common), Math.Max(count, 5)) : (dice.Pick(Good), count));
    }

    private static void ChangeGifts(OpenGame game, Func<int, int, (int Item, int Count)?> Instead)
    {
        foreach (var file in game.List(Triggers))
        {
            FlatTable table;
            try { table = game.Open($"{Triggers}/{file}", "TriggerTable"); }
            catch (ArgumentOutOfRangeException) { continue; }
            foreach (var command in table.List("Table").SelectMany(trigger => trigger.List("Commands")).Where(command => command.Id("CommandTypeID") == Give))
                if (Read(command.Scalars("Arguments")) is var (item, count) && Instead(item, count) is var (other, many))
                {
                    command.SetScalars("Arguments", [Say(other), Say(many)]);
                    game.Open($"{Triggers}/{file}", "TriggerTable", change: true);
                }
        }
        foreach (var file in new[] { "quest_list_main", "quest_list_sub" })
        {
            var path = $"bin/event/event_progress/{file}.bin";
            game.Put(path, QuestRewards.Change(game.Bytes(path), Give, arguments => Read(arguments) is var (item, count) && Instead(item, count) is var (other, many) ? [Say(other), Say(many)] : null));
        }
        foreach (var file in new[] { "event_farm_config", "event_mkrg_reward_config" })
            foreach (var entry in game.Open($"bin/misc/app_config/{file}.bin", "ConfigArchive", change: true).List("Table"))
                if (entry.Scalars("Parameters") is [string text, string amount, string rest] && (entry.Text("Name").StartsWith("farm_item", StringComparison.Ordinal) && !entry.Text("Name").EndsWith("num", StringComparison.Ordinal) || entry.Text("Name").StartsWith("mkrg_reward_", StringComparison.Ordinal))
                    && Read([text, amount]) is var (item, count) && Instead(item, count) is var (other, many)) entry.SetScalars("Parameters", [Say(other), file == "event_farm_config" ? amount : Say(many), rest]);
    }

    private static (int, int)? Read(IReadOnlyList<object> arguments) => arguments.Count >= 2 && int.TryParse((string)arguments[0], CultureInfo.InvariantCulture, out int item)
        && int.TryParse((string)arguments[1], CultureInfo.InvariantCulture, out int count) ? (item, count) : null;

    private static string Say(int number) => number.ToString(CultureInfo.InvariantCulture);

    public static void ChangeShops(OpenGame game, long seed)
    {
        var (dice, prices) = (new Dice(seed, "tiendas"), game.Bytes(Data));
        foreach (var shop in game.Open(Shop, "HaShopTable", change: true).List("Table").GroupBy(row => row.Id("Field_00")))
        {
            // That of the points sells only what is paid with them.
            bool points = shop.Count(row => Points(prices, row.Int("ItemID")) >= 50) > shop.Count() / 2;
            var pool = Usual.Order().Where(item => points ? Points(prices, item) >= 50 : Price(prices, item) > 0).ToArray();
            // What is needed to begin with stays where it was.
            var taken = shop.Select(row => row.Int("ItemID")).Where(Stays).ToHashSet();
            foreach (var row in shop.Where(row => Usual.Contains(row.Int("ItemID")) && !Stays(row.Int("ItemID"))))
            {
                int item = Other(pool, taken, dice);
                taken.Add(item);
                row["ItemID"] = item;
            }
        }
        bool Stays(int item) => item is PokeBall or 17 || ForBalls.Contains(item);
    }

    private static Span<byte> Entry(byte[] data, int item) =>
        data.AsSpan(BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(0x48)) + BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(0x4C + item * 2)) * 0x3C, 0x3C);
    private static int Price(byte[] data, int item) => BinaryPrimitives.ReadInt32LittleEndian(Entry(data, item));
    private static int Points(byte[] data, int item) => BinaryPrimitives.ReadUInt16LittleEndian(Entry(data, item)[8..]);

    // In the shop of the village and in those of the camps, from the beginning and at 10 each.
    public static void SellCandies(OpenGame game)
    {
        var rows = game.Open(Shop, "HaShopTable", change: true).List("Table");
        foreach (var shop in Shops)
        {
            int first = rows.FindIndex(row => row.Id("Field_00") == shop);
            foreach (var same in rows.Where(row => row.Id("Field_00") == shop && row["ItemID"] == RareCandy).ToList()) rows.Remove(same);
            var candy = rows[first].Copy();
            candy["ItemID"] = RareCandy;
            rows.Insert(first + 1, candy);
        }
        var data = (byte[])game.Bytes(Data).Clone();
        BinaryPrimitives.WriteInt32LittleEndian(Entry(data, RareCandy), 10);
        game.Put(Data, data);
    }

    // Beside the Ultra Balls, and at the same time as them.
    public static void SellJets(OpenGame game)
    {
        var rows = game.Open(Shop, "HaShopTable", change: true).List("Table");
        foreach (var shop in Shops)
        {
            if (rows.Any(row => row.Id("Field_00") == shop && row["ItemID"] == JetBall)) continue;
            // «Inventario de tiendas» may have changed it for something else.
            int at = rows.FindIndex(row => row.Id("Field_00") == shop && row["ItemID"] == UltraBall);
            var ball = rows[at < 0 ? rows.FindIndex(row => row.Id("Field_00") == shop) : at].Copy();
            ball["ItemID"] = JetBall;
            rows.Insert(at < 0 ? rows.FindLastIndex(row => row.Id("Field_00") == shop) + 1 : at + 1, ball);
        }
    }

    // «Reglas de la Liga».
    public static void StopSelling(OpenGame game, params int[] items)
    {
        var rows = game.Open(Shop, "HaShopTable", change: true).List("Table");
        foreach (var row in rows.Where(row => items.Contains(row.Int("ItemID"))).ToList()) rows.Remove(row);
    }

    // The Max Potion is the Vial, that nobody sells or gives: a Hyper Potion comes instead. What it does to the whole team is done by Launcher DIY.
    public static void MakeVials(OpenGame game)
    {
        StopSelling(game, Vial);
        foreach (var area in game.Field("bin/field/resident/AreaSettings.bin", "AreaSettingsTable").List("Table").Where(area => Wilds.Areas.Contains(area.Text("Name"))))
            foreach (var table in game.Field(area.Text("LandmarkItemSpawns"), "LandmarkItemSpawnTable", change: true).List("Table").Where(table => table.List("Field_03").Any(entry => entry["ItemId"] == Vial)))
            {
                foreach (var entry in table.List("Field_03").Where(entry => entry["ItemId"] == Vial)) entry["ItemId"] = HyperPotion;
                table.SetList("Field_03", table.List("Field_03").GroupBy(entry => entry["ItemId"]).Select(same => same.First()).OrderBy(entry => entry["ItemId"]).ToList());
            }
        foreach (var row in game.Open("bin/pokemon/data/poke_drop_item.bin", "PokeDropItemArchive", change: true).List("Table"))
            foreach (var field in new[] { "RegularItem", "RareItem" })
                if (row[field] == Vial) row[field] = HyperPotion;
        ChangeGifts(game, (item, count) => item == Vial ? (HyperPotion, count) : null);

        foreach (var (folder, one, many, about) in Words)
        {
            void Say(string file, string text)
            {
                var path = $"bin/message/{folder}/common/{file}.dat";
                var data = game.Bytes(path);
                var lines = GameText.Read(data);
                lines[Vial] = text;
                game.Put(path, GameText.Write(data, lines));
            }
            Say("itemname", one);
            Say("itemname_plural", many);
            Say("iteminfo", about);
        }
    }

    private static readonly (string Folder, string One, string Many, string About)[] Words =
    [
        ("Spanish", "Vial", "Viales", "Cura los PS, el estado y los PP de todo el equipo.\nSe rellena al pasar por Villa Jubileo o por un\ncampamento."),
        ("English", "Vial", "Vials", "Heals the HP, the status and the PP of the whole\nteam. It is refilled in Jubilife Village and in the\ncamps."),
    ];

    // With the first Pokémon.
    public static void StartWithCandies(OpenGame game)
    {
        foreach (var trigger in game.Open($"{Triggers}/trigger_chap1.bin", "TriggerTable", change: true).List("Table"))
            if (trigger.List("Commands") is var commands && commands.Find(command => command.Id("CommandTypeID") == AddPokemon && command.Scalars("Arguments") is [string name] && name.StartsWith("shoki3_", StringComparison.Ordinal)) is { } add)
            {
                var candies = add.Copy();
                candies["CommandTypeID"] = unchecked((long)Give);
                candies.SetScalars("Arguments", [Say(RareCandy), "999"]);
                commands.Add(candies);
            }
    }
}
