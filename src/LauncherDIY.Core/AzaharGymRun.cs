using System.Globalization;
using System.Text.Json;
using PKHeX.Core;

namespace LauncherDIY.Core;

// The number of each one is written down with the badge: the new ones, at the end. None of them touches the EVs: the player changes them freely
// in Launcher DIY, so they are neither a prize nor a punishment. Training and Untrain, which did, no longer come out, like PickAbility.
public enum GymPrize
{
    MasterBall, Egg, Machine, PpMax, Power, Money, Revive, Genes, Nature, Training, Relief, Death, BadNature, HalfMoney, Injury, BadGenes, Theft, HigherCap, LowerCap,
    // Only in the cards. Good:
    StarAbility, TwinGenes, HighestCap, GoldenEgg, Elite, PickAbility, TwinMachines, TwinPower, Swift, Bulk, FullPp, Balls, Friendship, Stones, Remedies,
    // Bad:
    HeavyAbility, TwinInjury, LongInjury, LowestCap, Wreck, Ruin, BoxDeath, TwinBadNature, Slow, TwinTheft, DullAbility, Untrain, BallsLost, RemediesLost, MachineLost,
    // Good, from when the cards go up to five stars:
    TeamGenes, PseudoEgg, TwinRevive, Legend, TripleBall, TeamNature, TeamElite, TwinEggs, TeamPp, Fortune,
    // Bad:
    TwinDeath, BestDeath, TeamBadGenes, TeamBadNature, TwinLongInjury, TwinWreck, TwinBoxDeath, TeamTheft, MachinesLost, Plunder, Hated,
    // Good: the player chooses who, for another of its ordinary abilities or for the hidden one. They replace PickAbility.
    AbilityCapsule, AbilityPatch,
    // Fifteen more of each. Good:
    TwinElite, TwinStar, Treasure, TwinGoldenEgg, TripleEggs, TripleMachines, TwinBulk, TwinSwift, ShinyEgg, Might, TwinNature, SpecialBalls, Berries, Repels, Elixirs,
    // Bad:
    TeamRuin, DeathInjury, Sack, BestExile, TwinHeavy, TeamSlow, BestInjury, TwinBadGenes, TwinSlow, TwinDull, Weaken, Fragile, Toll, BerriesLost, HalfSupplies,
    // Instead of Training and Untrain:
    BoxElite, MastersLost,
    // Twenty more of each. Good; in those called Pick, the player chooses. Shield and BigHand are for the cards of the next badge:
    PerfectRevive, RevivePick, TwinPseudo, StarPick, Shield, ElitePick, FourPower, TwinPatch, Impossible, EggPick, MachinePick, PowerPick, Discharge, TripleBox, NaturePick, BigHand, HiddenEgg, TypeItems, BattleItems, ResistBerries,
    // Bad. Curse, NoCards and Forced are for the cards of the next badge:
    TwinExile, Massacre, TeamHeavy, FrozenCap, TripleInjury, Curse, BestWreck, BestHeavy, TripleBoxDeath, DeathPick, Swapped, TwinWeaken, TwinFragile, HalfMachines, NoCards, Amnesia, Forced, PpLost, SillyName, StonesLost,
    // Nothing is lost: the Shield.
    Spared,
}

// "Equipo rotatorio", "Ruleta de medallas" and "Cartas de medalla" (Omega Ruby, Pokémon Y, Platinum and Boundless Black 2): what happens after each Gym
// Badge. The randomizer writes which ones a variant has next to it (" - Gimnasios.txt": rotatorio, ruleta, cartas, mt <item> <move>, huevo <species>; Launcher DIY adds otra <item> <move> for the rest); this
// class has the rules and remembers, in " - Gimnasios.json", what each badge brought. GymWatch does it in the running game.
// Everything is noted with the time of play at which it was done: loading a save from before undoes it, and the badge
// brings the same result again, so restarting does not change the luck.
public sealed class AzaharGymRun
{
    // How many leave the team with each badge, and how many badges later they can come back.
    public const int Leaving = 2;
    public const int RestBadges = 2;
    private const int LongRest = 4;
    private const int Forever = 99;
    // Until the League: with the eight badges they are still out.
    private const int UntilLeague = 9;

    // Giratina, Arceus, Genesect, Silvally, Zacian, Zamazenta and Ogerpon: what they hold decides their form.
    private static readonly HashSet<int> Bound = [487, 493, 649, 773, 888, 889, 1017];
    // The first of each line that ends as strong as a legendary, from Dragonite to Baxcalibur: in most Nuzlockes nobody plays with legendaries.
    internal static readonly int[] Pseudos = [147, 246, 371, 374, 443, 633, 704, 782, 885, 996];
    // Held items that change how a Pokémon fights.
    private static readonly ushort[] PowerItems = [234, 270, 220, 297, 287, 275, 268, 640, 540, 538, 639, 232, 253, 213, 265];
    private static IEnumerable<ushort> Powers(AzaharGymSave save) => save.Hisui ? HisuiPowers.Select(one => one.Item) : save.Boundless ? PowerItems.Select(BoundlessNumbers.OwnItem) : PowerItems;
    // What each of them does, in the same order.
    private static readonly string[] PowerTexts = ["Recupera PS en cada turno.", "Pega más fuerte, pero gasta PS.", "Sube mucho el Ataque, con un solo movimiento.", "Sube mucho el Ataque Especial, con un solo movimiento.", "Sube mucho la Velocidad, con un solo movimiento.",
        "Con todos los PS, aguanta un golpe mortal.", "Los golpes supereficaces pegan más.", "Sube la Defensa Especial, pero solo deja atacar.", "Daña a quien le toque.", "Sube las defensas a quien aún puede evolucionar.", "Si le dan un golpe supereficaz, suben sus ataques.",
        "Más golpes críticos.", "Recupera PS al hacer daño.", "Baja la Precisión del rival.", "Sube la Precisión."];
    // In Hisui nobody holds anything: what makes the team stronger, and how many of it.
    private static readonly (ushort Item, int Count, string About)[] HisuiPowers =
    [
        (1621, 3, "Cada una hace que un Pokémon domine un movimiento al instante."), (1762, 3, "Cada una sube un nivel de esfuerzo del 9 al 10."), (1761, 8, "Cada una sube un nivel de esfuerzo de 6 a 8."),
        (1760, 12, "Cada una sube un nivel de esfuerzo de 3 a 5."), (1611, 1, "Evoluciona a quien en otros juegos evoluciona con un intercambio."), (1755, 5, "Cada uno cura un montón de PS, también en mitad del combate."),
        (1756, 10, "Cada una sube el Ataque y el Ataque Especial durante un rato."),
    ];
    private static int Amount(AzaharGymSave save, ushort item) => save.Hisui && HisuiPowers.FirstOrDefault(one => one.Item == item).Count is > 0 and var count ? count : 1;
    private static string PowerName(AzaharGymSave save, ushort item) => Amount(save, item) is > 1 and var count ? $"{count} {save.ItemName(item)}" : save.ItemName(item);
    private static IEnumerable<(ushort Item, string About)> PowerChoices(AzaharGymSave save) => save.Hisui ? HisuiPowers.Select(one => (one.Item, one.About)) : Powers(save).Zip(PowerTexts);
    // Each one makes the moves of one type stronger.
    private static readonly ushort[] TypeBoosters = [217, 222, 237, 238, 239, 240, 241, 242, 243, 244, 245, 246, 247, 248, 249, 250];
    // Attack, Defense, Speed, Special Attack and Special Defense.
    private static readonly ushort[] CommonBoosters = [57, 58, 59, 61, 62], HisuiBoosters = [1756, 1757, 1758, 1616, 1617];
    private static ushort[] BattleBoosters(AzaharGymSave save) => save.Hisui ? HisuiBoosters : CommonBoosters;
    // From Occa to Babiri: one for each type but Normal and Fairy.
    private static readonly ushort[] ShieldBerries = [.. Enumerable.Range(184, 16).Select(item => (ushort)item)];
    // They fit in every game.
    private static readonly string[] SillyNames = ["Croqueta", "Patata", "Pepinillo", "Garbanzo", "Zapatilla", "Boniato", "Cebolleta", "Don Nadie", "Chancla", "Lechuga", "Calabacín", "Torrezno"];
    private static readonly ushort[] EvolutionStones = [80, 81, 82, 83, 84, 85, 107, 108, 109];
    // All but the Master Ball, and what heals but the Vials and the Rare Candies.
    private static readonly HashSet<ushort> HisuiBalls = [1710, 1711, 1712, 1713, 1746, 1747, 1748, 1749, 1750, 1785];
    private static readonly HashSet<ushort> HisuiHealing = [17, 23, 24, 25, 26, 27, 28, 29, 39, 41, 1615, 1630, 1631, 1755, 1694, 1695, 1696];
    private static readonly HashSet<ushort> HisuiBerries = [.. Enumerable.Range(149, 7).Concat(Enumerable.Range(157, 8)).Concat([166, 168, 1754]).Select(item => (ushort)item)];
    private static HashSet<ushort> Balls(AzaharGymSave save) => save.Hisui ? HisuiBalls : CommonBalls;
    private static readonly HashSet<ushort> CommonBalls = [2, 3, 4, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15];
    private static readonly HashSet<ushort> Healing = [.. Enumerable.Range(17, 28).Select(item => (ushort)item)];
    // The Vials of Platinum and Boundless are Berry Juice.
    private static IEnumerable<ushort> Remedies(AzaharGymSave save) => save.Hisui ? HisuiHealing : save.Platinum || save.Boundless ? Healing.Where(item => item != 43) : Healing;
    private static HashSet<ushort> Berries(AzaharGymSave save) => save.Hisui ? HisuiBerries : AllBerries;
    private static readonly HashSet<ushort> AllBerries = [.. Enumerable.Range(149, 64).Concat([686, 687, 688]).Select(item => (ushort)item)];
    // Dusk, Quick and Timer.
    private static readonly ushort[] FamousBalls = [13, 15, 10], HisuiBestBalls = [1747, 1750, 1712];
    private static ushort[] BestBalls(AzaharGymSave save) => save.Hisui ? HisuiBestBalls : FamousBalls;
    private const ushort Sitrus = 158, Lum = 157, MaxElixir = 41;
    private static ushort MaxRepel(AzaharGymSave save) => save.Hisui ? (ushort)1651 : (ushort)77;
    private static ushort UltraBall(AzaharGymSave save) => save.Hisui ? (ushort)1712 : (ushort)2;

    // What Leyendas Pokémon: Arceus does not have: abilities, PP Ups, TMs, held items, the Master Ball; and its moves are changed whenever one wants.
    private static readonly HashSet<GymPrize> NotInHisui =
    [
        GymPrize.StarAbility, GymPrize.TwinStar, GymPrize.Legend, GymPrize.StarPick, GymPrize.PickAbility, GymPrize.AbilityCapsule, GymPrize.AbilityPatch, GymPrize.TwinPatch, GymPrize.HeavyAbility, GymPrize.TwinHeavy,
        GymPrize.TeamHeavy, GymPrize.BestHeavy, GymPrize.DullAbility, GymPrize.TwinDull, GymPrize.HiddenEgg, GymPrize.PpMax, GymPrize.FullPp, GymPrize.TeamPp, GymPrize.PpLost, GymPrize.MasterBall, GymPrize.TripleBall,
        GymPrize.MastersLost, GymPrize.Treasure, GymPrize.Machine, GymPrize.TwinMachines, GymPrize.TripleMachines, GymPrize.MachinePick, GymPrize.Impossible, GymPrize.MachineLost, GymPrize.MachinesLost, GymPrize.HalfMachines,
        GymPrize.Theft, GymPrize.TwinTheft, GymPrize.TeamTheft, GymPrize.Sack, GymPrize.TypeItems, GymPrize.ResistBerries, GymPrize.Amnesia,
    ];    // The TMs, without the HMs.
    private static readonly HashSet<ushort> TechnicalMachines = [.. Enumerable.Range(328, 92).Concat(Enumerable.Range(618, 3)).Concat(Enumerable.Range(690, 5)).Concat(Enumerable.Range(1024, 100)).Select(item => (ushort)item)];

    // Abilities that decide the form of who has them, or without which it is lost (Shedinja): nobody changes them by chance.
    private static readonly HashSet<int> Vital = [25, 59, 121, 122, 161, 176, 197, 208, 209, 210, 211, 213, 225, 241, 248, 258, 266, 267, 278, 279, 304, 305, 306];
    // Attack: only for who uses it.
    private static readonly (int Ability, string About, bool Attack)[] Stars =
    [
        (37, "Su Ataque vale el doble.", true), (3, "Su Velocidad sube en cada turno.", false), (91, "Sus ataques de su propio tipo pegan mucho más.", false),
        (144, "Recupera un tercio de los PS al retirarse.", false), (22, "Baja el Ataque del rival al salir.", false), (136, "Con todos los PS, recibe la mitad de daño.", false),
        (168, "Se vuelve del tipo del ataque que usa.", false), (98, "Solo le dañan los ataques directos.", false), (26, "Los ataques de Tierra no le dan.", false),
    ];
    private static readonly (int Ability, string About)[] Heavy =
        [(112, "Al salir, cinco turnos con la mitad de Ataque y Velocidad."), (54, "Solo ataca un turno de cada dos."), (129, "Con media vida o menos, ataca a la mitad.")];
    private static readonly (int Ability, string About)[] Dull =
        [(86, "Todo lo que le suban o le bajen cuenta el doble."), (103, "Lo que lleva equipado no le hace efecto."), (100, "Ataca siempre después que los demás.")];

    private readonly string statePath, sidecar;
    private readonly List<(ushort Item, int Move)> machines = [];
    private readonly List<int> eggs = []; // Lines that nobody else has in the variant; none in those from before 0.3.126.
    private State state;
    private readonly AzaharMegaStones? megaStones;

    // Someone who cannot fight until the player has Until badges (Forever: died in the wheel).
    public sealed record Rest(uint Constant, uint Pid, int Species, string Name, int Until)
    {
        [System.Text.Json.Serialization.JsonIgnore] public bool Dead => Until >= Forever;
    }

    // Spun, Dealt and Rotated: time of play, in seconds, when each thing was done. Null: pending. Resting: who left with the change
    // of team; Out: who the wheel took away; Fallen: who the card took away. Cap: what the card adds to the level cap of this badge.
    // Omens: what the card leaves for the cards of the next badge. Pardoned: whoever could not fight until then and now can.
    private sealed record Medal(int Number, int Seed, GymPrize? Prize = null, int? Spun = null, int? Rotated = null, List<Rest>? Resting = null, List<Rest>? Out = null,
        int? Dealt = null, List<Rest>? Fallen = null, int Cap = 0, List<GymPrize>? Omens = null, List<Rest>? Pardoned = null);
    private sealed record State(uint Trainer = 0, List<Medal>? Medals = null);

    public bool Rotation { get; private init; }
    // Those of the boxes that another rule would send back: the rotation does not offer them.
    internal Func<AzaharGymSave, PK6, bool>? Barred { get; set; }
    public bool Wheel { get; private init; }
    public bool Cards { get; private init; }

    private AzaharGymRun(string romPath)
    {
        sidecar = SidecarPath(romPath);
        statePath = Path.Combine(Path.GetDirectoryName(romPath)!, Path.GetFileNameWithoutExtension(romPath) + " - Gimnasios.json");
        state = Read(statePath);
        megaStones = AzaharMegaStones.Load(romPath);
    }

    public static string SidecarPath(string romPath) =>
        Path.Combine(Path.GetDirectoryName(romPath)!, Path.GetFileNameWithoutExtension(romPath) + " - Gimnasios.txt");

    public static AzaharGymRun? Load(string romPath)
    {
        if (!File.Exists(SidecarPath(romPath))) return null;
        var lines = File.ReadAllLines(SidecarPath(romPath)).Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToList();
        var run = new AzaharGymRun(romPath) { Rotation = lines.Any(line => line is ["rotatorio"]), Wheel = lines.Any(line => line is ["ruleta"]),
            Cards = lines.Any(line => line is ["cartas"]), Hisui = PokemonGames.IsArceus(romPath) };
        foreach (var line in lines)
            if (line is ["mt", var item, var move] && ushort.TryParse(item, NumberStyles.None, CultureInfo.InvariantCulture, out var number) &&
                int.TryParse(move, NumberStyles.None, CultureInfo.InvariantCulture, out var taught)) run.machines.Add((number, taught));
            else if (line is ["huevo", var species] && int.TryParse(species, NumberStyles.None, CultureInfo.InvariantCulture, out var egg)) run.eggs.Add(egg);
        return run.Rotation || run.Wheel || run.Cards ? run : null;
    }

    // The randomizer only writes the TMs worth winning, and any can be lost: the name of the rest is read from the variant.
    public static bool NeedsNames(string romPath)
    {
        if (!File.Exists(SidecarPath(romPath)) || PokemonGames.IsArceus(romPath)) return false;
        var lines = File.ReadAllLines(SidecarPath(romPath)).Select(line => line.Trim()).ToList();
        return lines.Any(line => line is "ruleta" or "cartas") && !lines.Any(line => line.StartsWith("otra ", StringComparison.Ordinal));
    }

    public static void AddNames(string romPath, IEnumerable<(int Number, int Move)> machines)
    {
        var path = SidecarPath(romPath);
        var lines = File.ReadAllLines(path).ToList();
        lines.AddRange(machines.Select(machine => string.Create(CultureInfo.InvariantCulture, $"otra {MachineItem(machine.Number)} {machine.Move}")));
        File.WriteAllLines(path + ".tmp", lines);
        File.Move(path + ".tmp", path, overwrite: true);
    }

    // As in DiyPokemonGyms3ds.java. Only Boundless goes beyond the 100.
    private static int MachineItem(int number) => number <= 92 ? 327 + number : number <= 95 ? 525 + number : number <= 100 ? 594 + number : 928 + number;

