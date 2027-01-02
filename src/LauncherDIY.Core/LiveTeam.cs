using System.Diagnostics;
using PKHeX.Core;

namespace LauncherDIY.Core;

// The team of the game that is open, as it is right now and also in the middle of a battle: what its own window shows. It only reads.
public static class LiveTeam
{
    // As the games of the DS and the 3DS number them.
    public enum Ailment { None, Paralyzed, Asleep, Frozen, Burned, Poisoned }

    public sealed record Member(int Species, string Name, int Level, int Health, int MaxHealth, Ailment Ailment, string Item, bool Shiny, bool Egg, bool Bare = false)
    {
        public bool Fainted => !Egg && Health == 0;
    }

    // Closed: no game of these is open. Silent: Azahar is, without its RPC server. Other: another edition. Empty: nothing has been loaded yet.
    public enum Situation { Closed, Silent, Other, Empty, Playing }

    public sealed record Reading(Situation Situation, IReadOnlyList<Member> Team, bool Battle)
    {
        public bool Same(Reading? other) => other is not null && (Situation, Battle) == (other.Situation, other.Battle) && Team.SequenceEqual(other.Team);
    }

    private static readonly TimeSpan Often = TimeSpan.FromMilliseconds(250), Seldom = TimeSpan.FromSeconds(1.5);
    // Halfway through a change of screen there is nothing to read for a moment: the team stays.
    private const int Patience = 8;

    public static bool Supports(string romPath) =>
        PokemonGames.ByHeader(romPath) is "OmegaRuby" or "AlphaSapphire" or "X" or "Y" || PokemonGames.IsPlatinum(romPath) || PokemonGames.IsUnova2(romPath) || PokemonGames.IsBoundless(romPath) || PokemonGames.IsArceus(romPath);

