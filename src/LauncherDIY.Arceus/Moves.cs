namespace LauncherDIY.Arceus;

// The attacks: their own numbers, and who learns each one.
internal sealed class Moves
{
    private const string Folder = "bin/pml/waza", Shop = "bin/appli/wazaremember/bin/wazashop_table.bin", Learned = "bin/pml/waza_oboe/waza_oboe_total.wazaoboe";
    private const int Struggle = 165, Types = 18;

    private readonly OpenGame game;
    private readonly SortedDictionary<int, FlatTable> all = [];
    private readonly List<int> usable = [], attacks = [];

    public Moves(OpenGame game)
    {
        this.game = game;
        foreach (var file in game.List(Folder))
        {
            var move = game.Open($"{Folder}/{file}", "Waza");
            if (move["CanUseMove"] == 0 || move["MoveID"] is 0 or Struggle || move["PP"] <= 1) continue;
            all.Add(move.Int("MoveID"), move);
            usable.Add(move.Int("MoveID"));
            if (IsAttack(move)) attacks.Add(move.Int("MoveID"));
        }
    }

    private static bool IsAttack(FlatTable move) => move["Category"] != 0 && move["Power"] > 1;
    private static string PathOf(int move) => $"{Folder}/waza{move:0000}.wazabin";

    // Four different ones, with an attack at least and, if it can be, one of its own type.
    public IReadOnlyList<int> Four(Kind? kind, Dice dice)
    {
        var own = attacks.Where(move => kind is null || kind.IsType(all[move].Int("Type"))).ToList();
        var four = new List<int> { dice.Pick(own.Count > 0 ? own : attacks) };
        while (four.Count < 4)
            if (dice.Pick(dice.Chance(60) ? attacks : usable) is var move && !four.Contains(move)) four.Add(move);
        return four;
    }

    public void ChangeNumbers(IReadOnlySet<ArceusOption> options, long seed)
    {
        foreach (var (id, _) in all)
        {
            var move = game.Open(PathOf(id), "Waza");
            bool attack = IsAttack(move), changed = false;
            if (options.Contains(ArceusOption.MoveType))
            {
                move["Type"] = new Dice(seed, $"tipo {id}").Below(Types);
                changed = true;
            }
            if (attack && options.Contains(ArceusOption.MoveCategory))
            {
                move["Category"] = new Dice(seed, $"categoría {id}").Between(1, 2);
                changed = true;
            }
            if (attack && options.Contains(ArceusOption.MovePower))
            {
                // Those of several blows have a small one. The two styles keep their proportion.
                int before = move.Int("Power"), power = move["HitMax"] > 1 ? new Dice(seed, $"potencia {id}").Between(3, 8) * 5 : new Dice(seed, $"potencia {id}").Between(6, 26) * 5;
                foreach (var style in new[] { "AgilePower", "StrongPower" })
                    if (move[style] > 0) move[style] = Math.Clamp(move[style] * power / before, 1, 250);
                move["Power"] = power;
                changed = true;
            }
            if (options.Contains(ArceusOption.MoveAccuracy) && move["Accuracy"] is > 0 and <= 100)
            {
                move["Accuracy"] = new Dice(seed, $"precisión {id}").Between(10, 20) * 5;
                // The strong one never fails more than the normal one.
                if (move["StrongAccuracy"] is > 0 and <= 100) move["StrongAccuracy"] = Math.Max(move["StrongAccuracy"], move["Accuracy"]);
                changed = true;
            }
            if (options.Contains(ArceusOption.MovePp))
            {
                move["PP"] = new Dice(seed, $"PP {id}").Between(1, 6) * 5;
                changed = true;
            }
            if (changed) game.Open(PathOf(id), "Waza", change: true);
        }
    }

    // What they learn with each level, with at least an attack from the beginning.
    public void ChangeLearned(Dex dex, long seed)
    {
        foreach (var one in game.Open(Learned, "Learnset", change: true).List("Table"))
        {
            dex.ByForm.TryGetValue((one.Int("Species"), one.Int("Form")), out var kind);
            var dice = new Dice(seed, $"movimientos {one["Species"]}-{one["Form"]}");
            var own = attacks.Where(move => kind is not null && kind.IsType(all[move].Int("Type"))).ToList();
            var taken = new HashSet<int>();
            foreach (var entry in one.List("Arceus"))
            {
                int move;
                do move = dice.Pick(taken.Count == 0 ? attacks : own.Count(mine => !taken.Contains(mine)) > 0 && dice.Chance(35) ? own : dice.Chance(60) ? attacks : usable);
                while (!taken.Add(move));
                entry["Move"] = move;
            }
        }
    }

    // What the Captain of the training field teaches, each at its own price.
    public void ChangeTaught(long seed)
    {
        var rows = game.Open(Shop, "MoveShopTable", change: true).List("Table");
        foreach (var (row, move) in rows.Zip(new Dice(seed, "tutores").Shuffle(usable))) row["Move"] = move;
    }

    public static void ChangeWhoCanLearn(OpenGame game, long seed)
    {
        foreach (var row in game.Open("bin/pml/personal/personal_data_total.perbin", "PersonalTable", change: true).List("Table").Where(row => row["IsPresentInGame"] != 0))
        {
            var dice = new Dice(seed, $"tutores {row["DexIndexNational"]}-{row["Form"]}");
            foreach (var field in new[] { "MoveShop1", "MoveShop2" })
            {
                long bits = 0;
                for (int bit = 0; bit < (field == "MoveShop1" ? 32 : 29); bit++) bits |= (long)dice.Below(2) << bit;
                row[field] = bits;
            }
        }
    }
}