    // Read when it is needed: the names may arrive once the game is running. Zero if it is not known.
    private int Taught(ushort item)
    {
        if (machines.FirstOrDefault(machine => machine.Item == item).Move is > 0 and var move) return move;
        try
        {
            foreach (var line in File.ReadLines(sidecar))
                if (line.Split(' ', StringSplitOptions.RemoveEmptyEntries) is ["otra", var number, var taught] && number == item.ToString(CultureInfo.InvariantCulture) &&
                    int.TryParse(taught, NumberStyles.None, CultureInfo.InvariantCulture, out var found)) return found;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        return 0;
    }

    // How much a card has moved the level cap of the player with these badges.
    public static int CapChange(string? romPath, int badges)
    {
        try { return romPath is null ? 0 : Load(romPath)?.CapChange(badges) ?? 0; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return 0; }
    }

    public int CapChange(int badges) => Medals.FirstOrDefault(medal => medal.Number == badges && medal.Dealt is not null)?.Cap ?? 0;

    // A damaged file is not a reason to stop following the game: the run starts to be noted again.
    private static State Read(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<State>(File.ReadAllText(path)) ?? new State() : new State();
        }
        catch (JsonException)
        {
            return new State();
        }
    }

    private List<Medal> Medals => state.Medals ?? [];