    public static async Task WatchAsync(string romPath, Action<Reading> report, CancellationToken cancellation)
    {
        using ILiveGame game = Path.GetExtension(romPath).Equals(".nds", StringComparison.OrdinalIgnoreCase) ? new LiveMelon(romPath) : PokemonGames.IsArceus(romPath) ? new LiveEden(romPath) : new AzaharShowdownSession.LiveAzahar(romPath);
        Reading? shown = null;
        int missing = 0;
        try
        {
            while (true)
            {
                Reading now;
                try { now = await game.LookAsync(cancellation).ConfigureAwait(false); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or System.Net.Sockets.SocketException) { now = Nothing(Situation.Empty); }
                bool wait = now.Situation == Situation.Empty && shown?.Situation == Situation.Playing && ++missing < Patience;
                if (!wait)
                {
                    missing = 0;
                    if (!now.Same(shown)) report(shown = now);
                }
                await Task.Delay(now.Situation is Situation.Playing || wait ? Often : Seldom, cancellation).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
    }

    internal static Reading Nothing(Situation situation) => new(situation, [], false);

    internal static Member Of(PK6 pokemon, bool boundless = false) => new(pokemon.Species, NameOf(pokemon), pokemon.Stat_Level, pokemon.Stat_HPCurrent, pokemon.Stat_HPMax,
        Numbered(pokemon.Status_Condition), ItemName(pokemon.HeldItem, boundless), pokemon.IsShiny, pokemon.IsEgg);

    // The games open their Pokémon where they are to look at them. Seen halfway, what they have now, which has no sum of its own, is noise.
    internal static Reading Seen(IReadOnlyList<Member> team, bool battle) =>
        team.All(one => one.Level is >= 1 and <= 100 && one.MaxHealth is >= 0 and < 1000 && one.Health >= 0 && one.Health <= one.MaxHealth) ? new(Situation.Playing, team, battle) : Nothing(Situation.Empty);

    private static string NameOf(PK6 pokemon) => pokemon.IsEgg ? "Huevo" : pokemon.IsNicknamed && pokemon.Nickname.Trim() is { Length: > 0 } own ? own : SpeciesName.GetSpeciesName(pokemon.Species, (int)LanguageID.Spanish);

    internal static string ItemName(int item, bool boundless) => item == 0 ? "" : boundless ? BoundlessNumbers.ItemName(item) : AzaharDeadItems.Name((ushort)item);

    // From the fifth generation on, one number for each; how long it has left goes apart.
    internal static Ailment Numbered(int state) => (state & 0xFF) is >= 1 and <= 5 and var known ? (Ailment)known : Ailment.None;

    // In the fourth, one bit for each, and the turns left in those of sleep.
    internal static Ailment Bits(int state) =>
        (state & 7) != 0 ? Ailment.Asleep : (state & 0x88) != 0 ? Ailment.Poisoned : (state & 0x10) != 0 ? Ailment.Burned : (state & 0x20) != 0 ? Ailment.Frozen : (state & 0x40) != 0 ? Ailment.Paralyzed : Ailment.None;
}

internal interface ILiveGame : IDisposable
{
    Task<LiveTeam.Reading> LookAsync(CancellationToken cancellation);
}

// Leyendas Pokémon: Arceus, in Eden.
internal sealed class LiveEden(string romPath, int? processId = null) : ILiveGame
{
    private EdenMemory? memory;
    private EdenGame? game;

    public Task<LiveTeam.Reading> LookAsync(CancellationToken cancellation) => Task.FromResult(Look());

    internal LiveTeam.Reading Look()
    {
        if (game is not null && !LiveMelon.Alive(game.ProcessId)) Dispose();
        if (memory is null)
        {
            var open = processId is { } known ? [known] : EdenMemory.Running();
            foreach (var id in open)
            {
                memory?.Dispose();
                if ((memory = EdenMemory.Open(id)) is null) continue;
                // It is only read: nobody asks for its screen.
                game = new EdenGame(id, romPath, null!, memory);
                // With several open, the one that has this game.
                if (memory.Find()) break;
            }
            if (memory is null) return LiveTeam.Nothing(LiveTeam.Situation.Closed);
        }
        if (!memory.Find() || game!.Progress() is not { Team: { Count: > 0 } team }) return LiveTeam.Nothing(LiveTeam.Situation.Empty);
        // Nobody holds items there.
        var members = team.Select(one => LiveTeam.Of(one) with { Item = "", Bare = true }).ToList();
        if (!game.Fighting || game.BattleTeam() is not { } fighters) return LiveTeam.Seen(members, game.Fighting);
        // The party does not know what happens in the battle until it ends.
        for (int slot = 0; slot < members.Count; slot++)
            if (fighters.FirstOrDefault(one => one.Constant == team[slot].EncryptionConstant) is { Most: > 0 } now)
                members[slot] = members[slot] with { Health = now.Health, MaxHealth = now.Most, Level = now.Level };
        return LiveTeam.Seen(members, true);
    }

    public void Dispose()
    {
        memory?.Dispose();
        (memory, game) = (null, null);
    }
}

// The DS games, in melonDS.
internal sealed class LiveMelon(string romPath, int? processId = null) : ILiveGame
{
    private MelonMemory? memory;
    private MelonPlay? game;
    private int opened;
    private readonly bool boundless = PokemonGames.IsBoundless(romPath);
    private readonly LiveBattle battle = new();

    public Task<LiveTeam.Reading> LookAsync(CancellationToken cancellation) => Task.FromResult(Look());

    internal LiveTeam.Reading Look()
    {
        if (!Attach() || memory is null || game is null) return LiveTeam.Nothing(LiveTeam.Situation.Closed);
        if (!memory.Find() || game.Progress() is not { Team: { Count: > 0 } team }) return LiveTeam.Nothing(LiveTeam.Situation.Empty);
        if (game is MelonGame platinum) return platinum.Live(team);
        var unova = (MelonUnovaGame)game;
        var members = team.Select(one => LiveTeam.Of(one, boundless)).ToList();
        if (!unova.Busy) battle.Over();
        else
        {
            var known = team.Select(one => new LiveBattle.Known(BoundlessNumbers.Own(one.Species), one.Stat_HPMax, one.Stat_HPCurrent, one.Stat_Level, one.IsEgg)).ToList();
            battle.Start(known);
            if (battle.Place is null && memory.Read(unova.BattleArea, MelonUnovaGame.BattleLength) is { } area) battle.Search(area, unova.BattleArea);
            if (battle.Place is { } place && battle.Read(place.Bases.Select(at => memory.Read(at, place.Length)).ToList()) is { } fighters)
                return LiveTeam.Seen(LiveBattle.Put(members, fighters, item => LiveTeam.ItemName(item, boundless)), true);
        }
        return LiveTeam.Seen(members, false);
    }

    private bool Attach()
    {
        if (opened != 0 && Alive(opened)) return memory is not null;
        Close();
        foreach (var id in processId is { } known ? [known] : Process.GetProcessesByName("melonDS").Select(process => { using (process) return process.Id; }).ToArray())
        {
            memory = MelonMemory.Open(id, romPath);
            if (memory is null) continue;
            // It is only read: nobody asks for its screen.
            game = boundless || PokemonGames.IsUnova2(romPath) ? new MelonUnovaGame(id, romPath, null!, memory) : new MelonGame(id, romPath, null!, memory);
            opened = id;
            // With several open, the one that has this game.
            if (memory.Find()) return true;
        }
        if (memory is null) return false;
        // None has it yet: the last one is not kept, in case it is another one that ends up opening it.
        Close();
        return true;
    }

    internal static bool Alive(int id)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            return !process.HasExited;
        }
        catch (ArgumentException) { return false; }
    }

