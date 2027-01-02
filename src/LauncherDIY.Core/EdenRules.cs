using System.Text.Json;
using System.Text.Json.Serialization;
using LauncherDIY.Arceus;
using PKHeX.Core;

namespace LauncherDIY.Core;

// What the other games carry in their own program, done from here in Leyendas Pokémon: Arceus: the level cap, the permanent death, one catch for each place,
// the Vials and the Wonder Trades. Whoever cannot fight goes back to the boxes, and it is only done while the player walks.
public sealed class EdenRules
{
    public sealed record Fallen(uint Constant, int Species, string Name, int Level, int Played);
    // Counts: it is the one of its place. The others can be kept, but they do not fight.
    public sealed record Catch(uint Constant, int Place, int Family, bool Counts, int Played);
    public sealed record Trade(uint Constant, int Species, int Played);
    public sealed record State(uint Trainer = 0, List<Fallen>? Dead = null, List<Catch>? Caught = null, Dictionary<uint, int>? Levels = null, List<Trade>? Trades = null, int? Vials = null)
    {
        [JsonIgnore] public List<Fallen> AllDead => Dead ?? [];
        [JsonIgnore] public List<Catch> AllCaught => Caught ?? [];
        [JsonIgnore] public List<Trade> AllTrades => Trades ?? [];
        public int LevelOf(uint constant) => Levels?.GetValueOrDefault(constant) ?? 0;
    }

    private static readonly HashSet<int> Asked = [];
    private readonly EdenGame game;
    private readonly AzaharGymRun? run;
    private readonly IGymScreen screen;
    private readonly IProgress<string> status;
    private readonly string statePath;
    private readonly bool capped, permadeath, nuzlocke, unrepeated, league;
    private readonly AzaharVials? vials;
    private readonly AzaharWonderTrades? trades;
    private readonly WildPlaces? places;
    private readonly HashSet<uint> fainting = [], told = [];
    private State state;
    private GymPlace? last;
    private int steps, settled, cap = 100;
    private bool begun, hurry;

    public static string StatePath(string romPath) => Path.Combine(Path.GetDirectoryName(romPath)!, Path.GetFileNameWithoutExtension(romPath) + " - Reglas.json");

    public static bool Needed(string romPath) => AzaharVials.Load(romPath) is not null || AzaharWonderTrades.HasPool(romPath) ||
        new[] { ArceusRules.Capped, ArceusRules.Dead, ArceusRules.Nuzlocke, ArceusRules.Text }.Any(word => ArceusRules.Has(romPath, word));

    // From the pause menu: the next time that the player walks, they choose who to trade.
    public static void AskTrade(int processId)
    {
        lock (Asked) Asked.Add(processId);
    }

    // The catches that did not spend their place (a repeated family, a shiny).
    internal static IReadOnlySet<uint> Spared(string romPath)
    {
        var all = Read(StatePath(romPath)).AllCaught;
        return all.Where(one => one.Place == 0 || !one.Counts).Select(one => one.Constant).ToHashSet();
    }

    // How many Wonder Trades are left. Null: this variant does not have them.
    public static int? TradesLeft(string romPath, int milestones)
    {
        if (!AzaharWonderTrades.HasPool(romPath)) return null;
        return Math.Max(0, 2 * milestones - Read(StatePath(romPath)).AllTrades.Count);
    }

    internal EdenRules(EdenGame game, AzaharGymRun? run, IGymScreen screen, IProgress<string> status)
    {
        (this.game, this.run, this.screen, this.status) = (game, run, screen, status);
        bool Has(string word) => ArceusRules.Has(game.RomPath, word);
        (capped, permadeath, nuzlocke, unrepeated) = (Has(ArceusRules.Capped), Has(ArceusRules.Dead), Has(ArceusRules.Nuzlocke), Has(ArceusRules.NoRepeats));
        hurry = Has(ArceusRules.Text);
        places = WildPlaces.OfGame(game.RomPath);
        league = AzaharLevelCaps.Load(game.RomPath)[8] < 100;
        vials = AzaharVials.Load(game.RomPath);
        trades = AzaharWonderTrades.Load(game.RomPath);
        statePath = StatePath(game.RomPath);
        state = Read(statePath);
        game.Written += Keep;
        if (run is not null) run.Barred = Barred;
    }