    private void Save(State next)
    {
        state = next;
        var temporary = statePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(state));
        File.Move(temporary, statePath, overwrite: true);
    }

    private void Change(int number, Func<Medal, Medal> change) =>
        Save(state with { Medals = [.. Medals.Select(medal => medal.Number == number ? change(medal) : medal)] });

    // Each time the game is seen: who plays, with how many badges and for how long. Another player is a new run; the badges
    // it already had when it was first seen bring nothing.
    public void Observe(uint trainer, int badges, int played)
    {
        var next = state;
        if (next.Medals is null || next.Trainer != trainer)
            next = new State(trainer, [.. Enumerable.Range(1, badges).Select(number => new Medal(number, 0, null, 0, 0, Dealt: 0))]);
        var medals = next.Medals!.Select(medal =>
        {
            bool lost = medal.Number > badges;
            if (medal.Spun is int spun && (lost || spun > played)) medal = medal with { Spun = null, Out = null };
            if (medal.Dealt is int dealt && (lost || dealt > played)) medal = medal with { Dealt = null, Fallen = null, Cap = 0, Omens = null, Pardoned = null };
            if (medal.Rotated is int rotated && (lost || rotated > played)) medal = medal with { Rotated = null, Resting = null };
            return medal;
        }).ToList();
        for (int number = 1; number <= badges; number++)
            if (medals.All(medal => medal.Number != number)) medals.Add(new Medal(number, Random.Shared.Next()));
        if (next == state && medals.SequenceEqual(next.Medals!)) return;
        Save(next with { Medals = medals });
    }

    // The first badge that still has something to bring.
    public int? Pending(int badges) => Medals.Where(medal => medal.Number <= badges && (NeedsSpin(medal) || NeedsCard(medal) || NeedsRotation(medal)))
        .Select(medal => (int?)medal.Number).Min();

    private bool NeedsSpin(Medal medal) => Wheel && medal.Spun is null;
    private bool NeedsCard(Medal medal) => Cards && medal.Dealt is null && !Omened(medal.Number, GymPrize.NoCards);
    private bool NeedsRotation(Medal medal) => Rotation && medal.Rotated is null;
    public bool NeedsSpin(int number) => NeedsSpin(Of(number));
    public bool NeedsCard(int number) => NeedsCard(Of(number));
    public bool NeedsRotation(int number) => NeedsRotation(Of(number));

    // Whether the card of the badge before left this for the cards of this one.
    private bool Omened(int number, GymPrize omen) => Medals.Any(medal => medal.Number == number - 1 && medal.Omens?.Contains(omen) == true);

    private Medal Of(int number) => Medals.First(medal => medal.Number == number);

    // Who cannot fight with these badges. After the League only the dead are left.
    public IReadOnlyList<Rest> Resting(int badges, bool champion = false) =>
        [.. Medals.SelectMany(medal => (medal.Resting ?? []).Concat(Hurt(medal))).Where(rest => rest.Dead || !champion && badges < rest.Until)];

    // Those the wheel and the card took away, but for the ones discharged later.
    private IEnumerable<Rest> Hurt(Medal medal) => (medal.Out ?? []).Concat(medal.Fallen ?? [])
        .Where(rest => rest.Dead || !Medals.Any(later => later.Number >= medal.Number && later.Pardoned?.Any(one => one.Constant == rest.Constant && one.Pid == rest.Pid) == true));

    // Alive, but unable to fight with these badges. Those who left with the change of team are not among them.
    private List<Rest> Wounded(int badges) => [.. Medals.SelectMany(Hurt).Where(rest => !rest.Dead && badges < rest.Until)];

    public bool AnyResting(IEnumerable<PK6> team, int badges, bool champion)
    {
        var resting = Resting(badges, champion);
        return team.Any(member => resting.Any(rest => Same(rest, member)));
    }

    private static bool Same(Rest rest, PK6 pokemon) => rest.Constant == pokemon.EncryptionConstant && rest.Pid == pokemon.PID;

    public static string Name(PK6 pokemon) => pokemon.IsEgg ? "Huevo" : pokemon.IsNicknamed && pokemon.Nickname.Length > 0
        ? pokemon.Nickname : SpeciesOf(pokemon.Species);

    private static string SpeciesOf(int species) => PKHeX.Core.SpeciesName.GetSpeciesName((ushort)species, (int)LanguageID.Spanish);

    // --- The wheel ---

    public sealed record Slice(GymPrize Prize, string Name, bool Good, int Weight);

    // Those of the team this can happen to, but one. In a fixed order, so that moving them in the team does not change who it is.
    private static List<(int Slot, PK6 Pokemon)> Targets(GymPrize prize, AzaharGymSave save, IReadOnlyCollection<uint> except)
    {
        var fighters = Enumerable.Range(0, save.Party.Count).Select(slot => (Slot: slot, Pokemon: save.Member(slot))).Where(one => !one.Pokemon.IsEgg).ToList();
        // More than one, and one of them would be left standing.
        int standing = fighters.Count(one => one.Pokemon.Stat_HPCurrent > 0);
        bool spare = fighters.Count > 1 && standing > 1;
        Func<PK6, bool> can = prize switch
        {
            GymPrize.Death or GymPrize.BestDeath or GymPrize.Massacre or GymPrize.DeathPick => _ => spare,
            GymPrize.TwinDeath => _ => standing > 2,
            GymPrize.DeathInjury => member => standing > 2 && member.Stat_HPCurrent > 0,
            GymPrize.Injury or GymPrize.LongInjury => member => spare && member.Stat_HPCurrent > 0,
            GymPrize.TripleInjury => member => standing > 3 && member.Stat_HPCurrent > 0,
            GymPrize.TwinInjury or GymPrize.TwinLongInjury or GymPrize.TwinExile => member => standing > 2 && member.Stat_HPCurrent > 0,
            GymPrize.BadNature or GymPrize.TwinBadNature or GymPrize.TeamBadNature => member => member.Nature != save.WorstNature(member),
            GymPrize.Nature or GymPrize.TwinNature or GymPrize.TeamNature or GymPrize.NaturePick => member => member.Nature != save.BestNature(member),
            GymPrize.BadGenes or GymPrize.TwinBadGenes or GymPrize.TeamBadGenes => HasGenes,
            GymPrize.Genes or GymPrize.TwinGenes or GymPrize.TeamGenes or GymPrize.Elite or GymPrize.TwinElite or GymPrize.TeamElite or GymPrize.ElitePick => member => member.IVTotal < 186,
            GymPrize.Theft or GymPrize.TwinTheft or GymPrize.TeamTheft => CanLoseItem,
            // Whoever already has the best nature would lose with the change.
            GymPrize.Bulk or GymPrize.TwinBulk => member => member.Nature != save.BestNature(member) && member.Nature != save.WallNature(member),
            GymPrize.Swift or GymPrize.TwinSwift => member => member.Nature != save.BestNature(member) && member.Nature != save.SwiftNature(member),
            GymPrize.Might => member => member.Nature != save.BestNature(member) && member.Nature != save.StrongNature(member),
            GymPrize.Weaken or GymPrize.TwinWeaken => member => (save.Physical(member) ? member.IV_ATK : member.IV_SPA) > 5 && member.Nature != save.WorstNature(member),
            GymPrize.Fragile or GymPrize.TwinFragile => member => member.IV_HP + member.IV_DEF + member.IV_SPD > 15 && member.Nature != save.WorstNature(member) && member.Nature != save.FragileNature(member),
            GymPrize.Slow or GymPrize.TwinSlow or GymPrize.TeamSlow => member => member.Nature != save.SlowNature(member),
            GymPrize.Wreck or GymPrize.TwinWreck or GymPrize.TeamRuin or GymPrize.BestWreck => member => HasGenes(member) && member.Nature != save.WorstNature(member),
            GymPrize.FullPp or GymPrize.TeamPp => member => new[] { (member.Move1, member.Move1_PPUps), (member.Move2, member.Move2_PPUps), (member.Move3, member.Move3_PPUps), (member.Move4, member.Move4_PPUps) }
                .Count(move => move.Item1 != 0 && move.Item2 < 3) > 1,
            GymPrize.StarAbility or GymPrize.TwinStar or GymPrize.Legend or GymPrize.StarPick => member => save.AbilityOf(member) is var own && !Vital.Contains(own) && Stars.All(star => star.Ability != own),
            GymPrize.HeavyAbility or GymPrize.DullAbility or GymPrize.TwinHeavy or GymPrize.TwinDull or GymPrize.TeamHeavy or GymPrize.BestHeavy => member => save.AbilityOf(member) is var own && !Vital.Contains(own) && Heavy.Concat(Dull).All(one => one.Ability != own),
            GymPrize.Amnesia => member => Moves(member).Count > 1,
            GymPrize.PpLost => member => member.Move1_PPUps + member.Move2_PPUps + member.Move3_PPUps + member.Move4_PPUps > 0,
            GymPrize.Swapped => member => !Bound.Contains(member.Species),
            GymPrize.SillyName => _ => true,
            _ => _ => false,
        };
        return [.. fighters.Where(one => can(one.Pokemon) && !except.Contains(one.Pokemon.EncryptionConstant)).OrderBy(one => one.Pokemon.EncryptionConstant)];
    }

    // The one with the highest level. Null: the team would be left with nobody.
    private static (int Slot, PK6 Pokemon)? Best(AzaharGymSave save) =>
        Targets(GymPrize.BestDeath, save, []) is { Count: > 0 } all ? all.MaxBy(one => save.Level(one.Pokemon)) : null;

    // The same one, if this can happen to it.
    private static (int Slot, PK6 Pokemon)? BestFor(GymPrize prize, AzaharGymSave save, IReadOnlyCollection<uint> except)
    {
        var all = save.Members.Where(one => !one.IsEgg).OrderBy(one => one.EncryptionConstant).ToList();
        if (all.Count == 0) return null;
        uint first = all.MaxBy(save.Level)!.EncryptionConstant;
        return Targets(prize, save, except).Where(one => one.Pokemon.EncryptionConstant == first).Select(one => ((int, PK6)?)one).FirstOrDefault();
    }

    // Among whom the player chooses who dies.
    private static List<(int Slot, PK6 Pokemon)> Doomed(AzaharGymSave save, IReadOnlyCollection<uint> except) =>
        [.. Targets(GymPrize.DeathPick, save, except).OrderByDescending(one => save.Level(one.Pokemon)).ThenBy(one => one.Pokemon.EncryptionConstant).Take(3)];

    internal static List<int> Moves(PK6 pokemon) => [.. new int[] { pokemon.Move1, pokemon.Move2, pokemon.Move3, pokemon.Move4 }.Where(move => move != 0)];

    // Those of the boxes that would be missed: the ones with the highest level.
    private static List<AzaharGymSave.Stored> Missed(AzaharGymSave save, IReadOnlyCollection<uint> except) =>
        [.. save.Boxed().Where(stored => !stored.Pokemon.IsEgg && !except.Contains(stored.Pokemon.EncryptionConstant))
            .OrderByDescending(stored => save.Level(stored.Pokemon)).ThenBy(stored => stored.Pokemon.EncryptionConstant).Take(6)];

    // Of those, the ones that can still get better.
    private static List<AzaharGymSave.Stored> Improvable(AzaharGymSave save, IReadOnlyCollection<uint> except) => [.. Missed(save, except).Where(stored => stored.Pokemon.IVTotal < 186)];

    private static int Count(AzaharGymSave save, IEnumerable<ushort> items) => items.Sum(save.Has);

    // The TMs worth winning that are not in the bag.
    private List<(ushort Item, int Move)> Missing(AzaharGymSave save) => [.. machines.Where(machine => save.Has(machine.Item) == 0).DistinctBy(machine => machine.Item)];

    // Those in the bag, whose move is known.
    private List<(ushort Item, int Move)> Owned(AzaharGymSave save) => [.. TechnicalMachines.Order().Where(machine => save.Has(machine) > 0).Select(machine => (machine, Taught(machine))).Where(one => one.Item2 > 0)];

    // Somebody of the team who does not know one of them.
    private static List<(int Slot, PK6 Pokemon)> Pupils(AzaharGymSave save, IReadOnlyList<(ushort Item, int Move)> owned) =>
        [.. Everyone(save).Where(one => owned.Any(machine => !Moves(one.Pokemon).Contains(machine.Move)))];

    private static List<(int Slot, PK6 Pokemon)> Everyone(AzaharGymSave save) => [.. Enumerable.Range(0, save.Party.Count).Select(slot => (slot, save.Member(slot))).Where(one => !one.Item2.IsEgg)];

    private static bool Hides(AzaharGymSave save, int species) => save.Natural(new PK6 { Species = (ushort)species }).Any(one => one.Number == 4);

    // Until the next badge, the cap of the one before, with what a card did to it.
    private int Frozen(int number, IReadOnlyList<int> caps) => Math.Max(caps[number - 1], caps[number - 1] + CapChange(number - 1));

    // Nothing that could not be given or taken. Caps: the ones of the variant, if it has them.
    private bool Possible(GymPrize prize, int number, AzaharGymSave save, IReadOnlyCollection<uint> except, IReadOnlyList<int>? caps = null) => !(save.Hisui && NotInHisui.Contains(prize)) && prize switch
    {
        GymPrize.MasterBall => save.RoomFor(1),
        GymPrize.PpMax => save.RoomFor(53),
        GymPrize.Power => true,
        GymPrize.Money => !save.Rich,
        GymPrize.HalfMoney => save.Money >= 1000,
        GymPrize.Machine => machines.Any(machine => save.Has(machine.Item) == 0),
        GymPrize.TwinMachines => machines.Where(machine => save.Has(machine.Item) == 0).DistinctBy(machine => machine.Item).Count() > 1,
        GymPrize.TwinPower => Powers(save).Count(save.RoomFor) > 1,
        GymPrize.Balls => save.RoomFor(UltraBall(save)),
        GymPrize.Remedies => save.RoomFor(23),
        GymPrize.Stones => EvolutionStones.Count(save.RoomFor) > 2,
        GymPrize.Friendship => save.Members.Any(member => !member.IsEgg && member.CurrentFriendship < 200),
        GymPrize.PickAbility or GymPrize.AbilityCapsule or GymPrize.AbilityPatch => Abilities(save, prize).Count > 0,
        GymPrize.PerfectRevive => save.Room() is not null && save.Dead().Any(),
        // With only one there is nothing to choose.
        GymPrize.RevivePick => save.Room() is not null && save.Dead().Take(2).Count() == 2,
        GymPrize.TwinPseudo => save.Gaps().Take(2).Count() == 2,
        GymPrize.FourPower => Powers(save).Count(save.RoomFor) > 3,
        GymPrize.PowerPick => Powers(save).Count(save.RoomFor) > 1,
        GymPrize.MachinePick => Missing(save).Count > 1,
        GymPrize.TwinPatch => Abilities(save, prize).Count > 1,
        GymPrize.Impossible => Owned(save) is { Count: > 0 } owned && Pupils(save, owned).Count > 0,
        GymPrize.EggPick => save.Room() is not null,
        GymPrize.HiddenEgg => save.Room() is not null && Enumerable.Range(1, save.LastSpecies).Any(species => Hides(save, species)),
        GymPrize.Discharge => Wounded(number).Count > 0,
        GymPrize.TripleBox => Improvable(save, except).Count > 2,
        GymPrize.TypeItems => TypeBoosters.Count(save.RoomFor) > 2,
        GymPrize.BattleItems => BattleBoosters(save).All(save.RoomFor),
        GymPrize.ResistBerries => ShieldBerries.Count(save.RoomFor) > 4,
        // After the last badge there are no more cards.
        GymPrize.Shield or GymPrize.BigHand or GymPrize.Curse or GymPrize.NoCards or GymPrize.Forced => Cards && number < 8,
        GymPrize.TwinExile => number + RestBadges <= 8 && save.Gaps().Take(2).Count() == 2 && Targets(prize, save, except).Count > 1,
        GymPrize.TripleInjury => save.Gaps().Take(3).Count() == 3 && Targets(prize, save, except).Count > 2,
        GymPrize.Massacre => save.Graves(3) && Targets(prize, save, except).Count > 0 && Missed(save, except).Count > 1,
        GymPrize.TripleBoxDeath => save.Graves(3) && Missed(save, except).Count > 2,
        GymPrize.DeathPick => save.Grave() is not null && Doomed(save, except).Count > 2,
        GymPrize.TeamHeavy => Targets(prize, save, except).Count > 2,
        GymPrize.BestWreck or GymPrize.BestHeavy => BestFor(prize, save, except) is not null,
        // With less, there is the card that lowers it.
        GymPrize.FrozenCap => caps is not null && number < 8 && caps[number] - Frozen(number, caps) > CapStep,
        GymPrize.TwinWeaken or GymPrize.TwinFragile => Targets(prize, save, except).Count > 1,
        GymPrize.HalfMachines => TechnicalMachines.Count(machine => save.Has(machine) > 0) > 3,
        GymPrize.StonesLost => Count(save, EvolutionStones) > 0,
        GymPrize.Spared => false,
        GymPrize.Ruin => save.Money >= 3000,
        GymPrize.Training or GymPrize.Untrain => false,
        GymPrize.BoxElite => Improvable(save, except).Count > 0,
        GymPrize.MastersLost => save.Has(1) > 0,
        GymPrize.BallsLost => Count(save, Balls(save)) >= 5,
        GymPrize.RemediesLost => Count(save, Remedies(save)) >= 5,
        GymPrize.MachineLost => TechnicalMachines.Any(machine => save.Has(machine) > 0),
        GymPrize.BoxDeath => save.Grave() is not null && Missed(save, except).Count > 0,
        GymPrize.TwinInjury => save.Gaps().Take(2).Count() == 2 && Targets(prize, save, except).Count > 1,
        // With more badges it would be until the League, as the other one.
        GymPrize.LongInjury => number + RestBadges <= 8 && save.Room() is not null && Targets(prize, save, except).Count > 0,
        GymPrize.TwinGenes or GymPrize.TwinBadNature or GymPrize.TwinTheft or GymPrize.TwinWreck or GymPrize.TwinElite or GymPrize.TwinStar or GymPrize.TwinBulk or GymPrize.TwinSwift or
            GymPrize.TwinNature or GymPrize.TwinHeavy or GymPrize.TwinBadGenes or GymPrize.TwinSlow or GymPrize.TwinDull => Targets(prize, save, except).Count > 1,
        // For one or two there are others.
        GymPrize.TeamGenes or GymPrize.TeamNature or GymPrize.TeamElite or GymPrize.TeamPp or GymPrize.TeamBadGenes or GymPrize.TeamBadNature or GymPrize.TeamTheft or GymPrize.TeamRuin or GymPrize.TeamSlow =>
            Targets(prize, save, except).Count > 2,
        GymPrize.TripleBall => save.RoomFor(1),
        GymPrize.Treasure => save.RoomFor(1) && Possible(GymPrize.TwinMachines, number, save, except) && Possible(GymPrize.TwinPower, number, save, except),
        GymPrize.TripleMachines => machines.Where(machine => save.Has(machine.Item) == 0).DistinctBy(machine => machine.Item).Count() > 2,
        GymPrize.TripleEggs => save.Gaps().Take(3).Count() == 3,
        GymPrize.TwinGoldenEgg => save.Gaps().Take(2).Count() == 2,
        // In the other two its number, which makes it shiny, is made again when it is written.
        GymPrize.ShinyEgg => save.Room() is not null && !save.Platinum && !save.Boundless,
        GymPrize.SpecialBalls => BestBalls(save).All(save.RoomFor),
        GymPrize.Berries => save.RoomFor(Sitrus) && save.RoomFor(Lum),
        GymPrize.Repels => save.RoomFor(MaxRepel(save)),
        GymPrize.Elixirs => save.RoomFor(MaxElixir),
        GymPrize.DeathInjury => save.Graves(2) && save.Gaps().Take(2).Count() == 2 && Targets(prize, save, except).Count > 1,
        // Something of each: with less there are others.
        GymPrize.Sack => save.Money >= 3000 && TechnicalMachines.Any(machine => save.Has(machine) > 0) && save.Members.Any(CanLoseItem) && Count(save, Balls(save)) + Count(save, Remedies(save)) >= 5,
        // With more badges it would be the same as the short one.
        GymPrize.BestExile or GymPrize.BestInjury => (prize == GymPrize.BestInjury || number + RestBadges <= 8) && save.Room() is not null && Best(save) is { } first && !except.Contains(first.Pokemon.EncryptionConstant),
        GymPrize.Toll => save.Money >= 1000,
        GymPrize.BerriesLost => Count(save, Berries(save)) >= 5,
        GymPrize.HalfSupplies => Count(save, Balls(save)) >= 4 && Count(save, Remedies(save)) >= 4,
        GymPrize.Fortune => !save.Rich,
        GymPrize.PseudoEgg => save.Room() is not null,
        GymPrize.TwinEggs => save.Gaps().Take(2).Count() == 2,
        GymPrize.TwinRevive => save.Gaps().Take(2).Count() == 2 && save.Dead().Take(2).Count() == 2,
        GymPrize.TwinDeath => save.Graves(2) && Targets(prize, save, except).Count > 1,
        GymPrize.BestDeath => save.Grave() is not null && Best(save) is { } best && !except.Contains(best.Pokemon.EncryptionConstant),
        GymPrize.TwinBoxDeath => save.Graves(2) && Missed(save, except).Count > 1,
        GymPrize.TwinLongInjury => number + RestBadges <= 8 && save.Gaps().Take(2).Count() == 2 && Targets(prize, save, except).Count > 1,
        GymPrize.MachinesLost => TechnicalMachines.Count(machine => save.Has(machine) > 0) > 2,
        GymPrize.Plunder => save.Money >= 3000 && (Count(save, Balls(save)) >= 5 || Count(save, Remedies(save)) >= 5),
        GymPrize.Hated => save.Members.Any(member => !member.IsEgg && member.CurrentFriendship >= 100),
        GymPrize.Egg or GymPrize.GoldenEgg => save.Room() is not null,
        GymPrize.Revive => save.Room() is not null && save.Dead().Any(),
        GymPrize.Death => save.Grave() is not null && Targets(prize, save, except).Count > 0,
        GymPrize.Injury => save.Room() is not null && Targets(prize, save, except).Count > 0,
        GymPrize.Relief => NeedsRotation(number) && Resting(number) is var resting &&
            save.Boxed().Any(stored => !stored.Pokemon.IsEgg && Barred?.Invoke(save, stored.Pokemon) != true && !resting.Any(rest => Same(rest, stored.Pokemon))),
        // The last one has no leader ahead, and it never goes below the one before.
        GymPrize.HigherCap or GymPrize.HighestCap => caps is not null && number < 8 && caps[number] + Step(prize) <= 100,
        GymPrize.LowerCap or GymPrize.LowestCap => caps is not null && number < 8 && caps[number] + Step(prize) >= caps[number - 1],
        _ => Targets(prize, save, except).Count > 0,
    };

    // What the wheel can bring now.
    public IReadOnlyList<Slice> Slices(int number, AzaharGymSave save)
    {
        var slices = new List<Slice>();
        void Add(GymPrize prize, string name, bool good, int weight) { if (Possible(prize, number, save, [])) slices.Add(new Slice(prize, Words(name), good, weight)); }
        // Nothing that Rare Candies or a Pokémon Center could give or undo.
        Add(GymPrize.MasterBall, "Master Ball", true, 1);
        Add(GymPrize.Death, "Muere uno", false, 2);
        Add(GymPrize.Egg, "Huevo", true, 3);
        Add(GymPrize.HalfMoney, "Medio dinero", false, 2);
        Add(GymPrize.Machine, "MT útil", true, 3);
        Add(GymPrize.BadNature, "Naturaleza pésima", false, 2);
        Add(GymPrize.Power, "Objeto potente", true, 3);
        Add(GymPrize.Injury, "Lesión", false, 2);
        Add(GymPrize.Revive, "Resurrección", true, 2);
        Add(GymPrize.Nature, "Naturaleza ideal", true, 2);
        Add(GymPrize.BadGenes, "Genes nulos", false, 2);
        Add(GymPrize.Genes, "Genes perfectos", true, 2);
        Add(GymPrize.PpMax, "PP Máximos", true, 1);
        Add(GymPrize.Theft, "Robo", false, 2);
        Add(GymPrize.StarAbility, "Gran habilidad", true, 1);
        Add(GymPrize.Money, "Dinero", true, 2);
        Add(GymPrize.Relief, "Sin cambios", true, 2);
        return slices;
    }

    private static bool HasGenes(PK6 pokemon) => pokemon.IVTotal > 30;
    private static bool CanLoseItem(PK6 pokemon) => pokemon.HeldItem != 0 && !Bound.Contains(pokemon.Species);

    // The player decides whether it turns. Pass: they can still say no.
    public sealed record Offer(int Number, IReadOnlyList<Slice> Slices, bool Pass);

    // Once it has turned there is no way back: loading a save from before does not get rid of what came out.
    public bool CanPass(int number) => Of(number).Prize is null;

    public void Pass(int number, int played) => Change(number, medal => medal with { Spun = played, Out = null });

    // Where it stops: decided once for each badge and kept, unless it is no longer possible.
    public Slice Draw(int number, IReadOnlyList<Slice> slices)
    {
        var medal = Of(number);
        if (medal.Prize is { } prize && slices.FirstOrDefault(slice => slice.Prize == prize) is { } kept) return kept;
        double roll = new Random(medal.Seed).NextDouble() * slices.Sum(slice => slice.Weight);
        var chosen = slices[^1];
        foreach (var slice in slices)
        {
            roll -= slice.Weight;
            if (roll < 0) { chosen = slice; break; }
        }
        Change(number, current => current with { Prize = chosen.Prize });
        return chosen;
    }

    // Written as something that happens, because the cards say it before it does. Species 0: nobody to show. Egg: shown as one, without saying which. Target: whose it is, by its encryption constant. Other and Third: the rest, when it happens to two or three. Cap: what it adds to the level cap, when it is not always the same.
    public sealed record Outcome(string Title, string Detail, bool Good, int Species = 0, bool Egg = false, Rest? Out = null, PK6? Revived = null, uint Target = 0, Second? Other = null, Second? Third = null, int Cap = 0);
    public sealed record Second(int Species, uint Target, Rest? Out = null, PK6? Revived = null);

    // What comes after the wheel: back to the game, choosing the team or the wheel of the next badge.
    public enum Next { Game, Cards, Team, Medal }

    public sealed record Spin(int Number, IReadOnlyList<Slice> Slices, Slice Chosen, Outcome Outcome, Next Next);

    // Hisui has neither Gym Badges nor eggs, and what is won waits in the trunk of the camps.
    private static readonly (string Said, string Here)[] HisuiWords =
    [
        ("Llévalos en el equipo: se abren enseguida y salen al nivel", "Están al nivel"), ("Llévalo en el equipo: se abre enseguida y sale al nivel", "Está al nivel"), ("y salen al nivel", "al nivel"), ("y sale al nivel", "al nivel"), ("De él sale un Pokémon shiny, al nivel", "Es shiny, al nivel"),
        ("Sale al nivel", "Está al nivel"),
        ("Un Huevo de ", ""), ("Huevos", "Pokémon"), ("¿Qué Huevo te quedas?", "¿Qué Pokémon te quedas?"), ("Huevo", "Pokémon"),
        ("Van a tu mochila", "Te esperan en el baúl de los campamentos"), ("Va a tu mochila", "Te espera en el baúl de los campamentos"), ("de la mochila", "de la mochila y del baúl"),
        ("Todas las que tienes en la mochila", "Todas las que tienes, en la mochila y en el baúl"), ("Para cruzar cuevas sin que nadie te moleste", "Para explorar sin que nadie te vea"), ("para que las lleve tu equipo", "para curar a tu equipo"),
        ("Las que lleva tu equipo no se tocan.", "Las de la mochila y las del baúl."), ("Solo te quedan las Master Ball, si tienes.", "Las de la mochila y las del baúl."), (" Las Master Ball se quedan.", ""), (" Las Master Ball no se tocan.", ""),
        (" Su objeto vuelve a tu mochila.", ""), (" Sus objetos vuelven a tu mochila.", ""), ("Todos sus IV pasan a 31.", "Todos sus IV pasan a 31: más nivel de esfuerzo de nacimiento."),
        ("quien evoluciona así lo hará al subir de nivel", "quien evoluciona así ya puede hacerlo"), ("hasta que seas Campeón", "hasta que termines la historia"), ("cuando seas Campeón", "cuando termines la historia"), ("(Campeón)", "(final de la historia)"), ("las medallas", "los hitos"), ("Medallas", "Hitos"), ("medallas", "hitos"), ("la próxima medalla", "el próximo hito"),
        ("de la medalla", "del hito"), ("hasta la medalla", "hasta el hito"), ("a la medalla", "al hito"), ("esta medalla", "este hito"), ("Esta medalla", "Este hito"), ("una medalla", "un hito"), ("primera medalla", "primer hito"), ("la medalla", "el hito"), ("la Medalla", "el Hito"), ("Medalla", "Hito"), ("medalla", "hito"),
    ];

    // The same text, as it is said in Leyendas Pokémon: Arceus.
    public static string InHisui(string text) => HisuiWords.Aggregate(text, (now, word) =>
        // Some of the texts come already translated.
        (word.Here.Contains(word.Said, StringComparison.Ordinal) ? now.Replace(word.Here, word.Said, StringComparison.Ordinal) : now).Replace(word.Said, word.Here, StringComparison.Ordinal));
    // Whether the variant is of that game.
    public bool Hisui { get; private init; }
    public string Words(string text) => Hisui ? InHisui(text) : text;
    private static Outcome Told(AzaharGymSave save, Outcome outcome) => save.Hisui ? outcome with { Title = InHisui(outcome.Title), Detail = InHisui(outcome.Detail), Egg = false } : outcome;

    public Outcome Apply(int number, GymPrize prize, AzaharGymSave save, int level, IReadOnlyCollection<uint>? except = null, IReadOnlyList<int>? caps = null, int salt = 0x5A17) =>
        Told(save, Do(number, prize, save, level, except, caps, salt));

    // Does it in the copy of the game. The second random numbers keep who it falls on the same if the badge is won again.
    private Outcome Do(int number, GymPrize prize, AzaharGymSave save, int level, IReadOnlyCollection<uint>? except, IReadOnlyList<int>? caps, int salt)
    {
        except ??= [];
        var random = new Random(Of(number).Seed ^ salt);
        PK6 pokemon;
        int slot;
        (int, PK6) Someone()
        {
            var options = Targets(prize, save, except);
            return options[random.Next(options.Count)];
        }
        // Two, the last of the team first: taking one away does not move the other.
        List<(int Slot, PK6 Pokemon)> Two() => [.. Targets(prize, save, except).OrderBy(_ => random.Next()).Take(2).OrderByDescending(one => one.Slot)];
        List<T> Some<T>(IEnumerable<T> among, int count) => [.. among.OrderBy(_ => random.Next()).Take(count)];
        void Keep(int at, PK6 changed)
        {
            save.SetStats(changed);
            save.SetMember(at, changed);
        }
        Rest Away(PK6 who, int until) => new(who.EncryptionConstant, who.PID, who.Species, Name(who), until);
        // One they do not have yet, if there is any.
        PK6 Hatchling(bool pseudo = false, bool hidden = false) => Lay(save, level, random, pseudo, hidden);
        (int Ability, string About) Star(PK6 who)
        {
            bool attacks = save.Physical(who);
            var options = Stars.Where(one => (attacks || !one.Attack) && one.Ability <= save.LastAbility).ToList();
            var (ability, about, _) = options[random.Next(options.Count)];
            return (ability, about);
        }
        string Lost(PK6 who) => save.Evolves(who) ? " Si evoluciona, la pierde." : "";

        switch (prize)
        {
            case GymPrize.MasterBall:
                save.Give(1);
                return new("Una Master Ball", "Va a tu mochila. Guárdala para quien la merezca.", true);
            case GymPrize.Egg or GymPrize.GoldenEgg:
            {
                var egg = Hatchling();
                var place = save.Room()!;
                if (prize == GymPrize.GoldenEgg)
                {
                    SetGenes(egg, 31);
                    egg.Nature = save.BestNature(egg);
                    save.Store(egg, place);
                    return new("Un Huevo excepcional", $"Genes perfectos y naturaleza ideal. Te espera en «{save.BoxName(place.Box)}» y sale al nivel {level}.", true, egg.Species, Egg: true);
                }
                save.Store(egg, place);
                return new("Un Huevo misterioso", $"Te espera en «{save.BoxName(place.Box)}». Llévalo en el equipo: se abre enseguida y sale al nivel {level}.", true, egg.Species, Egg: true);
            }
            case GymPrize.Machine:
            {
                var options = machines.Where(machine => save.Has(machine.Item) == 0).ToList();
                var (item, move) = options[random.Next(options.Count)];
                save.Give(item);
                return new($"{save.ItemName(item)}: {MoveName(move)}", "La MT va a tu mochila.", true);
            }
            case GymPrize.PpMax:
                save.Give(53, 2);
                return new("2 PP Máximos", "Van a tu mochila.", true);
            case GymPrize.Power:
            {
                var fresh = Powers(save).Where(item => save.Has(item) == 0 && save.RoomFor(item)).ToList();
                var options = fresh.Count > 0 ? fresh : Powers(save).Where(item => !save.Platinum || save.Has(item) > 0).ToList();
                var item = options[random.Next(options.Count)];
                save.Give(item, Amount(save, item));
                if (save.Hisui) return new(PowerName(save, item), $"Va a tu mochila. {HisuiPowers.First(one => one.Item == item).About}", true);
                return new(save.ItemName(item), "Va a tu mochila. Dáselo a quien mejor lo aproveche.", true);
            }
            case GymPrize.Money:
                save.Pay(5000 * number);
                return new($"{5000 * number:N0} ₽".Replace(',', '.'), "Van a tu cartera.", true);
            case GymPrize.Revive:
            {
                var dead = save.Dead().OrderBy(stored => stored.Pokemon.EncryptionConstant).ToList();
                var (from, back) = dead[random.Next(dead.Count)];
                var place = save.Room()!;
                save.Store(back, place);
                save.Clear(from);
                return new($"{Name(back)} vuelve a la vida", $"Sale de Muertos y te espera en «{save.BoxName(place.Box)}».", true, back.Species, Revived: back, Target: back.EncryptionConstant);
            }
            case GymPrize.Genes:
                (slot, pokemon) = Someone();
                SetGenes(pokemon, 31);
                save.SetStats(pokemon);
                save.SetMember(slot, pokemon);
                return new($"Genes perfectos para {Name(pokemon)}", "Todos sus IV pasan a 31.", true, pokemon.Species, Target: pokemon.EncryptionConstant);
            case GymPrize.Nature:
                (slot, pokemon) = Someone();
                pokemon.Nature = save.BestNature(pokemon);
                save.SetStats(pokemon);
                save.SetMember(slot, pokemon);
                return new($"Naturaleza ideal para {Name(pokemon)}", Describe(pokemon.Nature), true, pokemon.Species, Target: pokemon.EncryptionConstant);
            case GymPrize.Relief:
                return new("Esta vez no cambias a nadie", "Sigues con el mismo equipo hasta la próxima medalla.", true);
            case GymPrize.Death:
            {
                (slot, pokemon) = Someone();
                save.Bury(slot);
                return new($"Muere {Name(pokemon)}", (save.HasDeadBox ? "Va a la caja Muertos" : "Va a una caja") + " y no puede volver a luchar." +
                    (pokemon.HeldItem != 0 ? " Su objeto vuelve a tu mochila." : ""), false, pokemon.Species,
                    Out: Away(pokemon, Forever));
            }
            case GymPrize.Injury or GymPrize.LongInjury:
            {
                (slot, pokemon) = Someone();
                bool grave = prize == GymPrize.LongInjury;
                int until = number + (grave ? LongRest : RestBadges);
                var bed = save.Room()!;
                save.Shelve(slot, bed);
                return new($"{Name(pokemon)} se lesiona{(grave ? " de gravedad" : "")}", $"Va a «{save.BoxName(bed.Box)}» y no puede luchar {Back(until)}.", false, pokemon.Species, Out: Away(pokemon, until));
            }
            case GymPrize.BadGenes:
                (slot, pokemon) = Someone();
                SetGenes(pokemon, 0);
                save.SetStats(pokemon);
                save.SetMember(slot, pokemon);
                return new($"{Name(pokemon)} pierde sus genes", "Todos sus IV pasan a 0: baja en todo.", false, pokemon.Species);
            case GymPrize.Theft:
            {
                (slot, pokemon) = Someone();
                var stolen = save.ItemName((ushort)pokemon.HeldItem);
                pokemon.HeldItem = 0;
                save.SetMember(slot, pokemon);
                return new($"Roban a {Name(pokemon)}", $"Pierde lo que lleva, {stolen}, para siempre.", false, pokemon.Species);
            }
            case GymPrize.BadNature:
                (slot, pokemon) = Someone();
                pokemon.Nature = save.WorstNature(pokemon);
                save.SetStats(pokemon);
                save.SetMember(slot, pokemon);
                return new($"Naturaleza pésima para {Name(pokemon)}", Describe(pokemon.Nature), false, pokemon.Species);
            case GymPrize.HigherCap or GymPrize.HighestCap or GymPrize.LowerCap or GymPrize.LowestCap:
            {
                int step = Step(prize), cap = caps![number], now = cap + step;
                bool more = step > 0;
                return new($"Tu tope de nivel {(more ? "sube" : "baja")} {Math.Abs(step)}", $"Hasta la medalla {number + 1}, tu equipo {(more ? "puede llegar" : "solo puede llegar")} al nivel {now} en vez del {cap}.", more);
            }
            case GymPrize.StarAbility:
            {
                (slot, pokemon) = Someone();
                var (ability, about) = Star(pokemon);
                save.SetAbility(pokemon, ability);
                save.SetMember(slot, pokemon);
                return new($"{Name(pokemon)} consigue {save.AbilityName(ability)}", about + Lost(pokemon), true, pokemon.Species, Target: pokemon.EncryptionConstant);
            }
            case GymPrize.HeavyAbility or GymPrize.DullAbility or GymPrize.BestHeavy:
            {
                (slot, pokemon) = prize == GymPrize.BestHeavy ? BestFor(prize, save, except)!.Value : Someone();
                var options = prize != GymPrize.DullAbility ? [.. Heavy.Where(one => one.Ability <= save.LastAbility)] : Dull;
                var (ability, about) = options[random.Next(options.Length)];
                save.SetAbility(pokemon, ability);
                save.SetMember(slot, pokemon);
                return new($"{Name(pokemon)} pasa a tener {save.AbilityName(ability)}", about + Lost(pokemon), false, pokemon.Species, Target: pokemon.EncryptionConstant);
            }
            case GymPrize.PickAbility:
                return new("Eliges una habilidad", "Para uno de tu equipo, entre las de su especie. Ves todas las opciones antes de decidir.", true);
            case GymPrize.AbilityCapsule:
                return new("Una Cápsula Habilidad", "Eliges a uno de tu equipo y cambia a otra habilidad normal de su especie.", true);
            case GymPrize.AbilityPatch:
                return new("Un Parche Habilidad", "Eliges a uno de tu equipo y consigue la habilidad oculta de su especie.", true);
            case GymPrize.TwinGenes or GymPrize.TwinBadNature or GymPrize.TwinTheft:
            {
                var two = Two();
                var stolen = string.Join(" y ", two.Select(one => save.ItemName((ushort)one.Pokemon.HeldItem)));
                foreach (var (at, one) in two)
                {
                    if (prize == GymPrize.TwinGenes) SetGenes(one, 31);
                    else if (prize == GymPrize.TwinTheft) one.HeldItem = 0;
                    else one.Nature = save.WorstNature(one);
                    Keep(at, one);
                }
                var (title, detail) = prize switch
                {
                    GymPrize.TwinGenes => ($"Genes perfectos para {Both(two)}", "Todos sus IV pasan a 31."),
                    GymPrize.TwinTheft => ($"Roban a {Both(two)}", $"Pierden para siempre lo que llevan: {stolen}."),
                    _ => ($"Naturaleza pésima para {Both(two)}", "Les baja su mejor ataque para subir el que no usan."),
                };
                return new(title, detail, prize == GymPrize.TwinGenes, two[0].Pokemon.Species, Target: two[0].Pokemon.EncryptionConstant, Other: new(two[1].Pokemon.Species, two[1].Pokemon.EncryptionConstant));
            }
            case GymPrize.Elite or GymPrize.Wreck or GymPrize.BestWreck:
            {
                (slot, pokemon) = prize == GymPrize.BestWreck ? BestFor(prize, save, except)!.Value : Someone();
                bool better = prize == GymPrize.Elite;
                SetGenes(pokemon, better ? 31 : 0);
                pokemon.Nature = better ? save.BestNature(pokemon) : save.WorstNature(pokemon);
                Keep(slot, pokemon);
                return better ? new($"{Name(pokemon)} llega a su mejor versión", "Genes perfectos y la naturaleza que mejor le va.", true, pokemon.Species, Target: pokemon.EncryptionConstant)
                    : new($"{Name(pokemon)}{(prize == GymPrize.BestWreck ? ", tu Pokémon de más nivel," : "")} se echa a perder", "Genes a 0 y la peor naturaleza.", false, pokemon.Species);
            }
            case GymPrize.Swift:
            {
                (slot, pokemon) = Someone();
                pokemon.IV_SPE = 31;
                pokemon.Nature = save.SwiftNature(pokemon);
                Keep(slot, pokemon);
                return new($"{Name(pokemon)} gana mucha Velocidad", "Genes de Velocidad perfectos y una naturaleza que se la sube.", true, pokemon.Species, Target: pokemon.EncryptionConstant);
            }
            case GymPrize.Slow:
                (slot, pokemon) = Someone();
                pokemon.IV_SPE = 0;
                pokemon.Nature = save.SlowNature(pokemon);
                Keep(slot, pokemon);
                return new($"{Name(pokemon)} pierde su Velocidad", "Se queda sin genes de Velocidad y con una naturaleza que se la baja.", false, pokemon.Species);
            case GymPrize.Bulk:
                (slot, pokemon) = Someone();
                (pokemon.IV_HP, pokemon.IV_DEF, pokemon.IV_SPD) = (31, 31, 31);
                pokemon.Nature = save.WallNature(pokemon);
                Keep(slot, pokemon);
                return new($"{Name(pokemon)} se vuelve un muro", "Genes perfectos en PS y defensas, y una naturaleza defensiva.", true, pokemon.Species, Target: pokemon.EncryptionConstant);
            case GymPrize.FullPp:
                (slot, pokemon) = Someone();
                save.RaisePp(pokemon);
                save.SetMember(slot, pokemon);
                return new($"PP al máximo para {Name(pokemon)}", "Todos los movimientos que sabe ahora, como con PP Máximos.", true, pokemon.Species, Target: pokemon.EncryptionConstant);
            case GymPrize.Friendship:
                for (int at = 0; at < save.Party.Count; at++)
                {
                    var one = save.Member(at);
                    if (one.IsEgg) continue;
                    one.CurrentFriendship = 255;
                    Keep(at, one);
                }
                return new("Todo tu equipo te adora", "Amistad al máximo: quien evoluciona así lo hará al subir de nivel.", true);
            case GymPrize.TwinMachines:
            {
                var two = Some(machines.Where(machine => save.Has(machine.Item) == 0).DistinctBy(machine => machine.Item), 2);
                foreach (var (item, _) in two) save.Give(item);
                return new("Dos MT", $"{string.Join(" y ", two.Select(one => $"{save.ItemName(one.Item)} {MoveName(one.Move)}"))}. Van a tu mochila.", true);
            }
            case GymPrize.TwinPower or GymPrize.Stones:
            {
                bool stones = prize == GymPrize.Stones;
                // Those they do not have yet, first.
                var given = Some((stones ? EvolutionStones : Powers(save)).Where(save.RoomFor), 99).OrderBy(item => save.Has(item) > 0).Take(stones ? 3 : 2).ToList();
                foreach (var item in given) save.Give(item, Amount(save, item));
                var names = given.Select(item => PowerName(save, item)).ToList();
                return new(stones ? "3 piedras evolutivas" : "Dos objetos potentes", $"{string.Join(", ", names.SkipLast(1))} y {names[^1]}. Van a tu mochila.", true);
            }
            case GymPrize.Balls:
                save.Give(UltraBall(save), 30);
                return new("30 Ultra Balls", "Van a tu mochila.", true);
            case GymPrize.Remedies:
                save.Give(23, 5);
                return new("5 Restaurar Todo", "Van a tu mochila. Curan todos los PS y cualquier problema de estado.", true);
            case GymPrize.TwinInjury or GymPrize.TwinLongInjury:
            {
                var two = Two();
                bool grave = prize == GymPrize.TwinLongInjury;
                int until = number + (grave ? LongRest : RestBadges);
                foreach (var (at, _) in two) save.Shelve(at, save.Room()!);
                return new($"{Both(two)} se lesionan{(grave ? " de gravedad" : "")}", $"Van a las cajas y no pueden luchar {Back(until)}.", false, two[0].Pokemon.Species, Out: Away(two[0].Pokemon, until),
                    Other: new(two[1].Pokemon.Species, two[1].Pokemon.EncryptionConstant, Away(two[1].Pokemon, until)));
            }
            case GymPrize.BoxDeath:
            {
                var options = Missed(save, except);
                var stored = options[random.Next(options.Count)];
                var (box, who) = (save.BoxName(stored.Place.Box), Name(stored.Pokemon));
                save.Bury(stored);
                return new($"Muere {who}, de tus cajas", $"Estaba en «{box}», al nivel {save.Level(stored.Pokemon)}. No puede volver a luchar.", false, stored.Pokemon.Species, Out: Away(stored.Pokemon, Forever));
            }
            case GymPrize.TripleBall:
                save.Give(1, 3);
                return new("3 Master Ball", "Van a tu mochila. Tres capturas seguras, sea quien sea.", true);
            case GymPrize.Fortune:
                save.Pay(20000 * number);
                return new($"{20000 * number:N0} ₽".Replace(',', '.'), "Una fortuna para tu cartera.", true);
            case GymPrize.PseudoEgg:
            {
                var egg = Hatchling(pseudo: true);
                // Any of those of its species in this variant, also the hidden one: it keeps its place when it evolves.
                var natural = save.Natural(egg);
                if (natural.Count > 0)
                {
                    var (ability, which) = natural[random.Next(natural.Count)];
                    save.SetAbility(egg, ability);
                    egg.AbilityNumber = which;
                }
                SetGenes(egg, 31);
                egg.Nature = save.BestNature(egg);
                var place = save.Room()!;
                save.Store(egg, place);
                return new("Un Huevo pseudolegendario", $"Genes perfectos, naturaleza ideal{(save.Hisui ? "" : " y habilidad al azar")}. Te espera en «{save.BoxName(place.Box)}» y sale al nivel {level}.", true, egg.Species, Egg: true);
            }
            case GymPrize.TwinEggs:
            {
                // The second one is chosen with the first already in its box, so they are different.
                var first = Hatchling();
                save.Store(first, save.Room()!);
                save.Store(Hatchling(), save.Room()!);
                return new("Dos Huevos misteriosos", $"Te esperan en las cajas. Llévalos en el equipo: se abren enseguida y salen al nivel {level}.", true, first.Species, Egg: true);
            }
            case GymPrize.TwinRevive:
            {
                var two = Some(save.Dead().OrderBy(stored => stored.Pokemon.EncryptionConstant), 2);
                foreach (var (from, back) in two)
                {
                    save.Store(back, save.Room()!);
                    save.Clear(from);
                }
                var (one, other) = (two[0].Pokemon, two[1].Pokemon);
                return new($"{Name(one)} y {Name(other)} vuelven a la vida", "Salen de Muertos y te esperan en las cajas.", true, one.Species, Revived: one, Target: one.EncryptionConstant,
                    Other: new(other.Species, other.EncryptionConstant, Revived: other));
            }
            case GymPrize.Legend:
            {
                (slot, pokemon) = Someone();
                SetGenes(pokemon, 31);
                pokemon.Nature = save.BestNature(pokemon);
                var (ability, about) = Star(pokemon);
                save.SetAbility(pokemon, ability);
                Keep(slot, pokemon);
                return new($"{Name(pokemon)} se convierte en leyenda", $"Genes y naturaleza perfectos, y {save.AbilityName(ability)}: {char.ToLowerInvariant(about[0])}{about[1..]}{Lost(pokemon)}", true, pokemon.Species, Target: pokemon.EncryptionConstant);
            }
            case GymPrize.TeamGenes or GymPrize.TeamNature or GymPrize.TeamElite or GymPrize.TeamPp or GymPrize.TeamBadGenes or GymPrize.TeamBadNature or GymPrize.TeamTheft or GymPrize.Hated or GymPrize.TeamRuin or GymPrize.TeamSlow:
            {
                for (int at = 0; at < save.Party.Count; at++)
                {
                    var one = save.Member(at);
                    if (one.IsEgg || prize == GymPrize.TeamTheft && !CanLoseItem(one)) continue;
                    switch (prize)
                    {
                        case GymPrize.TeamGenes: SetGenes(one, 31); break;
                        case GymPrize.TeamNature: one.Nature = save.BestNature(one); break;
                        case GymPrize.TeamElite: SetGenes(one, 31); one.Nature = save.BestNature(one); break;
                        case GymPrize.TeamPp: save.RaisePp(one); break;
                        case GymPrize.TeamBadGenes: SetGenes(one, 0); break;
                        case GymPrize.TeamBadNature: one.Nature = save.WorstNature(one); break;
                        case GymPrize.TeamTheft: one.HeldItem = 0; break;
                        case GymPrize.TeamRuin: SetGenes(one, 0); one.Nature = save.WorstNature(one); break;
                        case GymPrize.TeamSlow: (one.IV_SPE, one.Nature) = (0, save.SlowNature(one)); break;
                        default: one.CurrentFriendship = 0; break;
                    }
                    Keep(at, one);
                }
                return prize switch
                {
                    GymPrize.TeamGenes => new("Genes perfectos para todo tu equipo", "Todos los IV de todos pasan a 31.", true),
                    GymPrize.TeamNature => new("Naturaleza ideal para todo tu equipo", "Cada uno recibe la que mejor le va.", true),
                    GymPrize.TeamElite => new("Todo tu equipo llega a su mejor versión", "Genes perfectos y la naturaleza que mejor le va a cada uno.", true),
                    GymPrize.TeamPp => new("PP al máximo para todo tu equipo", "Todos los movimientos que saben ahora, como con PP Máximos.", true),
                    GymPrize.TeamBadGenes => new("Todo tu equipo pierde sus genes", "Todos los IV de todos pasan a 0: bajan en todo.", false),
                    GymPrize.TeamBadNature => new("Naturaleza pésima para todo tu equipo", "A cada uno le baja su mejor ataque.", false),
                    GymPrize.TeamRuin => new("Todo tu equipo se echa a perder", "Genes a 0 y la peor naturaleza para todos.", false),
                    GymPrize.TeamSlow => new("Todo tu equipo pierde su Velocidad", "Se quedan sin genes de Velocidad y con una naturaleza que se la baja.", false),
                    GymPrize.TeamTheft => new("Roban a todo tu equipo", "Pierden para siempre los objetos que llevan.", false),
                    _ => new("Tu equipo te odia", "La amistad de todos pasa a 0: quien evoluciona así tardará más.", false),
                };
            }
            case GymPrize.TwinElite or GymPrize.TwinBulk or GymPrize.TwinSwift or GymPrize.TwinNature or GymPrize.TwinBadGenes or GymPrize.TwinSlow:
            {
                var two = Two();
                foreach (var (at, one) in two)
                {
                    switch (prize)
                    {
                        case GymPrize.TwinElite: SetGenes(one, 31); one.Nature = save.BestNature(one); break;
                        case GymPrize.TwinBulk: (one.IV_HP, one.IV_DEF, one.IV_SPD) = (31, 31, 31); one.Nature = save.WallNature(one); break;
                        case GymPrize.TwinSwift: one.IV_SPE = 31; one.Nature = save.SwiftNature(one); break;
                        case GymPrize.TwinNature: one.Nature = save.BestNature(one); break;
                        case GymPrize.TwinBadGenes: SetGenes(one, 0); break;
                        default: (one.IV_SPE, one.Nature) = (0, save.SlowNature(one)); break;
                    }
                    Keep(at, one);
                }
                var (title, detail) = prize switch
                {
                    GymPrize.TwinElite => ($"{Both(two)} llegan a su mejor versión", "Genes perfectos y la naturaleza que mejor les va."),
                    GymPrize.TwinBulk => ($"{Both(two)} se vuelven un muro", "Genes perfectos en PS y defensas, y una naturaleza defensiva."),
                    GymPrize.TwinSwift => ($"{Both(two)} ganan mucha Velocidad", "Genes de Velocidad perfectos y una naturaleza que se la sube."),
                    GymPrize.TwinNature => ($"Naturaleza ideal para {Both(two)}", "Cada uno recibe la que mejor le va."),
                    GymPrize.TwinBadGenes => ($"{Both(two)} pierden sus genes", "Todos sus IV pasan a 0: bajan en todo."),
                    _ => ($"{Both(two)} pierden su Velocidad", "Se quedan sin genes de Velocidad y con una naturaleza que se la baja."),
                };
                return new(title, detail, prize is not (GymPrize.TwinBadGenes or GymPrize.TwinSlow), two[0].Pokemon.Species, Target: two[0].Pokemon.EncryptionConstant, Other: new(two[1].Pokemon.Species, two[1].Pokemon.EncryptionConstant));
            }
            case GymPrize.TwinStar or GymPrize.TwinHeavy or GymPrize.TwinDull:
            {
                var two = Two();
                var told = new List<string>();
                foreach (var (at, one) in two)
                {
                    var bad = prize == GymPrize.TwinHeavy ? [.. Heavy.Where(each => each.Ability <= save.LastAbility)] : Dull;
                    int ability = prize == GymPrize.TwinStar ? Star(one).Ability : bad[random.Next(bad.Length)].Ability;
                    save.SetAbility(one, ability);
                    save.SetMember(at, one);
                    told.Add($"{Name(one)} pasa a tener {save.AbilityName(ability)}.");
                }
                string lost = two.Any(one => save.Evolves(one.Pokemon)) ? " Se pierde al evolucionar." : "";
                return new(prize switch { GymPrize.TwinStar => $"Gran habilidad para {Both(two)}", GymPrize.TwinHeavy => $"Un lastre para {Both(two)}", _ => $"Habilidad floja para {Both(two)}" },
                    string.Join(" ", told) + lost, prize == GymPrize.TwinStar, two[0].Pokemon.Species, Target: two[0].Pokemon.EncryptionConstant, Other: new(two[1].Pokemon.Species, two[1].Pokemon.EncryptionConstant));
            }
            case GymPrize.Might or GymPrize.Weaken:
            {
                (slot, pokemon) = Someone();
                bool physical = save.Physical(pokemon), more = prize == GymPrize.Might;
                if (physical) pokemon.IV_ATK = more ? 31 : 0; else pokemon.IV_SPA = more ? 31 : 0;
                pokemon.Nature = more ? save.StrongNature(pokemon) : save.WorstNature(pokemon);
                Keep(slot, pokemon);
                var stat = physical ? "Ataque" : "Ataque Especial";
                return more ? new($"{Name(pokemon)} gana mucha fuerza", $"Genes de {stat} perfectos y una naturaleza que se lo sube.", true, pokemon.Species, Target: pokemon.EncryptionConstant)
                    : new($"{Name(pokemon)} pierde su fuerza", $"Se queda sin genes de {stat} y con una naturaleza que se lo baja.", false, pokemon.Species);
            }
            case GymPrize.Fragile:
                (slot, pokemon) = Someone();
                (pokemon.IV_HP, pokemon.IV_DEF, pokemon.IV_SPD, pokemon.Nature) = (0, 0, 0, save.FragileNature(pokemon));
                Keep(slot, pokemon);
                return new($"{Name(pokemon)} se vuelve de cristal", "Se queda sin genes en PS y defensas, y con una naturaleza que le baja la Defensa.", false, pokemon.Species);
            case GymPrize.Treasure:
            {
                var items = Some(machines.Where(machine => save.Has(machine.Item) == 0).DistinctBy(machine => machine.Item), 2);
                var held = Some(Powers(save).Where(save.RoomFor), 99).OrderBy(item => save.Has(item) > 0).Take(2).ToList();
                foreach (var item in items.Select(one => one.Item).Concat(held).Append((ushort)1)) save.Give(item);
                return new("Un gran tesoro", $"Una Master Ball, {string.Join(", ", held.Select(save.ItemName).Concat(items.SkipLast(1).Select(one => $"la MT de {MoveName(one.Move)}")))} y la MT de {MoveName(items[^1].Move)}.", true);
            }
            case GymPrize.TripleMachines:
            {
                var some = Some(machines.Where(machine => save.Has(machine.Item) == 0).DistinctBy(machine => machine.Item), 3);
                foreach (var (item, _) in some) save.Give(item);
                return new("Tres MT", $"{string.Join(", ", some.SkipLast(1).Select(one => MoveName(one.Move)))} y {MoveName(some[^1].Move)}. Van a tu mochila.", true);
            }
            case GymPrize.BoxElite:
            {
                var options = Improvable(save, except);
                var (place, who) = options[random.Next(options.Count)];
                SetGenes(who, 31);
                who.Nature = save.BestNature(who);
                save.Store(who, place);
                return new($"{Name(who)}, de tus cajas, llega a su mejor versión", $"Genes perfectos y la naturaleza que mejor le va. Te espera en «{save.BoxName(place.Box)}».", true, who.Species, Target: who.EncryptionConstant);
            }
            case GymPrize.TwinGoldenEgg or GymPrize.TripleEggs:
            {
                bool golden = prize == GymPrize.TwinGoldenEgg;
                // Each one is chosen with those before already in their boxes, so they are different.
                var laid = Enumerable.Range(0, golden ? 2 : 3).Select(_ =>
                {
                    var egg = Hatchling();
                    if (golden)
                    {
                        SetGenes(egg, 31);
                        egg.Nature = save.BestNature(egg);
                    }
                    save.Store(egg, save.Room()!);
                    return egg;
                }).ToList();
                return golden ? new("Dos Huevos excepcionales", $"Genes perfectos y naturaleza ideal en los dos. Te esperan en las cajas y salen al nivel {level}.", true, laid[0].Species, Egg: true)
                    : new("Tres Huevos misteriosos", $"Te esperan en las cajas. Llévalos en el equipo: se abren enseguida y salen al nivel {level}.", true, laid[0].Species, Egg: true);
            }
            case GymPrize.ShinyEgg:
            {
                var egg = Hatchling();
                uint high = egg.PID >> 16;
                egg.PID = high << 16 | (high ^ egg.TID16 ^ egg.SID16);
                var place = save.Room()!;
                save.Store(egg, place);
                return new("Un Huevo variocolor", $"De él sale un Pokémon shiny, al nivel {level}. Te espera en «{save.BoxName(place.Box)}».", true, egg.Species, Egg: true);
            }
            case GymPrize.SpecialBalls:
                foreach (var ball in BestBalls(save)) save.Give(ball, 10);
                return new("30 Balls especiales", $"10 {string.Join(", 10 ", BestBalls(save).SkipLast(1).Select(save.ItemName))} y 10 {save.ItemName(BestBalls(save)[^1])}.", true);
            case GymPrize.Berries:
                save.Give(Sitrus, 10);
                save.Give(Lum, 5);
                return new("Una cesta de bayas", $"10 {save.ItemName(Sitrus)} y 5 {save.ItemName(Lum)}, para que las lleve tu equipo.", true);
            case GymPrize.Repels:
                save.Give(MaxRepel(save), 20);
                return new($"20 {save.ItemName(MaxRepel(save))}", "Van a tu mochila. Para cruzar cuevas sin que nadie te moleste.", true);
            case GymPrize.Elixirs:
                save.Give(MaxElixir, 5);
                return new($"5 {save.ItemName(MaxElixir)}", "Van a tu mochila. Cada uno recupera todos los PP de un Pokémon.", true);
            case GymPrize.DeathInjury:
            {
                var two = Two();
                var (dead, hurt) = (two[0].Pokemon, two[1].Pokemon);
                save.Bury(two[0].Slot);
                save.Shelve(two[1].Slot, save.Room()!);
                return new($"Muere {Name(dead)} y se lesiona {Name(hurt)}", $"El primero no vuelve a luchar; el segundo no puede {Back(number + RestBadges)}.", false, dead.Species, Out: Away(dead, Forever),
                    Other: new(hurt.Species, hurt.EncryptionConstant, Away(hurt, number + RestBadges)));
            }
            case GymPrize.BestInjury or GymPrize.BestExile:
            {
                (slot, pokemon) = Best(save)!.Value;
                bool exile = prize == GymPrize.BestExile;
                int until = exile ? UntilLeague : number + RestBadges;
                save.Shelve(slot, save.Room()!);
                return new($"{(exile ? "Se marcha" : "Se lesiona")} {Name(pokemon)}, tu Pokémon de más nivel", $"Va a las cajas y no puede luchar {Back(until)}.", false, pokemon.Species, Out: Away(pokemon, until));
            }
            case GymPrize.Sack:
                save.Take(Balls(save));
                save.Take(Remedies(save));
                save.Take(TechnicalMachines);
                save.Pay(-(long)save.Money);
                for (int at = 0; at < save.Party.Count; at++)
                {
                    var one = save.Member(at);
                    if (one.IsEgg || !CanLoseItem(one)) continue;
                    one.HeldItem = 0;
                    save.SetMember(at, one);
                }
                return new("Te lo quitan todo", "El dinero, las MT, las Balls, las medicinas y lo que lleva tu equipo. Las Master Ball se quedan.", false);
            case GymPrize.Toll:
            {
                uint fine = Math.Min(save.Money, (uint)(3000 * number));
                save.Pay(-(long)fine);
                return new("Te ponen una multa", $"Pagas {fine:N0} ₽.".Replace(',', '.'), false);
            }
            case GymPrize.BerriesLost:
                save.Take(Berries(save));
                return new("Pierdes todas tus bayas", "Las que lleva tu equipo no se tocan.", false);
            case GymPrize.HalfSupplies:
            {
                var had = Balls(save).Concat(Remedies(save)).Order().Select(item => (Item: item, Count: save.Has(item))).Where(one => one.Count > 1).ToList();
                save.Take(had.Select(one => one.Item));
                foreach (var (item, count) in had) save.Give(item, count - count / 2);
                return new("Pierdes la mitad de tus provisiones", "La mitad de tus Balls y de tus medicinas. Las Master Ball no se tocan.", false);
            }
            case GymPrize.TwinDeath:
            {
                var two = Two();
                foreach (var (at, _) in two) save.Bury(at);
                return new($"Mueren {Both(two)}", "No pueden volver a luchar. Sus objetos vuelven a tu mochila.", false, two[0].Pokemon.Species, Out: Away(two[0].Pokemon, Forever),
                    Other: new(two[1].Pokemon.Species, two[1].Pokemon.EncryptionConstant, Away(two[1].Pokemon, Forever)));
            }
            case GymPrize.BestDeath:
                (slot, pokemon) = Best(save)!.Value;
                save.Bury(slot);
                return new($"Muere {Name(pokemon)}, tu Pokémon de más nivel", "No puede volver a luchar." + (pokemon.HeldItem != 0 ? " Su objeto vuelve a tu mochila." : ""), false, pokemon.Species, Out: Away(pokemon, Forever));
            case GymPrize.TwinBoxDeath:
            {
                var two = Some(Missed(save, except), 2);
                foreach (var stored in two) save.Bury(stored);
                var (one, other) = (two[0].Pokemon, two[1].Pokemon);
                return new($"Mueren {Name(one)} y {Name(other)}, de tus cajas", "Eran de los de más nivel. No pueden volver a luchar.", false, one.Species, Out: Away(one, Forever),
                    Other: new(other.Species, other.EncryptionConstant, Away(other, Forever)));
            }
            case GymPrize.TwinWreck:
            {
                var two = Two();
                foreach (var (at, one) in two)
                {
                    SetGenes(one, 0);
                    one.Nature = save.WorstNature(one);
                    Keep(at, one);
                }
                return new($"{Both(two)} se echan a perder", "Genes a 0 y la peor naturaleza.", false, two[0].Pokemon.Species, Target: two[0].Pokemon.EncryptionConstant,
                    Other: new(two[1].Pokemon.Species, two[1].Pokemon.EncryptionConstant));
            }
            case GymPrize.MachinesLost:
                save.Take(TechnicalMachines);
                return new("Pierdes todas tus MT", "Quien ya sabe un movimiento lo conserva. Las MO no se tocan.", false);
            case GymPrize.Plunder:
                save.Take(Balls(save));
                save.Take(Remedies(save));
                save.Pay(-(long)save.Money);
                return new("Te desvalijan", "Pierdes todo el dinero, las Balls y las medicinas. Las Master Ball se quedan.", false);
            case GymPrize.BallsLost:
                save.Take(Balls(save));
                return new("Pierdes todas tus Balls", "Solo te quedan las Master Ball, si tienes.", false);
            case GymPrize.MastersLost:
                save.Take([1]);
                return new("Pierdes tus Master Ball", "Todas las que tienes en la mochila.", false);
            case GymPrize.RemediesLost:
                save.Take(Remedies(save));
                return new("Pierdes tus medicinas", "Pociones, antídotos, Revivir, Éter…: todo lo que cura.", false);
            case GymPrize.MachineLost:
            {
                var options = TechnicalMachines.Where(machine => save.Has(machine) > 0).Order().ToList();
                var item = options[random.Next(options.Count)];
                save.Take([item]);
                return new(Taught(item) is > 0 and var taught ? $"Pierdes la MT de {MoveName(taught)}" : $"Pierdes la {save.ItemName(item)}", "Quien ya sabe el movimiento lo conserva.", false);
            }
            case GymPrize.Ruin:
                save.Pay(-(long)save.Money);
                return new("Pierdes todo el dinero", "Tu cartera se queda a 0 ₽.", false);
            case GymPrize.PerfectRevive:
            {
                var dead = save.Dead().OrderBy(stored => stored.Pokemon.EncryptionConstant).ToList();
                var (from, back) = dead[random.Next(dead.Count)];
                var place = save.Room()!;
                SetGenes(back, 31);
                back.Nature = save.BestNature(back);
                save.Store(back, place);
                save.Clear(from);
                return new($"{Name(back)} vuelve en su mejor versión", $"Sale de Muertos con genes perfectos y la naturaleza que mejor le va. Te espera en «{save.BoxName(place.Box)}».", true, back.Species, Revived: back, Target: back.EncryptionConstant);
            }
            case GymPrize.RevivePick:
                return new("Vuelve quien tú elijas", "Eliges a uno de tus muertos y vuelve a la vida.", true);
            case GymPrize.TwinPseudo:
            {
                var first = Hatchling(pseudo: true);
                save.Store(first, save.Room()!);
                save.Store(Hatchling(pseudo: true), save.Room()!);
                return new("Dos Huevos pseudolegendarios", $"Con los genes y la naturaleza que les toquen. Te esperan en las cajas y salen al nivel {level}.", true, first.Species, Egg: true);
            }
            case GymPrize.StarPick:
                return new("Una gran habilidad a tu gusto", "Eliges a uno de tu equipo y cuál le das: Potencia, Impulso, Regeneración…", true);
            case GymPrize.Shield:
                return new("Un Escudo", $"Con la medalla {number + 1}, tus cartas no traen ningún castigo.", true);
            case GymPrize.BigHand:
                return new("Una mano más grande", $"Con la medalla {number + 1}, eliges entre {BigHandSize} cartas en vez de {HandSize}.", true);
            case GymPrize.ElitePick:
                return new("La mejor versión de quien elijas", "Uno de tu equipo pasa a tener genes perfectos y la naturaleza que mejor le va.", true);
            case GymPrize.NaturePick:
                return new("Naturaleza ideal para quien elijas", "Uno de tu equipo recibe la que mejor le va.", true);
            case GymPrize.TwinPatch:
                return new("Dos Parches Habilidad", "Eliges a dos de tu equipo y consiguen la habilidad oculta de su especie.", true);
            case GymPrize.Impossible:
                return new("Un movimiento imposible", "Eliges a uno de tu equipo y aprende una de tus MT, aunque su especie no pueda.", true);
            case GymPrize.EggPick:
                return new("Un Huevo a tu gusto", $"Ves tres especies y te quedas con una. Sale al nivel {level}.", true, Egg: true);
            case GymPrize.MachinePick:
                return new("La MT que tú elijas", "Entre las mejores de las que te faltan.", true);
            case GymPrize.PowerPick:
                return new("El objeto potente que elijas", save.Hisui ? "Semilla Dominio, Roca Esfuerzo, Cordón Unión… El que prefieras." : "Restos, Vidasfera, Banda Focus… El que prefieras.", true);
            case GymPrize.FourPower or GymPrize.TypeItems or GymPrize.ResistBerries:
            {
                int count = prize switch { GymPrize.FourPower => 4, GymPrize.TypeItems => 3, _ => 5 };
                var given = Some((prize switch { GymPrize.FourPower => Powers(save), GymPrize.TypeItems => TypeBoosters, _ => ShieldBerries }).Where(save.RoomFor), 99).OrderBy(item => save.Has(item) > 0).Take(count).ToList();
                foreach (var item in given) save.Give(item, Amount(save, item));
                return new(prize switch { GymPrize.FourPower => "Cuatro objetos potentes", GymPrize.TypeItems => "Tres potenciadores de tipo", _ => "Cinco bayas protectoras" },
                    $"{Listed(given.Select(item => PowerName(save, item)))}." + (prize switch { GymPrize.TypeItems => " Cada uno sube los ataques de un tipo.", GymPrize.ResistBerries => " Cada una reduce a la mitad un golpe supereficaz.", _ => "" }), true);
            }
            case GymPrize.BattleItems:
                foreach (var item in BattleBoosters(save)) save.Give(item, 5);
                return new("Objetos de combate", $"5 de cada: {Listed(BattleBoosters(save).Select(save.ItemName))}.", true);
            case GymPrize.HiddenEgg:
            {
                var egg = Hatchling(hidden: true);
                int ability = save.Natural(egg).First(one => one.Number == 4).Ability;
                save.SetAbility(egg, ability);
                egg.AbilityNumber = 4;
                var place = save.Room()!;
                save.Store(egg, place);
                return new("Un Huevo con habilidad oculta", $"La de su especie: {save.AbilityName(ability)}. Te espera en «{save.BoxName(place.Box)}» y sale al nivel {level}.", true, egg.Species, Egg: true);
            }
            case GymPrize.Discharge:
            {
                var healed = Wounded(number).Select(rest => rest.Name).ToList();
                return new("Alta médica", $"{Listed(healed)} {(healed.Count > 1 ? "pueden" : "puede")} volver a luchar ya.", true);
            }
            case GymPrize.TripleBox:
            {
                var three = Some(Improvable(save, except), 3);
                foreach (var (place, who) in three)
                {
                    SetGenes(who, 31);
                    who.Nature = save.BestNature(who);
                    save.Store(who, place);
                }
                return new("Un banquillo de lujo", $"{Listed(three.Select(one => Name(one.Pokemon)))}, de tus cajas, pasan a tener genes perfectos y la naturaleza que mejor les va.", true, three[0].Pokemon.Species, Target: three[0].Pokemon.EncryptionConstant,
                    Other: new(three[1].Pokemon.Species, three[1].Pokemon.EncryptionConstant), Third: new(three[2].Pokemon.Species, three[2].Pokemon.EncryptionConstant));
            }
            case GymPrize.TwinExile:
            {
                var two = Two();
                foreach (var (at, _) in two) save.Shelve(at, save.Room()!);
                return new($"Se marchan {Both(two)}", $"Van a las cajas y no pueden luchar {Back(UntilLeague)}.", false, two[0].Pokemon.Species, Out: Away(two[0].Pokemon, UntilLeague),
                    Other: new(two[1].Pokemon.Species, two[1].Pokemon.EncryptionConstant, Away(two[1].Pokemon, UntilLeague)));
            }
            case GymPrize.TripleInjury:
            {
                var three = Targets(prize, save, except).OrderBy(_ => random.Next()).Take(3).OrderByDescending(one => one.Slot).Select(one => (one.Slot, Who: one.Pokemon)).ToList();
                int until = number + RestBadges;
                foreach (var (at, _) in three) save.Shelve(at, save.Room()!);
                return new($"{Listed(three.Select(one => Name(one.Who)))} se lesionan", $"Van a las cajas y no pueden luchar {Back(until)}.", false, three[0].Who.Species, Out: Away(three[0].Who, until),
                    Other: new(three[1].Who.Species, three[1].Who.EncryptionConstant, Away(three[1].Who, until)), Third: new(three[2].Who.Species, three[2].Who.EncryptionConstant, Away(three[2].Who, until)));
            }
            case GymPrize.Massacre or GymPrize.TripleBoxDeath:
            {
                bool team = prize == GymPrize.Massacre;
                var gone = Some(Missed(save, except), team ? 2 : 3);
                foreach (var stored in gone) save.Bury(stored);
                var three = gone.Select(one => one.Pokemon).ToList();
                if (team)
                {
                    (slot, pokemon) = Someone();
                    save.Bury(slot);
                    three.Insert(0, pokemon);
                }
                return new($"Mueren {Listed(three.Select(Name))}", team ? "El primero, de tu equipo; los otros dos, de los mejores de tus cajas. No pueden volver a luchar." : "Eran de los de más nivel de tus cajas. No pueden volver a luchar.", false,
                    three[0].Species, Out: Away(three[0], Forever), Other: new(three[1].Species, three[1].EncryptionConstant, Away(three[1], Forever)), Third: new(three[2].Species, three[2].EncryptionConstant, Away(three[2], Forever)));
            }
            case GymPrize.TeamHeavy:
            {
                foreach (var (at, one) in Targets(prize, save, except))
                {
                    var options = Heavy.Where(each => each.Ability <= save.LastAbility).ToList();
                    save.SetAbility(one, options[random.Next(options.Count)].Ability);
                    save.SetMember(at, one);
                }
                return new("Un lastre para todo tu equipo", $"Cada uno pasa a tener {Listed(Heavy.Where(each => each.Ability <= save.LastAbility).Select(each => save.AbilityName(each.Ability)), "o")}. Quien evolucione, la pierde.", false);
            }
            case GymPrize.FrozenCap:
                return new("Tu tope de nivel no sube", $"Hasta la medalla {number + 1}, tu equipo solo puede llegar al nivel {Frozen(number, caps!)} en vez del {caps![number]}.", false, Cap: Frozen(number, caps) - caps[number]);
            case GymPrize.Curse:
                return new("Una maldición", $"Con la medalla {number + 1}, cada carta trae dos castigos.", false);
            case GymPrize.NoCards:
                return new("Te quedas sin cartas", $"Con la medalla {number + 1} no te sale ninguna.", false);
            case GymPrize.Forced:
                return new("Una carta obligatoria", $"Con la medalla {number + 1} no puedes dejar pasar las cartas.", false);
            case GymPrize.DeathPick:
                return new("Eliges quién muere", $"Uno de estos: {Listed(Doomed(save, except).Select(one => Name(one.Pokemon)), "o")}. No podrá volver a luchar.", false);
            case GymPrize.Swapped:
            {
                (slot, pokemon) = Someone();
                var (was, who) = (Name(pokemon), pokemon.Species);
                var options = Enumerable.Range(1, save.LastSpecies).Where(species => !AzaharWonderTrades.Legendary.Contains(species) && !Bound.Contains(species) && species != (int)Species.Shedinja && save.Family(species) != save.Family(who) &&
                    (save.Hisui ? save.Plays(species) : (!save.Boundless || BoundlessNumbers.Own(species) > 0) && save.Natural(new PK6 { Species = (ushort)species }).Any(one => one.Number != 4))).ToList();
                save.Transform(pokemon, options[random.Next(options.Count)], random);
                save.SetMember(slot, pokemon);
                return new($"Te cambian a {was} por {SpeciesOf(pokemon.Species)}", $"Llega al nivel {save.Level(pokemon)}, con {(save.Hisui ? "los genes y el esfuerzo" : "el objeto, los genes y los EVs")} que tenía {was}, que no vuelve.", false, pokemon.Species, Target: pokemon.EncryptionConstant);
            }
            case GymPrize.TwinWeaken or GymPrize.TwinFragile:
            {
                var two = Two();
                foreach (var (at, one) in two)
                {
                    if (prize == GymPrize.TwinFragile) (one.IV_HP, one.IV_DEF, one.IV_SPD, one.Nature) = (0, 0, 0, save.FragileNature(one));
                    else
                    {
                        var worst = save.WorstNature(one);
                        if (save.Physical(one)) one.IV_ATK = 0; else one.IV_SPA = 0;
                        one.Nature = worst;
                    }
                    Keep(at, one);
                }
                return new(prize == GymPrize.TwinWeaken ? $"{Both(two)} pierden su fuerza" : $"{Both(two)} se vuelven de cristal",
                    prize == GymPrize.TwinWeaken ? "Se quedan sin genes en su mejor ataque y con una naturaleza que se lo baja." : "Se quedan sin genes en PS y defensas, y con una naturaleza que les baja la Defensa.", false,
                    two[0].Pokemon.Species, Target: two[0].Pokemon.EncryptionConstant, Other: new(two[1].Pokemon.Species, two[1].Pokemon.EncryptionConstant));
            }
            case GymPrize.HalfMachines:
            {
                var owned = TechnicalMachines.Where(machine => save.Has(machine) > 0).Order().ToList();
                var gone = Some(owned, owned.Count / 2);
                save.Take(gone);
                return new($"Pierdes {gone.Count} de tus {owned.Count} MT", "Al azar. Quien ya sabe un movimiento lo conserva, y las MO no se tocan.", false);
            }
            case GymPrize.Amnesia:
            {
                (slot, pokemon) = Someone();
                var known = Moves(pokemon);
                // One that hurts, if there is any: it has to be able to win a battle.
                var hurting = known.Where(move => save.Moves?.Find(move) is { Power: > 0 }).ToList();
                var left = (hurting.Count > 0 ? hurting : known) is var options ? options[random.Next(options.Count)] : 0;
                save.SetMoves(pokemon, [left]);
                save.SetMember(slot, pokemon);
                return new($"Amnesia para {Name(pokemon)}", $"Olvida todos sus movimientos menos {MoveName(left)}.", false, pokemon.Species, Target: pokemon.EncryptionConstant);
            }
            case GymPrize.PpLost:
                (slot, pokemon) = Someone();
                save.LowerPp(pokemon);
                save.SetMember(slot, pokemon);
                return new($"{Name(pokemon)} pierde sus PP extra", "Sus movimientos vuelven a los PP de siempre.", false, pokemon.Species, Target: pokemon.EncryptionConstant);
            case GymPrize.SillyName:
            {
                (slot, pokemon) = Someone();
                var was = Name(pokemon);
                var options = SillyNames.Where(name => name != was).ToList();
                (pokemon.Nickname, pokemon.IsNicknamed) = (options[random.Next(options.Count)], true);
                save.SetMember(slot, pokemon);
                return new($"{was} se llama ahora {pokemon.Nickname}", "Un mote ridículo, hasta que alguien se lo cambie.", false, pokemon.Species, Target: pokemon.EncryptionConstant);
            }
            case GymPrize.StonesLost:
                save.Take(EvolutionStones);
                return new("Pierdes tus piedras evolutivas", "Todas las que tienes en la mochila.", false);
            case GymPrize.Spared:
                return new("Nada", "Tu Escudo te libra del castigo.", true);
            default:
            {
                uint lost = save.Money / 2;
                save.Pay(-lost);
                return new("Pierdes la mitad del dinero", $"Son {lost:N0} ₽ menos.".Replace(',', '.'), false);
            }
        }
    }

    // An egg of a line the player does not have yet, if there is any: first, those that the variant keeps for the eggs, which are
    // neither in the wild nor anywhere else. Not: neither those.
    private PK6 Lay(AzaharGymSave save, int level, Random random, bool pseudo = false, bool hidden = false, IReadOnlyCollection<int>? not = null)
    {
        var owned = save.Members.Concat(save.Boxed().Concat(save.Dead()).Select(stored => stored.Pokemon)).Select(one => save.Family(one.Species)).Concat(not ?? []).ToHashSet();
        var all = pseudo ? Pseudos.Where(species => species <= save.LastSpecies && save.Plays(species)).ToList()
            : Enumerable.Range(1, save.LastSpecies).Where(species => save.Plays(species) && save.Family(species) == species && !AzaharWonderTrades.Legendary.Contains(species) && (!hidden || Hides(save, species))).ToList();
        var fresh = all.Where(species => !owned.Contains(species)).ToList();
        var kept = eggs.Select(species => save.Family(save.Boundless ? BoundlessNumbers.National(species) : species)).ToHashSet();
        if (fresh.Any(kept.Contains)) fresh = fresh.Where(kept.Contains).ToList();
        var egg = save.Egg((fresh.Count > 0 ? fresh : all) is var options ? options[random.Next(options.Count)] : 0, level, random);
        // Like every other Pokémon of the randomized game, it brings its Mega Stone when its line can Mega Evolve.
        if (megaStones?.Stone(egg.Species, egg.Gender) is { } stone) egg.HeldItem = stone;
        return egg;
    }

    private static string Back(int until) => until > 8 ? "hasta que seas Campeón" : $"hasta la medalla {until}";
    private static string Both(List<(int Slot, PK6 Pokemon)> two) => string.Join(" y ", two.Select(one => Name(one.Pokemon)));
    // «A, B y C».
    private static string Listed(IEnumerable<string> names, string last = "y") => names.ToList() is { Count: > 1 } all ? $"{string.Join(", ", all.SkipLast(1))} {last} {all[^1]}" : names.FirstOrDefault() ?? "";

    private static void SetGenes(PK6 pokemon, int each) =>
        (pokemon.IV_HP, pokemon.IV_ATK, pokemon.IV_DEF, pokemon.IV_SPA, pokemon.IV_SPD, pokemon.IV_SPE) = (each, each, each, each, each, each);

    // The four the wheel gives.
    private static string Describe(Nature nature)
    {
        var (name, raised, lowered) = nature switch
        {
            Nature.Adamant => ("Firme", "Ataque", "Ataque Especial"), Nature.Jolly => ("Alegre", "Velocidad", "Ataque Especial"),
            Nature.Modest => ("Modesta", "Ataque Especial", "Ataque"), _ => ("Miedosa", "Velocidad", "Ataque"),
        };
        return $"Ahora es {name}: más {raised} y menos {lowered}.";
    }

    private static string MoveName(int move) => GameInfo.GetStrings("es").Move is var names && move < names.Count ? names[move] : $"movimiento {move}";

    // Relief also settles the change of team of that badge.
    public void Spun(int number, int played, GymPrize prize, Rest? taken) => Change(number, medal => medal with
    {
        Spun = played, Out = taken is null ? null : [taken],
        Rotated = prize == GymPrize.Relief ? played : medal.Rotated, Resting = prize == GymPrize.Relief ? [] : medal.Resting,
    });

    // It could not be done after all.
    public void Undo(int number, GymPrize prize) =>
        Change(number, medal => medal with { Spun = null, Out = null, Rotated = prize == GymPrize.Relief ? null : medal.Rotated });

    // Back from the dead: it can fight again.
    public void Forgive(PK6 pokemon) =>
        Save(state with { Medals = [.. Medals.Select(medal => medal with
        {
            Out = medal.Out?.Where(rest => !Same(rest, pokemon)).ToList(), Fallen = medal.Fallen?.Where(rest => !Same(rest, pokemon)).ToList(),
        })] });

    // --- The cards ---

    // The most they move the level cap.
    internal const int CapStep = 4;
    private static int Step(GymPrize prize) => prize switch { GymPrize.HigherCap => 2, GymPrize.LowerCap => -2, GymPrize.HighestCap => CapStep, GymPrize.LowestCap => -CapStep, _ => 0 };
    // The table of the running game is that of this variant, whatever a card has done to it.
    public static bool Plausible(byte[] table, IReadOnlyList<int> caps) =>
        Enumerable.Range(0, 8).All(badges => table[badges] <= caps[badges] + CapStep && table[badges] >= Math.Min(caps[badges] - CapStep, badges == 0 ? 100 : caps[badges - 1]));
    // How many are dealt, and with the good omen.
    private const int HandSize = 3, BigHandSize = 5;

    // Something good and something bad, always together. After: the game once everything is done. More: the second punishment of a curse.
    public sealed record Bargain(GymPrize Good, GymPrize Bad, Outcome Gain, Outcome Loss, AzaharGymSave After, Price? More = null)
    {
        public int Stars => Worth(Good);
        public IEnumerable<Price> Prices => More is null ? [new(Bad, Loss)] : [new(Bad, Loss), More];
    }
    public sealed record Price(GymPrize Bad, Outcome Loss);
    public sealed record Hand(int Number, IReadOnlyList<Bargain> Cards, bool Pass = true);

    // How often each good thing comes and its stars, from 1 to 5: what is lost is worth the same as what is won, or one less.
    // One star is what can be bought or comes back by playing. Machines, held items and whatever marks a Pokémon are worth two or more,
    // so nobody is asked for them in exchange for money.
    private static readonly (GymPrize Prize, int Weight, int Worth)[] Gains =
    [
        (GymPrize.PseudoEgg, 2, 5), (GymPrize.TwinRevive, 2, 5), (GymPrize.Legend, 2, 5), (GymPrize.TeamElite, 2, 5), (GymPrize.TwinStar, 2, 5), (GymPrize.Treasure, 2, 5),
        (GymPrize.PerfectRevive, 2, 5), (GymPrize.RevivePick, 2, 5), (GymPrize.TwinPseudo, 2, 5), (GymPrize.StarPick, 2, 5),
        (GymPrize.Shield, 2, 4), (GymPrize.ElitePick, 2, 4), (GymPrize.FourPower, 2, 4), (GymPrize.TwinPatch, 2, 4),
        (GymPrize.Impossible, 2, 3), (GymPrize.EggPick, 2, 3), (GymPrize.MachinePick, 2, 3), (GymPrize.PowerPick, 2, 3), (GymPrize.Discharge, 2, 3), (GymPrize.TripleBox, 2, 3), (GymPrize.NaturePick, 2, 3),
        (GymPrize.BigHand, 2, 2), (GymPrize.HiddenEgg, 2, 2), (GymPrize.TypeItems, 2, 2), (GymPrize.BattleItems, 1, 1), (GymPrize.ResistBerries, 1, 1),
        (GymPrize.Revive, 3, 4), (GymPrize.StarAbility, 3, 4), (GymPrize.TeamGenes, 2, 4), (GymPrize.TwinElite, 2, 4), (GymPrize.HighestCap, 2, 4), (GymPrize.TwinGoldenEgg, 2, 4), (GymPrize.TripleEggs, 2, 4), (GymPrize.TripleMachines, 2, 4),
        (GymPrize.TripleBall, 1, 3), (GymPrize.TwinGenes, 2, 3), (GymPrize.TeamNature, 2, 3), (GymPrize.Elite, 2, 3), (GymPrize.GoldenEgg, 2, 3), (GymPrize.TwinEggs, 2, 3), (GymPrize.HigherCap, 2, 3), (GymPrize.AbilityPatch, 3, 3), (GymPrize.TwinPower, 2, 3), (GymPrize.TwinMachines, 2, 3),
        (GymPrize.TwinBulk, 2, 3), (GymPrize.TwinSwift, 2, 3), (GymPrize.ShinyEgg, 2, 3),
        (GymPrize.MasterBall, 2, 2), (GymPrize.Genes, 2, 2), (GymPrize.Egg, 3, 2), (GymPrize.BoxElite, 2, 2), (GymPrize.Nature, 2, 2), (GymPrize.Power, 3, 2), (GymPrize.Relief, 2, 2), (GymPrize.Swift, 2, 2), (GymPrize.Bulk, 2, 2), (GymPrize.Machine, 2, 2), (GymPrize.TeamPp, 2, 2), (GymPrize.AbilityCapsule, 3, 2), (GymPrize.Might, 2, 2), (GymPrize.TwinNature, 2, 2),
        (GymPrize.PpMax, 1, 1), (GymPrize.Fortune, 1, 1), (GymPrize.FullPp, 1, 1), (GymPrize.Balls, 1, 1), (GymPrize.Friendship, 1, 1), (GymPrize.Stones, 1, 1), (GymPrize.Remedies, 1, 1),
        (GymPrize.SpecialBalls, 1, 1), (GymPrize.Berries, 1, 1), (GymPrize.Repels, 1, 1), (GymPrize.Elixirs, 1, 1),
    ];
    private static readonly (GymPrize Prize, int Worth)[] Losses =
    [
        (GymPrize.TwinDeath, 5), (GymPrize.BestDeath, 5), (GymPrize.TeamBadGenes, 5), (GymPrize.TeamRuin, 5), (GymPrize.DeathInjury, 5), (GymPrize.Sack, 5),
        (GymPrize.TwinExile, 5), (GymPrize.Massacre, 5), (GymPrize.TeamHeavy, 5), (GymPrize.FrozenCap, 5),
        (GymPrize.TripleInjury, 4), (GymPrize.Curse, 4), (GymPrize.BestWreck, 4), (GymPrize.BestHeavy, 4), (GymPrize.TripleBoxDeath, 4),
        (GymPrize.DeathPick, 3), (GymPrize.Swapped, 3), (GymPrize.TwinWeaken, 3), (GymPrize.TwinFragile, 3), (GymPrize.HalfMachines, 3),
        (GymPrize.NoCards, 2), (GymPrize.Amnesia, 2), (GymPrize.Forced, 2), (GymPrize.PpLost, 1), (GymPrize.SillyName, 1), (GymPrize.StonesLost, 1),
        (GymPrize.Death, 4), (GymPrize.TwinLongInjury, 4), (GymPrize.TwinWreck, 4), (GymPrize.TeamBadNature, 4), (GymPrize.LowestCap, 4), (GymPrize.MachinesLost, 4), (GymPrize.TeamTheft, 4),
        (GymPrize.BestExile, 4), (GymPrize.TwinHeavy, 4), (GymPrize.TeamSlow, 4),
        (GymPrize.HeavyAbility, 3), (GymPrize.TwinInjury, 3), (GymPrize.LongInjury, 3), (GymPrize.Wreck, 3), (GymPrize.TwinBadNature, 3), (GymPrize.TwinBoxDeath, 3), (GymPrize.TwinTheft, 3),
        (GymPrize.BestInjury, 3), (GymPrize.TwinBadGenes, 3), (GymPrize.TwinSlow, 3), (GymPrize.TwinDull, 3),
        (GymPrize.Injury, 2), (GymPrize.BadGenes, 2), (GymPrize.BadNature, 2), (GymPrize.LowerCap, 2), (GymPrize.BoxDeath, 2), (GymPrize.Slow, 2), (GymPrize.Theft, 2), (GymPrize.DullAbility, 2), (GymPrize.MastersLost, 2), (GymPrize.MachineLost, 2), (GymPrize.Plunder, 2), (GymPrize.Weaken, 2), (GymPrize.Fragile, 2),
        (GymPrize.HalfMoney, 1), (GymPrize.Ruin, 1), (GymPrize.BallsLost, 1), (GymPrize.RemediesLost, 1), (GymPrize.Hated, 1), (GymPrize.Toll, 1), (GymPrize.BerriesLost, 1), (GymPrize.HalfSupplies, 1),
    ];

    // The stars of a card: those of what it gives.
    public const int MostStars = 5;
    public static int Worth(GymPrize good) => Gains.FirstOrDefault(gain => gain.Prize == good).Worth;

    // What one or two win in their stats, and what everyone loses: it would fall on them too.
    private static bool Trains(GymPrize good) => good is GymPrize.Genes or GymPrize.TwinGenes or GymPrize.Nature or GymPrize.TwinNature or GymPrize.Elite or GymPrize.TwinElite or
        GymPrize.Legend or GymPrize.Swift or GymPrize.TwinSwift or GymPrize.Bulk or GymPrize.TwinBulk or GymPrize.Might;
    private static bool ForAll(GymPrize good) => good is GymPrize.TeamGenes or GymPrize.TeamNature or GymPrize.TeamElite;

    // What the bad ones do, by kinds.
    private static bool Weakens(GymPrize bad) => bad is GymPrize.BadGenes or GymPrize.BadNature or GymPrize.Wreck or GymPrize.Slow or GymPrize.Weaken or GymPrize.Fragile or GymPrize.TwinBadGenes or GymPrize.TwinBadNature or GymPrize.TwinWreck or
        GymPrize.TwinSlow or GymPrize.TwinWeaken or GymPrize.TwinFragile or GymPrize.TeamBadGenes or GymPrize.TeamBadNature or GymPrize.TeamRuin or GymPrize.TeamSlow or GymPrize.BestWreck;
    private static bool Hampers(GymPrize bad) => bad is GymPrize.HeavyAbility or GymPrize.DullAbility or GymPrize.TwinHeavy or GymPrize.TwinDull or GymPrize.TeamHeavy or GymPrize.BestHeavy;
    private static bool LosesMachines(GymPrize bad) => bad is GymPrize.MachineLost or GymPrize.HalfMachines or GymPrize.MachinesLost or GymPrize.Sack;
    private static bool Steals(GymPrize bad) => bad is GymPrize.Theft or GymPrize.TwinTheft or GymPrize.TeamTheft;
    private static bool Foretells(GymPrize prize) => prize is GymPrize.Shield or GymPrize.BigHand or GymPrize.Curse or GymPrize.NoCards or GymPrize.Forced;
    private static bool MovesCap(GymPrize prize) => prize == GymPrize.FrozenCap || Step(prize) != 0;

    // One would undo the other.
    private static bool Opposite(GymPrize good, GymPrize bad) =>
        good switch
        {
            // Whoever the player chose would be somebody who has just lost it, or would lose it.
            GymPrize.ElitePick or GymPrize.NaturePick => Weakens(bad),
            GymPrize.StarPick or GymPrize.TwinPatch => Hampers(bad),
            GymPrize.StarAbility or GymPrize.TwinStar or GymPrize.AbilityCapsule or GymPrize.AbilityPatch or GymPrize.Legend => bad is GymPrize.TeamHeavy or GymPrize.BestHeavy,
            GymPrize.Impossible => LosesMachines(bad) || bad == GymPrize.Amnesia,
            GymPrize.MachinePick or GymPrize.Machine or GymPrize.TwinMachines or GymPrize.TripleMachines => LosesMachines(bad),
            GymPrize.Treasure => bad == GymPrize.HalfMachines,
            GymPrize.FourPower or GymPrize.PowerPick or GymPrize.TypeItems => Steals(bad),
            GymPrize.ResistBerries => bad == GymPrize.BerriesLost,
            GymPrize.Stones => bad == GymPrize.StonesLost,
            GymPrize.TeamPp => bad is GymPrize.PpLost or GymPrize.Amnesia or GymPrize.Swapped,
            // Even the one that raises only its Speed needs its own species.
            GymPrize.TeamNature or GymPrize.TeamElite => bad == GymPrize.Swapped,
            GymPrize.HigherCap or GymPrize.HighestCap => MovesCap(bad),
            GymPrize.Shield => bad is GymPrize.Curse or GymPrize.NoCards or GymPrize.Forced,
            GymPrize.BigHand => bad == GymPrize.NoCards,
            GymPrize.Relief => bad is GymPrize.TripleInjury or GymPrize.TwinExile or GymPrize.Massacre or GymPrize.DeathPick,
            _ => false,
        } ||
        ForAll(good) && bad is (GymPrize.TwinWeaken or GymPrize.TwinFragile or GymPrize.BestWreck) ||
        (Trains(good) || ForAll(good)) && bad is (GymPrize.TeamRuin or GymPrize.TeamSlow) ||
        ForAll(good) && bad is (GymPrize.TwinBadGenes or GymPrize.TwinSlow or GymPrize.Weaken or GymPrize.Fragile) ||
        Undoes(good, bad);

    private static bool Undoes(GymPrize good, GymPrize bad) => good switch
    {
        GymPrize.Genes or GymPrize.TwinGenes => bad is GymPrize.BadGenes or GymPrize.Wreck or GymPrize.TeamBadGenes or GymPrize.TwinWreck,
        GymPrize.Nature => bad is GymPrize.BadNature or GymPrize.TwinBadNature or GymPrize.TeamBadNature,
        GymPrize.Elite or GymPrize.Legend => bad is GymPrize.Wreck or GymPrize.TwinWreck or GymPrize.TeamBadGenes or GymPrize.TeamBadNature,
        GymPrize.Swift => bad is GymPrize.Slow or GymPrize.TeamBadGenes or GymPrize.TeamBadNature,
        // Those of the whole team fall also on whoever loses.
        GymPrize.TeamGenes => bad is GymPrize.BadGenes or GymPrize.Wreck or GymPrize.TwinWreck or GymPrize.Slow or GymPrize.TeamBadGenes,
        GymPrize.TeamNature => bad is GymPrize.BadNature or GymPrize.TwinBadNature or GymPrize.TeamBadNature or GymPrize.Wreck or GymPrize.TwinWreck or GymPrize.Slow,
        GymPrize.TeamElite => Undoes(GymPrize.TeamGenes, bad) || Undoes(GymPrize.TeamNature, bad),
        GymPrize.TwinElite or GymPrize.TwinNature or GymPrize.TwinSwift or GymPrize.Bulk or GymPrize.TwinBulk or GymPrize.Might => bad is GymPrize.TeamBadGenes or GymPrize.TeamBadNature,
        GymPrize.Treasure => bad is GymPrize.MastersLost or GymPrize.MachineLost or GymPrize.MachinesLost or GymPrize.Theft or GymPrize.TwinTheft or GymPrize.TeamTheft or GymPrize.Sack,
        GymPrize.SpecialBalls => bad is GymPrize.BallsLost or GymPrize.HalfSupplies,
        GymPrize.Berries => bad is GymPrize.BerriesLost,
        GymPrize.Elixirs => bad is GymPrize.RemediesLost or GymPrize.HalfSupplies,
        GymPrize.Friendship => bad is GymPrize.Hated,
        GymPrize.StarAbility or GymPrize.TwinStar or GymPrize.PickAbility or GymPrize.AbilityCapsule or GymPrize.AbilityPatch => bad is GymPrize.HeavyAbility or GymPrize.DullAbility or GymPrize.TwinHeavy or GymPrize.TwinDull,
        GymPrize.Money or GymPrize.Fortune => bad is GymPrize.HalfMoney or GymPrize.Ruin or GymPrize.Plunder or GymPrize.Toll,
        GymPrize.HigherCap or GymPrize.HighestCap => Step(bad) != 0,
        GymPrize.Power or GymPrize.TwinPower => bad is GymPrize.Theft or GymPrize.TwinTheft or GymPrize.TeamTheft,
        GymPrize.Machine or GymPrize.TwinMachines or GymPrize.TripleMachines => bad is GymPrize.MachineLost or GymPrize.MachinesLost or GymPrize.Sack,
        GymPrize.MasterBall or GymPrize.TripleBall or GymPrize.Balls => bad is GymPrize.MastersLost or GymPrize.BallsLost or GymPrize.Plunder or GymPrize.HalfSupplies,
        GymPrize.Remedies => bad is GymPrize.RemediesLost or GymPrize.Plunder or GymPrize.HalfSupplies,
        GymPrize.Relief => bad is GymPrize.Death or GymPrize.Injury or GymPrize.TwinInjury or GymPrize.LongInjury or GymPrize.TwinLongInjury or GymPrize.TwinDeath or GymPrize.BestDeath or GymPrize.DeathInjury or GymPrize.BestInjury or GymPrize.BestExile,
        _ => false,
    };

    // The cards of this badge, with what each one would do. The luck of each thing is its own, so the same ones come back after loading
    // a save from before, as long as they are possible. What is bad never falls on whoever got what is good.
    public IReadOnlyList<Bargain> Deal(int number, AzaharGymSave save, int level, IReadOnlyList<int>? caps)
    {
        int seed = Of(number).Seed;
        int Salt(GymPrize prize) => 0x3CA2 + 7919 * ((int)prize + 1);
        double Luck(GymPrize prize, int more) => new Random(seed ^ Salt(prize) ^ more).NextDouble();
        var cards = new List<Bargain>();
        bool shield = Omened(number, GymPrize.Shield), curse = Omened(number, GymPrize.Curse);
        int size = Omened(number, GymPrize.BigHand) ? BigHandSize : HandSize;
        foreach (var (good, _, worth) in Gains.OrderByDescending(gain => Math.Pow(Luck(gain.Prize, 0x71), 1.0 / gain.Weight)))
        {
            if (cards.Count == size) break;
            if (!Possible(good, number, save, [], caps)) continue;
            var better = save.Copy();
            var gain = Apply(number, good, better, level, caps: caps, salt: Salt(good));
            uint[] lucky = Lucky(gain);
            GymPrize? Bad(IReadOnlyCollection<uint> safe, Func<GymPrize, bool> also) => Losses.Where(loss => worth - loss.Worth is 0 or 1 && !Opposite(good, loss.Prize) && also(loss.Prize) &&
                    cards.All(card => card.Prices.All(one => one.Bad != loss.Prize)) && Possible(loss.Prize, number, better, safe, caps))
                .OrderBy(loss => Luck(loss.Prize, (int)good << 20)).Select(loss => (GymPrize?)loss.Prize).FirstOrDefault();
            Bargain card;
            if (shield) card = new Bargain(good, GymPrize.Spared, gain, Apply(number, GymPrize.Spared, better, level), better);
            else
            {
                if (Bad(lucky, _ => true) is not { } price) continue;
                var before = better.Copy();
                card = new Bargain(good, price, gain, Apply(number, price, better, level, lucky, caps, Salt(price)), better);
                if (curse)
                {
                    // On somebody else, and not another of the same kind: one would cover the other.
                    uint[] both = [.. lucky, .. Touched(before, better)];
                    if (Bad(both, other => other != price && !(MovesCap(price) && MovesCap(other)) && !(Foretells(price) && Foretells(other))) is { } second)
                        card = card with { More = new(second, Apply(number, second, better, level, both, caps, Salt(second))) };
                }
            }
            // Whoever could change of ability, or could be chosen, is gone.
            if (Asks(good) && Abilities(better, good).Count == 0 || !Ready(number, level, card)) continue;
            cards.Add(card);
        }
        return cards;
    }

    // With the bad omen they cannot be let pass, if there is any.
    public Hand HandOf(int number, IReadOnlyList<Bargain> cards) => new(number, cards, !Omened(number, GymPrize.Forced));

    // Whoever got what is good.
    private static uint[] Lucky(Outcome gain) => [gain.Target, gain.Other?.Target ?? 0, gain.Third?.Target ?? 0];

    // Those of the team who are not as they were, and those who left the boxes.
    private static IEnumerable<uint> Touched(AzaharGymSave was, AzaharGymSave now)
    {
        var team = now.Party.Zip(now.Members).ToLookup(one => one.Second.EncryptionConstant, one => one.First);
        var boxed = now.Boxed().Select(one => one.Pokemon.EncryptionConstant).ToHashSet();
        return was.Party.Zip(was.Members).Where(one => !team[one.Second.EncryptionConstant].Any(record => record.AsSpan().SequenceEqual(one.First))).Select(one => one.Second.EncryptionConstant)
            .Concat(was.Boxed().Select(one => one.Pokemon.EncryptionConstant).Where(one => !boxed.Contains(one)));
    }

    // --- What the player chooses in a card ---

    // Species 0: it is not a Pokémon. Key: what is given back when it is the chosen one.
    public sealed record Tile(string Key, string Title, string Detail, int Species = 0);
    // Step: which question it is, when the card asks more than one.
    public sealed record Question(int Number, GymPrize Prize, string Title, string Note, IReadOnlyList<Tile> Tiles, int Step = 1)
    {
        // When it does not come from a card.
        public string? Heading { get; init; }
        public string? Leave { get; init; }
    }

    // The card with these answers. While some is missing, the next question instead. Neither: what was chosen is no longer possible.
    public (Question? Ask, Bargain? Done) Walk(int number, int level, Bargain card, IReadOnlyList<string> answers)
    {
        var after = card.After.Copy();
        var gain = card.Gain;
        Question? ask = null;
        bool lost = false;
        int step = 0;
        string? Pick(GymPrize prize, string title, string note, IEnumerable<Tile> among)
        {
            if (ask is not null || lost) return null;
            var tiles = among.ToList();
            if (step < answers.Count && tiles.Any(tile => tile.Key == answers[step])) return answers[step++];
            if (step < answers.Count || tiles.Count == 0) lost = true;
            else ask = new(number, prize, title, note, tiles, step + 1);
            return null;
        }
        static string Key(PK6 pokemon) => $"{pokemon.EncryptionConstant}:{pokemon.PID}";
        (int Slot, PK6 Pokemon)? Who(string title, string note, IEnumerable<(int Slot, PK6 Pokemon)> among, Func<PK6, string> about, GymPrize? prize = null)
        {
            var all = among.OrderBy(one => one.Slot).ToList();
            return Pick(prize ?? card.Good, title, note, all.Select(one => new Tile(Key(one.Pokemon), Name(one.Pokemon), $"Nv. {after.Level(one.Pokemon)} · {about(one.Pokemon)}", one.Pokemon.Species))) is { } key ? all.First(one => Key(one.Pokemon) == key) : null;
        }
        void Keep((int Slot, PK6 Pokemon) one)
        {
            after.SetStats(one.Pokemon);
            after.SetMember(one.Slot, one.Pokemon);
        }
        string Now(PK6 one) => after.AbilityName(after.AbilityOf(one));

        switch (card.Good)
        {
            case GymPrize.ElitePick when Who("¿Quién llega a su mejor versión?", "Genes perfectos y la naturaleza que mejor le va.", Targets(GymPrize.ElitePick, after, []), one => $"suma {one.IVTotal} de 186 en genes") is { } one:
                SetGenes(one.Pokemon, 31);
                one.Pokemon.Nature = after.BestNature(one.Pokemon);
                Keep(one);
                gain = gain with { Title = $"{Name(one.Pokemon)} llega a su mejor versión", Detail = "Genes perfectos y la naturaleza que mejor le va.", Species = one.Pokemon.Species, Target = one.Pokemon.EncryptionConstant };
                break;
            case GymPrize.NaturePick when Who("¿Para quién es la naturaleza ideal?", "Cada uno recibe la que mejor le va.", Targets(GymPrize.NaturePick, after, []), one => Describe(after.BestNature(one)).Replace("Ahora es", "pasa a ser")) is { } one:
                one.Pokemon.Nature = after.BestNature(one.Pokemon);
                Keep(one);
                gain = gain with { Title = $"Naturaleza ideal para {Name(one.Pokemon)}", Detail = Describe(one.Pokemon.Nature), Species = one.Pokemon.Species, Target = one.Pokemon.EncryptionConstant };
                break;
            case GymPrize.StarPick when Who("¿Para quién es la gran habilidad?", "Después eliges cuál. Quien evoluciona, la pierde.", Targets(GymPrize.StarPick, after, []), one => $"ahora, {Now(one)}" + (after.Evolves(one) ? ". Aún evoluciona" : "")) is { } one:
            {
                bool attacks = after.Physical(one.Pokemon);
                if (Pick(card.Good, $"¿Qué habilidad le das a {Name(one.Pokemon)}?", $"Sustituye a {Now(one.Pokemon)}.", Stars.Where(star => (attacks || !star.Attack) && star.Ability <= after.LastAbility)
                    .Select(star => new Tile(star.Ability.ToString(CultureInfo.InvariantCulture), after.AbilityName(star.Ability), star.About))) is not { } key) break;
                int ability = int.Parse(key, CultureInfo.InvariantCulture);
                after.SetAbility(one.Pokemon, ability);
                Keep(one);
                gain = gain with { Title = $"{Name(one.Pokemon)} consigue {after.AbilityName(ability)}", Detail = Stars.First(star => star.Ability == ability).About, Species = one.Pokemon.Species, Target = one.Pokemon.EncryptionConstant };
                break;
            }
            case GymPrize.TwinPatch:
            {
                var given = new List<PK6>();
                for (int patch = 1; patch <= 2; patch++)
                {
                    var able = Abilities(after, GymPrize.TwinPatch).ToDictionary(one => one.Member.Constant, one => one.Others[0]);
                    if (Who(patch == 1 ? "¿Para quién es el primer parche?" : "¿Y el segundo?", "Consigue la habilidad oculta de su especie.", Everyone(after).Where(one => able.ContainsKey(one.Pokemon.EncryptionConstant)),
                        one => $"de {Now(one)} a {able[one.EncryptionConstant].Name}") is not { } one) break;
                    after.SetAbility(one.Pokemon, able[one.Pokemon.EncryptionConstant].Id);
                    one.Pokemon.AbilityNumber = 4;
                    Keep(one);
                    given.Add(one.Pokemon);
                }
                if (given.Count == 2)
                    gain = gain with { Title = $"Habilidad oculta para {Name(given[0])} y {Name(given[1])}", Detail = $"{Now(given[0])} y {Now(given[1])}.", Species = given[0].Species, Target = given[0].EncryptionConstant, Other = new(given[1].Species, given[1].EncryptionConstant) };
                break;
            }
            case GymPrize.Impossible:
            {
                var owned = Owned(after);
                string Told(int move) => after.Moves?.Find(move) is { } known ? $"{known.Type} · {known.Category}{(known.Power > 0 ? $" · Potencia {known.Power}" : "")}" : "";
                if (Who("¿Quién aprende el movimiento imposible?", "Después eliges cuál, entre tus MT. Da igual que su especie no pueda.", Pupils(after, owned), one => string.Join(", ", Moves(one).Select(MoveName))) is not { } one) break;
                var known = Moves(one.Pokemon);
                if (Pick(card.Good, $"¿Qué aprende {Name(one.Pokemon)}?", "La MT se queda en tu mochila.", owned.Where(machine => !known.Contains(machine.Move)).DistinctBy(machine => machine.Move)
                    .Select(machine => new Tile(machine.Move.ToString(CultureInfo.InvariantCulture), MoveName(machine.Move), Told(machine.Move)))) is not { } key) break;
                int learnt = int.Parse(key, CultureInfo.InvariantCulture), place = known.Count;
                if (known.Count == 4)
                {
                    if (Pick(card.Good, $"¿Qué olvida para aprender {MoveName(learnt)}?", $"{Name(one.Pokemon)} ya sabe cuatro movimientos.",
                        known.Select((move, index) => new Tile($"olvida {index}", MoveName(move), Told(move)))) is not { } forgotten) break;
                    place = forgotten[^1] - '0';
                }
                else after.SetMoves(one.Pokemon, known); // No gaps before it.
                int pp = after.FullPp(one.Pokemon, learnt);
                switch (place)
                {
                    case 0: (one.Pokemon.Move1, one.Pokemon.Move1_PP, one.Pokemon.Move1_PPUps) = ((ushort)learnt, pp, 0); break;
                    case 1: (one.Pokemon.Move2, one.Pokemon.Move2_PP, one.Pokemon.Move2_PPUps) = ((ushort)learnt, pp, 0); break;
                    case 2: (one.Pokemon.Move3, one.Pokemon.Move3_PP, one.Pokemon.Move3_PPUps) = ((ushort)learnt, pp, 0); break;
                    default: (one.Pokemon.Move4, one.Pokemon.Move4_PP, one.Pokemon.Move4_PPUps) = ((ushort)learnt, pp, 0); break;
                }
                Keep(one);
                gain = gain with { Title = $"{Name(one.Pokemon)} aprende {MoveName(learnt)}", Detail = "Aunque su especie no pueda.", Species = one.Pokemon.Species, Target = one.Pokemon.EncryptionConstant };
                break;
            }
            case GymPrize.RevivePick:
            {
                // Not whoever has just died with this same card.
                var gone = card.Prices.SelectMany(price => Taken(price.Loss)).Select(rest => rest.Constant).ToHashSet();
                var dead = after.Dead().Where(stored => !gone.Contains(stored.Pokemon.EncryptionConstant)).OrderByDescending(stored => after.Level(stored.Pokemon)).ToList();
                if (Pick(card.Good, "¿Quién vuelve a la vida?", "Sale de Muertos y te espera en las cajas.", dead.Select(stored => new Tile(Key(stored.Pokemon), Name(stored.Pokemon),
                    $"Nv. {after.Level(stored.Pokemon)} · {string.Join(", ", Moves(stored.Pokemon).Select(MoveName))}", stored.Pokemon.Species))) is not { } key) break;
                var (from, back) = dead.First(stored => Key(stored.Pokemon) == key);
                if (after.Room() is not { } place) { lost = true; break; }
                after.Store(back, place);
                after.Clear(from);
                gain = gain with { Title = $"{Name(back)} vuelve a la vida", Detail = $"Sale de Muertos y te espera en «{after.BoxName(place.Box)}».", Species = back.Species, Revived = back, Target = back.EncryptionConstant };
                break;
            }
            case GymPrize.EggPick:
            {
                var random = new Random(Of(number).Seed ^ 0x2E66);
                var eggs = new List<PK6>();
                while (eggs.Count < 3) eggs.Add(Lay(after, level, random, not: [.. eggs.Select(egg => (int)egg.Species)]));
                if (Pick(card.Good, "¿Qué Huevo te quedas?", $"Sale al nivel {level}, con tres genes perfectos.", eggs.DistinctBy(egg => egg.Species).Select(egg => new Tile($"{egg.Species}", SpeciesOf(egg.Species), $"{(after.Hisui ? "" : $"{Now(egg)} · ")}{string.Join(", ", Moves(egg).Select(MoveName))}", egg.Species))) is not { } key) break;
                if (after.Room() is not { } place) { lost = true; break; }
                var chosen = eggs.First(egg => $"{egg.Species}" == key);
                after.Store(chosen, place);
                gain = gain with { Title = $"Un Huevo de {SpeciesOf(chosen.Species)}", Detail = $"Te espera en «{after.BoxName(place.Box)}» y sale al nivel {level}.", Species = chosen.Species };
                break;
            }
            case GymPrize.MachinePick or GymPrize.PowerPick:
            {
                bool machine = card.Good == GymPrize.MachinePick;
                string Told(int move) => after.Moves?.Find(move) is { } known ? $"{known.Type} · {known.Category}{(known.Power > 0 ? $" · Potencia {known.Power}" : "")}" : "";
                var tiles = machine ? Missing(after).Where(one => after.RoomFor(one.Item)).Select(one => new Tile($"{one.Item}", MoveName(one.Move), Told(one.Move) is { Length: > 0 } told ? told : after.ItemName(one.Item)))
                    : PowerChoices(after).Where(one => after.RoomFor(one.Item)).Select(one => new Tile($"{one.Item}", PowerName(after, one.Item), one.About + (after.Has(one.Item) > 0 ? " Ya tienes." : "")));
                if (Pick(card.Good, machine ? "¿Qué MT te llevas?" : "¿Qué objeto te llevas?", "Va a tu mochila.", tiles) is not { } key) break;
                var item = ushort.Parse(key, CultureInfo.InvariantCulture);
                after.Give(item, Amount(after, item));
                gain = gain with { Title = machine ? $"{after.ItemName(item)}: {MoveName(machines.First(one => one.Item == item).Move)}" : PowerName(after, item), Detail = "Va a tu mochila." };
                break;
            }
        }
        // Last, so that it is never whoever got what is good.
        var prices = card.Prices.ToList();
        if (prices.FindIndex(price => price.Bad == GymPrize.DeathPick) is >= 0 and var at &&
            Who("¿Quién muere?", "No podrá volver a luchar. Entre los de más nivel de tu equipo.", Doomed(after, Lucky(gain)), one => string.Join(", ", Moves(one).Select(MoveName)), GymPrize.DeathPick) is { } doomed)
        {
            after.Bury(doomed.Slot);
            prices[at] = prices[at] with { Loss = new($"Muere {Name(doomed.Pokemon)}", "No puede volver a luchar.", false, doomed.Pokemon.Species, Out: new(doomed.Pokemon.EncryptionConstant, doomed.Pokemon.PID, doomed.Pokemon.Species, Name(doomed.Pokemon), Forever)) };
        }
        if (after.Hisui)
        {
            gain = Told(after, gain);
            if (ask is not null) ask = ask with { Title = InHisui(ask.Title), Note = InHisui(ask.Note) };
        }
        return ask is not null ? (ask, null) : lost ? (null, null) : (null, card with { After = after, Gain = gain, Loss = prices[0].Loss, More = card.More is null ? null : prices[1] });
    }

    // Whether there is something to choose all the way to the end.
    private bool Ready(int number, int level, Bargain card)
    {
        var answers = new List<string>();
        while (true)
        {
            var (ask, done) = Walk(number, level, card, answers);
            if (ask is null) return done is not null;
            answers.Add(ask.Tiles[0].Key);
        }
    }

    // Those it takes away.
    private static IEnumerable<Rest> Taken(Outcome loss) => new[] { loss.Out, loss.Other?.Out, loss.Third?.Out }.OfType<Rest>();

    // Null: they were let pass, or there was none.
    public void Dealt(int number, int played, Bargain? card) => Change(number, medal => medal with
    {
        Dealt = played, Fallen = card?.Prices.SelectMany(price => Taken(price.Loss)).ToList() is { Count: > 0 } taken ? taken : null,
        Cap = card is null ? 0 : Step(card.Good) + card.Prices.Sum(price => price.Bad == GymPrize.FrozenCap ? price.Loss.Cap : Step(price.Bad)),
        Omens = card?.Prices.Select(price => price.Bad).Prepend(card.Good).Where(Foretells).ToList() is { Count: > 0 } omens ? omens : null,
        Pardoned = card?.Good == GymPrize.Discharge ? Wounded(number) : null,
        Rotated = card?.Good == GymPrize.Relief ? played : medal.Rotated, Resting = card?.Good == GymPrize.Relief ? [] : medal.Resting,
    });

    // It could not be done after all.
    public void Undeal(int number, Bargain card) => Change(number, medal => medal with
    {
        Dealt = null, Fallen = null, Cap = 0, Omens = null, Pardoned = null, Rotated = card.Good == GymPrize.Relief ? null : medal.Rotated,
    });

    // An ability of a species, with its place in it: 1, 2 or 4 (the hidden one).
    public sealed record Ability(int Id, string Name, int Number);
    public sealed record Able(Candidate Member, Ability Now, IReadOnlyList<Ability> Others);
    public sealed record Talents(int Number, IReadOnlyList<Able> Team, GymPrize Good = GymPrize.PickAbility);
    // What the player chose: who, and which one.
    public sealed record Talent(uint Constant, uint Pid, Ability Ability);

    // The player says who, and which ability.
    public static bool Asks(GymPrize good) => good is GymPrize.PickAbility or GymPrize.AbilityCapsule or GymPrize.AbilityPatch;

    // Those of the team that can have another ability of their species: an ordinary one, the hidden one or any, according to the prize.
    public static IReadOnlyList<Able> Abilities(AzaharGymSave save, GymPrize good) =>
        [.. Enumerable.Range(0, save.Party.Count).Select(slot => (Slot: slot, Pokemon: save.Member(slot))).Where(one => !one.Pokemon.IsEgg)
            .Select(one => new Able(Card(save, one.Slot, one.Pokemon, "Equipo"), new Ability(save.AbilityOf(one.Pokemon), save.AbilityName(save.AbilityOf(one.Pokemon)), one.Pokemon.AbilityNumber),
                [.. save.Natural(one.Pokemon).Where(other => other.Ability != save.AbilityOf(one.Pokemon) && good switch { GymPrize.AbilityCapsule => other.Number != 4, GymPrize.AbilityPatch or GymPrize.TwinPatch => other.Number == 4, _ => true }).Select(other => new Ability(other.Ability, save.AbilityName(other.Ability), other.Number))]))
            .Where(one => one.Others.Count > 0)];

    // The card with the ability already changed. Null: whoever it was is no longer there, or cannot have it.
    public static Bargain? Teach(Bargain card, Talent talent)
    {
        if (Abilities(card.After, card.Good).FirstOrDefault(one => one.Member.Constant == talent.Constant && one.Member.Pid == talent.Pid) is not { } able || !able.Others.Contains(talent.Ability)) return null;
        var after = card.After.Copy();
        var pokemon = after.Member(able.Member.Index);
        after.SetAbility(pokemon, talent.Ability.Id);
        pokemon.AbilityNumber = talent.Ability.Number;
        after.SetMember(able.Member.Index, pokemon);
        return card with { After = after, Gain = card.Gain with { Title = $"{able.Member.Name} pasa a tener {talent.Ability.Name}", Species = able.Member.Species, Target = talent.Constant } };
    }

    // --- The rotation ---

    // One that can leave or enter: Index is the place in the team, or in Entering.
    public sealed record Candidate(int Index, int Species, string Name, int Level, int Gender, bool Shiny, string Place, string Moves, string Item,
        uint Constant, uint Pid)
    {
        public string SpeciesName => SpeciesOf(Species);
    }

    // Forced: places of the team of those who had to be resting. They leave whatever the player says.
    public sealed record Plan(int Number, int Count, IReadOnlyList<Candidate> Team, IReadOnlyList<Candidate> Entering, IReadOnlyList<int> Forced,
        IReadOnlyList<Rest> Resting, IReadOnlyList<AzaharGymSave.Stored> Boxed)
    {
        public int Until => Number + RestBadges;
        public bool OnlyForced => Forced.Count == Count;
    }

    public sealed record Choice(int Leaves, int Enters);

    // With a pending badge, who has to leave and who can enter. Without one (number 0), only those who came back too early.
    // Null when there is nothing to choose: nobody can enter.
    public Plan? Prepare(int number, int badges, bool champion, AzaharGymSave save)
    {
        var resting = Resting(badges, champion);
        var team = Enumerable.Range(0, save.Party.Count).Select(slot => (Slot: slot, Pokemon: save.Member(slot))).Where(one => !one.Pokemon.IsEgg).ToList();
        var forced = team.Where(one => resting.Any(rest => Same(rest, one.Pokemon))).Select(one => one.Slot).ToList();
        var boxed = save.Boxed().Where(stored => !stored.Pokemon.IsEgg && Barred?.Invoke(save, stored.Pokemon) != true && !resting.Any(rest => Same(rest, stored.Pokemon)))
            .OrderByDescending(stored => save.Level(stored.Pokemon)).ToList();
        int wanted = number > 0 ? Math.Max(forced.Count, Math.Min(Leaving, team.Count)) : forced.Count;
        int count = Math.Min(wanted, boxed.Count);
        if (count == 0) return null;
        forced = [.. forced.Take(count)];
        return new Plan(number, count, [.. team.Select(one => Card(save, one.Slot, one.Pokemon, "Equipo"))],
            [.. boxed.Select((stored, index) => Card(save, index, stored.Pokemon, save.BoxName(stored.Place.Box)))], forced, resting, boxed);
    }

    // Those who came back too early and have nobody to take their place go to a box, unless they are the only ones who can fight.
    public IReadOnlyList<Rest> SendBack(int badges, bool champion, AzaharGymSave save)
    {
        var resting = Resting(badges, champion);
        var gone = new List<Rest>();
        for (int slot = save.Party.Count - 1; slot >= 0; slot--)
        {
            var pokemon = save.Member(slot);
            if (pokemon.IsEgg || resting.FirstOrDefault(rest => Same(rest, pokemon)) is not { } known) continue;
            bool others = save.Members.Any(member => !member.IsEgg && member.Stat_HPCurrent > 0 && !resting.Any(rest => Same(rest, member)));
            if (!others || (known.Dead ? save.Grave() : save.Room()) is not { } place) continue;
            save.Shelve(slot, place);
            gone.Add(known with { Name = Name(pokemon) });
        }
        return gone;
    }

    private static Candidate Card(AzaharGymSave save, int index, PK6 pokemon, string place) => new(index, pokemon.Species, Name(pokemon), save.Level(pokemon), pokemon.Gender,
        pokemon.IsShiny, place, string.Join(", ", new[] { pokemon.Move1, pokemon.Move2, pokemon.Move3, pokemon.Move4 }.Where(move => move != 0).Select(move => MoveName(move))),
        pokemon.HeldItem == 0 ? "" : save.ItemName((ushort)pokemon.HeldItem), pokemon.EncryptionConstant, pokemon.PID);

    public static bool Valid(Plan plan, IReadOnlyList<Choice> choices) =>
        choices.Count == plan.Count && choices.Select(choice => choice.Leaves).Distinct().Count() == plan.Count &&
        choices.Select(choice => choice.Enters).Distinct().Count() == plan.Count &&
        plan.Forced.All(slot => choices.Any(choice => choice.Leaves == slot)) &&
        choices.All(choice => plan.Team.Any(member => member.Index == choice.Leaves) && choice.Enters >= 0 && choice.Enters < plan.Entering.Count);

    // The same choice in a plan made later, wherever each one is now. Null when somebody is no longer there.
    public static IReadOnlyList<Choice>? Again(Plan was, IReadOnlyList<Choice> choices, Plan now)
    {
        static int Find(Candidate one, IReadOnlyList<Candidate> among) =>
            among.FirstOrDefault(other => other.Constant == one.Constant && other.Pid == one.Pid)?.Index ?? -1;
        var found = choices.Select(choice => new Choice(Find(was.Team.First(member => member.Index == choice.Leaves), now.Team), Find(was.Entering[choice.Enters], now.Entering))).ToList();
        return Valid(now, found) ? found : null;
    }

    // Changes them in the copy and returns those who start to rest. Whoever was already resting keeps their own badge.
    public static IReadOnlyList<Rest> Rotate(Plan plan, IReadOnlyList<Choice> choices, AzaharGymSave save)
    {
        var leaving = new List<Rest>();
        foreach (var choice in choices)
        {
            var pokemon = save.Member(choice.Leaves);
            if (!plan.Resting.Any(rest => Same(rest, pokemon)))
                leaving.Add(new Rest(pokemon.EncryptionConstant, pokemon.PID, pokemon.Species, Name(pokemon), plan.Until));
            save.Swap(choice.Leaves, plan.Boxed[choice.Enters].Place);
        }
        return leaving;
    }

    public void Rotated(int number, int played, IReadOnlyList<Rest> resting) =>
        Change(number, medal => medal with { Rotated = played, Resting = [.. resting] });

    public void Unrotate(int number) => Change(number, medal => medal with { Rotated = null, Resting = null });
}