    private void Close()
    {
        memory?.Dispose();
        (memory, game, opened) = (null, null, 0);
        battle.Over();
    }

    public void Dispose() => Close();
}

// In a battle, the fifth and the sixth generation keep the whole team apart until it ends: a record for each one, all of the same length and in a row, twice.
// One of the copies is what is on the screen; the other one knows how the turn ends a little before.
internal sealed class LiveBattle
{
    // How the team was when the battle began, which is how the save goes on having it.
    internal sealed record Known(int Species, int MaxHealth, int Health, int Level, bool Egg);
    internal sealed record Fighter(int Slot, int Health, int MaxHealth, int Level, int Item, LiveTeam.Ailment Ailment);
    internal sealed record Where(IReadOnlyList<uint> Bases, int Stride, IReadOnlyList<int> Slots)
    {
        public int Length => (Slots.Count - 1) * Stride + Used;
    }

    // Species, most health, health, item, item used up, ability, level; and four bytes for each state, from the second one.
    private const int MaxAt = 2, HealthAt = 4, ItemAt = 6, LevelAt = 12, StatesAt = 0x10, Used = StatesAt + 4 * 6;
    private const int Shortest = 0x200, Longest = 0x2C0;
    // Two copies, and room for the rest of those who can be in a battle between them.
    internal const int Around = 0x4000;

    private IReadOnlyList<Known> team = [];
    private readonly Dictionary<int, int> shown = [];
    // What was left behind by a battle that is over, until something else takes its place.
    private readonly HashSet<uint> left = [];

    public Where? Place { get; private set; }

    public void Over()
    {
        if (Place is { } place) left.UnionWith(place.Bases);
        Place = null;
        shown.Clear();
    }

    // The save only changes when the battle has ended.
    public void Start(IReadOnlyList<Known> now)
    {
        if (now.SequenceEqual(team)) return;
        Over();
        team = now;
    }

    public bool Search(ReadOnlySpan<byte> data, uint start)
    {
        uint end = start + (uint)data.Length;
        var found = Find(data, start, team);
        var bases = new List<uint>();
        foreach (var at in found?.Bases ?? [])
            if (!left.Contains(at) || Untouched(data[(int)(at - start)..], found!)) bases.Add(at);
        left.RemoveWhere(at => at >= start && at < end && found?.Bases.Contains(at) != true);
        Place = bases.Count > 0 ? found! with { Bases = bases } : null;
        return Place is not null;
    }

    // Somebody else can be there with a team like this one: only the one at that address is the player's, and it is the one on the screen.
    public void Keep(uint own)
    {
        if (Place is not { } place || !place.Bases.Contains(own)) return;
        left.UnionWith(place.Bases.Where(at => at != own));
        Place = place with { Bases = [own] };
    }

    private bool Untouched(ReadOnlySpan<byte> data, Where place)
    {
        for (int i = 0; i < place.Slots.Count; i++)
            if (Word(data, i * place.Stride + HealthAt) != team[place.Slots[i]].Health) return false;
        return true;
    }

    private static int Word(ReadOnlySpan<byte> data, int at) => data[at] | data[at + 1] << 8;