    private bool Barred(AzaharGymSave save, PK6 one) => state.AllDead.Any(dead => dead.Constant == one.EncryptionConstant) ||
        state.AllCaught.Any(caught => !caught.Counts && caught.Constant == one.EncryptionConstant) ||
        save.Level(one) > cap && state.Levels?.ContainsKey(one.EncryptionConstant) != true;

    private static State Read(string path)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<State>(File.ReadAllText(path)) ?? new() : new(); }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException) { return new(); }
    }

    private void Save(State next)
    {
        if (ReferenceEquals(next, state)) return;
        state = next;
        File.WriteAllText(statePath + ".tmp", JsonSerializer.Serialize(state));
        File.Move(statePath + ".tmp", statePath, overwrite: true);
    }

    // The wheel and the cards have their own say: who they bring back is alive again, and a level that they give is given.
    private void Keep(AzaharGymSave before, AzaharGymSave after)
    {
        var next = state;
        var buried = after.Dead().Select(one => one.Pokemon.EncryptionConstant).ToHashSet();
        foreach (var back in before.Dead().Select(one => one.Pokemon.EncryptionConstant).Where(one => !buried.Contains(one)))
            next = next with { Dead = [.. next.AllDead.Where(one => one.Constant != back)] };
        var was = Everybody(before).GroupBy(one => one.EncryptionConstant).ToDictionary(one => one.Key, one => before.Level(one.First()));
        var levels = new Dictionary<uint, int>(next.Levels ?? []);
        foreach (var one in Everybody(after))
            if (after.Level(one) is var level && was.GetValueOrDefault(one.EncryptionConstant) != level) levels[one.EncryptionConstant] = level;
        Save(next with { Levels = levels });
        settled = 0;
    }

    private static IEnumerable<PK6> Everybody(AzaharGymSave save) => save.Members.Concat(save.Boxed().Select(one => one.Pokemon));

    public async Task LookAsync(CancellationToken cancellation)
    {
        if (game.Fighting)
        {
            Watch();
            (last, steps) = (null, 0);
            return;
        }
        fainting.Clear();
        var now = game.Where();
        steps = now is not null && last is not null && GymWatch.Walked(last, now) ? steps + 1 : 0;
        last = now;
        if (now is null || steps < 2) return;
        if (hurry && game.HurryText()) hurry = false;
        Observe(now);
        if (trades is not null && Wanted())
        {
            await TradeAsync(cancellation).ConfigureAwait(false);
            (last, steps) = (null, 0);
            return;
        }
        bool camp = game.Camp;
        if (game.Glance() is not { } glance) return;
        int seen = HashCode.Combine(glance, now.Medals, camp, run?.CapChange(now.Badges) ?? 0, state.AllDead.Count);
        if (seen == settled && begun) return;
        var said = new List<Said>();
        State? kept = null;
        // First on a copy: the game only has to stop when there is something to change.
        if (game.Look() is not { } save) return;
        var trial = save.Copy();
        kept = Judge(now, camp, trial, said);
        if (!trial.Same(save))
        {
            said.Clear();
            kept = null;
            if (!game.Change((spot, after) =>
                {
                    said.Clear();
                    kept = Judge(spot, camp, after, said);
                })) return;
        }
        if (kept is null) return;
        Save(kept);
        (settled, begun) = (trial.Same(save) ? seen : 0, true);
        var corner = said.Where(one => !one.Gone && (one.Once == 0 || told.Add(one.Once))).ToList();
        foreach (var one in said.Where(one => one.Gone).Concat(corner)) status.Report($"{one.Title}. {one.Words}");
        // There is only one corner: several at once are told together.
        if (corner.Count == 1) screen.Notice(corner[0].Title, corner[0].Words);
        else if (corner.Count > 1) screen.Notice($"{corner.Count} novedades en tu equipo", string.Join(". ", corner.Select(one => one.Title)) + ".");
        if (said.Any(one => one.Gone)) await TellAsync(said.First(one => one.Gone), cancellation).ConfigureAwait(false);
    }

    // Gone: it is told over the game, that waits until the player has read it.
    internal sealed record Said(string Title, string Words, bool Gone = false, uint Once = 0);

    private async Task TellAsync(Said said, CancellationToken cancellation)
    {
        bool paused = await game.PauseAsync(cancellation).ConfigureAwait(false);
        try { await screen.TellAsync(said.Title, said.Words, [], cancellation).ConfigureAwait(false); }
        finally { await game.ResumeAsync(paused).ConfigureAwait(false); }
        (last, steps) = (null, 0);
    }

    // Who falls in the battle that goes on. Twice in a row, in case it is read while it changes.
    private void Watch()
    {
        if (!permadeath || game.BattleTeam() is not { } team || game.Played() is not { } played) return;
        var ours = game.Team()?.ToDictionary(one => one.EncryptionConstant);
        if (ours is null) return;
        foreach (var one in team)
        {
            if (one.Health > 0 || !ours.TryGetValue(one.Constant, out var member)) fainting.Remove(one.Constant);
            else if (!fainting.Add(one.Constant) && state.AllDead.All(dead => dead.Constant != one.Constant))
                Save(state with { Dead = [.. state.AllDead, new(one.Constant, member.Species, AzaharGymRun.Name(member), one.Level, played)] });
        }
    }

    // Another player is a new run, and what was done after the save that has been loaded has not happened.
    private void Observe(GymPlace now)
    {
        if (state.Trainer != now.Trainer)
        {
            begun = false;
            Save(new State(now.Trainer));
            return;
        }
        if (!state.AllDead.Any(one => one.Played > now.Played) && !state.AllCaught.Any(one => one.Played > now.Played) && !state.AllTrades.Any(one => one.Played > now.Played)) return;
        settled = 0;
        Save(state with
        {
            Dead = [.. state.AllDead.Where(one => one.Played <= now.Played)], Caught = [.. state.AllCaught.Where(one => one.Played <= now.Played)],
            Trades = [.. state.AllTrades.Where(one => one.Played <= now.Played)], Vials = null,
        });
    }

    private int Cap(GymPlace now)
    {
        if (!capped || now.Badges >= 8 && (!league || game.Has(ArceusStory.LeagueMark) == true)) return 100;
        return Math.Clamp(AzaharLevelCaps.Load(game.RomPath)[Math.Min(8, now.Badges)] + (run?.CapChange(now.Badges) ?? 0), 1, 100);
    }

    private enum Verdict { Fit, Dead, Extra, Strong }

    // Everything that the rules have to say of the game as it is. What is returned is only noted when the game has it.
    internal State Judge(GymPlace now, bool camp, AzaharGymSave save, List<Said> said)
    {
        var next = Catches(now, save, said);
        next = Vials(camp, save, next, said);
        var dead = next.AllDead.ToDictionary(one => one.Constant);
        if (permadeath)
            foreach (var member in save.Members.Where(one => one.Stat_HPCurrent == 0 && one.Stat_HPMax > 0 && !dead.ContainsKey(one.EncryptionConstant)))
            {
                var fallen = new Fallen(member.EncryptionConstant, member.Species, AzaharGymRun.Name(member), save.Level(member), now.Played);
                dead[fallen.Constant] = fallen;
                next = next with { Dead = [.. next.AllDead, fallen] };
            }
        cap = Cap(now);
        var levels = new Dictionary<uint, int>(next.Levels ?? []);
        var spent = next.AllCaught.Where(one => !one.Counts).Select(one => one.Constant).ToHashSet();
        Verdict Of(PK6 one) => dead.ContainsKey(one.EncryptionConstant) ? Verdict.Dead : spent.Contains(one.EncryptionConstant) ? Verdict.Extra
            : save.Level(one) > cap && !levels.ContainsKey(one.EncryptionConstant) ? Verdict.Strong : Verdict.Fit;

        // Those of the graveyard that somebody has taken out.
        if (permadeath)
            foreach (var stored in save.Boxed().Where(one => dead.ContainsKey(one.Pokemon.EncryptionConstant)).ToList())
                if (save.Graves(1)) save.Bury(stored);

        var verdicts = save.Members.Select(Of).ToList();
        if (verdicts.Count > 0 && verdicts.All(one => one != Verdict.Fit))
        {
            // Nobody is left to fight: the best of the boxes comes in, and the team is never empty.
            var resting = run?.Resting(now.Badges) ?? [];
            var fresh = save.Boxed().Where(one => !one.Pokemon.IsEgg && Of(one.Pokemon) == Verdict.Fit && resting.All(rest => rest.Constant != one.Pokemon.EncryptionConstant)).OrderByDescending(one => save.Level(one.Pokemon)).FirstOrDefault();
            if (fresh is not null)
            {
                var leaving = save.Member(0);
                save.Swap(0, fresh.Place);
                said.Add(new("Nadie de tu equipo puede luchar", $"{AzaharGymRun.Name(fresh.Pokemon)} sale de las cajas para seguir.", true));
                if (verdicts[0] == Verdict.Dead && save.Graves(1)) save.Bury(new AzaharGymSave.Stored(fresh.Place, leaving));
                verdicts[0] = Verdict.Fit;
            }
            else
            {
                int staying = Math.Max(0, verdicts.FindIndex(one => one != Verdict.Dead));
                if (verdicts[staying] == Verdict.Dead)
                {
                    var survivor = save.Member(staying);
                    dead.Remove(survivor.EncryptionConstant);
                    next = next with { Dead = [.. next.AllDead.Where(one => one.Constant != survivor.EncryptionConstant)] };
                    save.SetStats(survivor, healed: true);
                    save.SetMember(staying, survivor);
                    said.Add(new("Se acabó la partida", $"Ha caído todo tu equipo y no te queda nadie en las cajas. {AzaharGymRun.Name(survivor)} se queda contigo para que puedas seguir mirando Hisui.", true));
                }
                verdicts[staying] = Verdict.Fit;
            }
        }
        for (int slot = verdicts.Count - 1; slot >= 0; slot--)
        {
            if (verdicts[slot] == Verdict.Fit) continue;
            var member = save.Member(slot);
            var name = AzaharGymRun.Name(member);
            if (verdicts[slot] == Verdict.Dead)
            {
                if (!save.Graves(1)) continue;
                save.Bury(slot);
                said.Add(new($"{name} ha caído", $"Descansa en la caja «{save.BoxName(save.DeadBox)}» y no puede volver a luchar."));
                continue;
            }
            if (save.Room() is not { } room) continue;
            save.Shelve(slot, room);
            said.Add(verdicts[slot] == Verdict.Extra
                ? new($"{name} no puede luchar", $"En {PlaceOf(next, member)} ya tenías tu captura. Se queda en «{save.BoxName(room.Box)}»: cuenta para la Pokédex.")
                : new($"{name} es demasiado fuerte", $"Está al nivel {save.Level(member)} y tu tope es {cap}. Te espera en «{save.BoxName(room.Box)}» hasta que el tope llegue a su nivel."));
        }

        for (int slot = 0; slot < save.Party.Count; slot++)
        {
            var member = save.Member(slot);
            int level = save.Level(member), known = levels.GetValueOrDefault(member.EncryptionConstant);
            if (level > cap && known > 0 && level > Math.Max(cap, known))
            {
                level = Math.Max(cap, known);
                save.SetLevel(member, level);
                save.SetStats(member);
                save.SetMember(slot, member);
                said.Add(new($"{AzaharGymRun.Name(member)} ha llegado al tope", $"No pasará del nivel {level} " + (now.Badges >= 8 ? "hasta el final de la historia." : $"hasta el próximo hito: {ArceusStory.Name(now.Badges + 1)}."), Once: HashOf(member.EncryptionConstant, cap)));
            }
            if (level <= cap || known > 0) levels[member.EncryptionConstant] = level;
        }
        bool same = next.Levels is { } had && had.Count == levels.Count && !had.Except(levels).Any();
        return same ? next : next with { Levels = levels };
    }

    private static uint HashOf(uint constant, int cap) => constant ^ (uint)cap * 0x9E3779B1;

    private string PlaceOf(State noted, PK6 one) => noted.AllCaught.FirstOrDefault(caught => caught.Constant == one.EncryptionConstant) is { } caught && places?.Names.GetValueOrDefault(caught.Place) is { } name ? $"«{name}»" : "ese lugar";

    // Whoever is new and was caught by the player in a place that still had no one.
    private State Catches(GymPlace now, AzaharGymSave save, List<Said> said)
    {
        if (!nuzlocke || places is null) return state;
        var known = state.AllCaught.Select(one => one.Constant).ToHashSet();
        var fresh = save.Dead().Select(one => one.Pokemon).Concat(save.Members).Concat(save.Boxed().Select(one => one.Pokemon)).Where(one => !known.Contains(one.EncryptionConstant) &&
            one.ID32 == now.Trainer && places.Names.ContainsKey(places.At(one.MetLocation))).DistinctBy(one => one.EncryptionConstant).ToList();
        if (fresh.Count == 0) return state;
        var all = state.AllCaught.ToList();
        var families = Everybody(save).Concat(save.Dead().Select(one => one.Pokemon)).Where(one => fresh.All(other => other.EncryptionConstant != one.EncryptionConstant)).Select(one => save.Family(one.Species)).ToHashSet();
        foreach (var one in fresh)
        {
            int place = places.At(one.MetLocation), family = save.Family(one.Species);
            var (name, where) = (AzaharGymRun.Name(one), places.Names[place]);
            bool spent = all.Any(other => other.Place == place && other.Counts), repeated = unrepeated && families.Contains(family);
            // A shiny one is always welcome, and does not spend the place.
            if (one.IsShiny) all.Add(new(one.EncryptionConstant, 0, family, true, now.Played));
            else
            {
                all.Add(new(one.EncryptionConstant, place, family, !spent && !repeated, now.Played));
                // With a run already begun they would be told one after another.
                if (begun || fresh.Count == 1) said.Add(!spent && !repeated ? new($"Captura de {where}", $"{name} es tu Pokémon de este lugar: los demás que captures aquí no podrán luchar.")
                    : spent ? new($"{name} no puede luchar", $"Ya tenías tu captura de {where}. Puedes quedártelo para la Pokédex.")
                    : new($"{name} no puede luchar", $"Ya tienes uno de su familia. {where} sigue libre para otro distinto."));
            }
            families.Add(family);
        }
        return state with { Caught = all };
    }

    // One less than before: it has been used. In the village and in the camps they are filled again.
    private State Vials(bool camp, AzaharGymSave save, State noted, List<Said> said)
    {
        if (vials is null) return noted;
        int count = vials.Count(save.Bag), most = vials.Charges;
        if (noted.Vials is { } before && count < before)
        {
            for (int slot = 0; slot < save.Party.Count; slot++)
                if (save.Member(slot) is var member && (!permadeath || member.Stat_HPCurrent > 0 && noted.AllDead.All(one => one.Constant != member.EncryptionConstant)))
                    save.Heal(slot);
            said.Add(new("Vial curativo", $"Todo tu equipo se ha curado. {(count == 0 ? "No te quedan: se rellenan en la aldea y en los campamentos." : count == 1 ? "Te queda 1." : $"Te quedan {count}.")}"));
        }
        // Those that are made by hand are only good potions.
        if (count > most)
        {
            save.Take(vials.Item, count - most);
            save.Give(HyperPotion, count - most);
            count = most;
        }
        if (camp && count < most && save.Carry(vials.Item, most - count)) count = most;
        return noted.Vials == count ? noted : noted with { Vials = count };
    }

    private const ushort HyperPotion = 25;

    // --- Wonder Trades ---

    private bool Wanted()
    {
        lock (Asked) return Asked.Remove(game.ProcessId);
    }

    private async Task TradeAsync(CancellationToken cancellation)
    {
        bool paused = await game.PauseAsync(cancellation).ConfigureAwait(false);
        try
        {
            for (int tries = 0; tries < 3; tries++)
            {
                if (game.Where() is not { } now || game.Look() is not { } save) continue;
                int left = 2 * now.Badges - state.AllTrades.Count, number = state.AllTrades.Count + 1;
                if (left <= 0)
                {
                    await screen.TellAsync("No te quedan intercambios prodigiosos", now.Badges >= 8 ? "Ya los has hecho todos." : "Ganas dos con cada hito de la historia.", [], cancellation).ConfigureAwait(false);
                    return;
                }
                var dead = state.AllDead.Select(one => one.Constant).ToHashSet();
                var tiles = save.Members.Select(one => (One: one, Where: "En tu equipo")).Concat(save.Boxed().Where(one => !dead.Contains(one.Pokemon.EncryptionConstant)).Select(one => (One: one.Pokemon, Where: save.BoxName(one.Place.Box))))
                    .Select(one => new AzaharGymRun.Tile(Key(one.One), AzaharGymRun.Name(one.One), $"Nivel {save.Level(one.One)} · {one.Where}", one.One.Species)).ToList();
                int level = AzaharLevelCaps.LastLeader(game.RomPath, now.Medals);
                if (await screen.AskAsync(new(0, default, "¿A quién entregas?", $"Recibirás un Pokémon sorpresa de nivel {level}. {(left == 1 ? "Te queda 1 intercambio." : $"Te quedan {left} intercambios.")}", tiles)
                    { Heading = "Intercambio prodigioso", Leave = "_Volver al juego" }, cancellation).ConfigureAwait(false) is not { } chosen) return;
                // It may have gone on behind the window.
                if (game.Where() is not { } again || game.Look() is not { } before) continue;
                var after = before.Copy();
                trades!.Follow(state.AllTrades.Count);
                var owned = Everybody(before).Concat(before.Dead().Select(one => one.Pokemon)).Select(one => (int)one.Species).ToHashSet();
                int species = trades.Offer(level, now.Badges, owned: owned);
                var fresh = after.Egg(species, level, Random.Shared);
                fresh.Nickname = AzaharTradeNames.For(game.RomPath, number - 1);
                fresh.IsNicknamed = true;
                int slot = after.Members.ToList().FindIndex(one => Key(one) == chosen);
                string given;
                if (slot >= 0)
                {
                    given = AzaharGymRun.Name(after.Member(slot));
                    after.SetMember(slot, fresh);
                }
                else if (after.Boxed().FirstOrDefault(one => Key(one.Pokemon) == chosen) is { } stored)
                {
                    given = AzaharGymRun.Name(stored.Pokemon);
                    after.Store(fresh, stored.Place);
                }
                else continue;
                var was = state;
                // Noted first: if the file could not be written, it would come again and again.
                Save(state with { Trades = [.. state.AllTrades, new(fresh.EncryptionConstant, species, again.Played)], Levels = new(state.Levels ?? []) { [fresh.EncryptionConstant] = level } });
                if (!await game.WriteAsync(again, before, after, cancellation).ConfigureAwait(false))
                {
                    Save(was);
                    continue;
                }
                trades.Completed(species);
                var name = SpeciesName.GetSpeciesName((ushort)species, (int)LanguageID.Spanish);
                status.Report($"Intercambio prodigioso · {given} por {name}, al nivel {level}.");
                await screen.TellAsync($"¡Has recibido a {name}!", $"Se llama {fresh.Nickname}, está al nivel {level} y es {trades.Rarity(species)}. {(slot >= 0 ? "Va en tu equipo" : "Te espera en las cajas")}. {(left == 2 ? "Te queda 1 intercambio." : left > 2 ? $"Te quedan {left - 1} intercambios." : "Era el último que tenías.")}", [species], cancellation).ConfigureAwait(false);
                return;
            }
            status.Report("No se pudo hacer el intercambio. Prueba otra vez desde el menú de pausa.");
        }
        finally
        {
            if (!await game.ResumeAsync(paused).ConfigureAwait(false) && !cancellation.IsCancellationRequested) status.Report(game.StillPaused);
        }
    }

    private static string Key(PK6 one) => $"{one.EncryptionConstant:X8}{one.PID:X8}";
}