    internal static Where? Find(ReadOnlySpan<byte> data, uint start, IReadOnlyList<Known> team)
    {
        // It is not known whether the eggs take a place there.
        var all = Enumerable.Range(0, team.Count).ToList();
        return Find(data, start, team, all) ?? (team.Any(one => one.Egg) && team.Any(one => !one.Egg) ? Find(data, start, team, all.Where(slot => !team[slot].Egg).ToList()) : null);
    }

    private static Where? Find(ReadOnlySpan<byte> data, uint start, IReadOnlyList<Known> team, IReadOnlyList<int> slots)
    {
        if (slots.Count == 0) return null;
        var first = team[slots[0]];
        ReadOnlySpan<byte> pattern = [(byte)first.Species, (byte)(first.Species >> 8), (byte)first.MaxHealth, (byte)(first.MaxHealth >> 8)];
        var bases = new List<uint>();
        int stride = 0;
        for (int from = 0; from < data.Length && data[from..].IndexOf(pattern) is var next && next >= 0; from += next + 1)
        {
            int at = from + next;
            if (((start + at) & 3) != 0 || !Fits(data, at, first)) continue;
            if (slots.Count == 1)
            {
                bases.Add(start + (uint)at);
                continue;
            }
            for (int step = stride > 0 ? stride : Shortest; step <= (stride > 0 ? stride : Longest); step += 4)
            {
                int i = 1;
                while (i < slots.Count && Fits(data, at + i * step, team[slots[i]])) i++;
                if (i < slots.Count) continue;
                stride = step;
                bases.Add(start + (uint)at);
                break;
            }
        }
        return bases.Count > 0 ? new(bases, stride, slots) : null;
    }

    private static bool Fits(ReadOnlySpan<byte> data, int at, Known one) =>
        at + Used <= data.Length && Word(data, at) == one.Species && Word(data, at + MaxAt) == one.MaxHealth && Word(data, at + HealthAt) <= one.MaxHealth && data[at + LevelAt] == one.Level;

    // What each copy says now. Null: they are no longer there, so the battle is over.
    public IReadOnlyList<Fighter>? Read(IReadOnlyList<byte[]?> copies)
    {
        if (Place is not { } place) return null;
        var fighters = new List<Fighter>();
        for (int i = 0; i < place.Slots.Count; i++)
        {
            int slot = place.Slots[i];
            // Someone can go up a level there, so only the species has to be the same.
            var seen = copies.Where(copy => copy?.Length >= place.Length).Select(copy => copy.AsMemory(i * place.Stride, Used)).Where(data => Alive(data.Span, team[slot])).ToList();
            if (seen.Count == 0) continue;
            var data = seen[0].Span;
            // The health moves on the screen when the last copy does.
            if (!shown.TryGetValue(slot, out var health) || seen.All(copy => Word(copy.Span, HealthAt) != health)) shown[slot] = health = Word(data, HealthAt);
            var ailment = LiveTeam.Ailment.None;
            for (int state = 1; state <= 5; state++)
                if ((data[StatesAt + 4 * state] & 7) != 0) ailment = (LiveTeam.Ailment)state;
            fighters.Add(new(slot, health, Word(data, MaxAt), data[LevelAt], Word(data, ItemAt), ailment));
        }
        // Someone may have taken the shape of another one, but not everybody.
        if (fighters.Count > 0 && fighters.Count >= place.Slots.Count - 1) return fighters;
        Over();
        return null;
    }

    private static bool Alive(ReadOnlySpan<byte> data, Known one) =>
        Word(data, 0) == one.Species && Word(data, MaxAt) is > 0 and < 1000 and var most && Word(data, HealthAt) <= most && data[LevelAt] is >= 1 and <= 100;

    internal static IReadOnlyList<LiveTeam.Member> Put(IReadOnlyList<LiveTeam.Member> team, IReadOnlyList<Fighter> fighters, Func<int, string> item) =>
        team.Select((member, slot) => fighters.FirstOrDefault(one => one.Slot == slot) is { } now && !member.Egg
            ? member with { Health = now.Health, MaxHealth = now.MaxHealth, Level = now.Level, Ailment = now.Health == 0 ? LiveTeam.Ailment.None : now.Ailment, Item = item(now.Item) } : member).ToList();
}
