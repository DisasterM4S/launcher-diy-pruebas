import com.dabomstew.pkrandom.pokemon.Encounter;
import com.dabomstew.pkrandom.pokemon.EncounterSet;
import com.dabomstew.pkrandom.pokemon.IngameTrade;
import com.dabomstew.pkrandom.pokemon.MegaEvolution;
import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.pokemon.StaticEncounter;
import com.dabomstew.pkrandom.romhandlers.RomHandler;

import java.util.ArrayList;
import java.util.Collections;
import java.util.HashSet;
import java.util.List;
import java.util.Random;
import java.util.Set;

// Nobody gets twice the same evolution line: the starters, each gift, fossil, egg and event, the surprise trades, the eggs of
// the medals and the trades of the game have lines of their own, and the wild Pokémon only come from the rest. The lines are
// chosen once, when the events are written or, without them, before the wild Pokémon. The two fan patches have more events than
// lines: there the last events repeat those of the wild, never the rest. One randomization per run of the program.
final class DiyPokemonDistinct {
    // Lines for the surprise trades: in Pokémon Y, 16 for every two badges, as the game itself does not look at what the player has.
    private static final int TRADE_LINES = 48, TRADE_LINES_PAIR = 16, EGG_LINES = 24, STRONG_EGG_LINES = 4;
    // Of every ten ordinary lines, how many can be kept away from the wild; more when all those needed fit (Pokémon Ultra Moon
    // has 242 events) and these are left.
    private static final int MOST = 6, WILD_LINES = 90;
    private static final Set<Integer> STRONG = new HashSet<>(java.util.Arrays.asList(147, 246, 371, 374, 443, 633, 704));

    private static Set<String> selected = Collections.emptySet();
    private static Random random;
    private static boolean planned, eventsSeen;
    private static int room;
    private static final Set<Pokemon> reserved = new HashSet<>(), fixedWild = new HashSet<>(), eggs = new java.util.LinkedHashSet<>(),
        spare = new HashSet<>();
    private static final List<Set<Pokemon>> traded = new ArrayList<>();

    private DiyPokemonDistinct() { }

    static void start(Set<String> options, long seed) {
        selected = options;
        random = new Random(seed ^ 0x44495354494E4354L);
        planned = eventsSeen = false;
        reserved.clear();
        fixedWild.clear();
        eggs.clear();
        spare.clear();
        traded.clear();
    }

    // The line of the original game: with random evolutions nearly all of them would be one.
    static Pokemon line(Pokemon pokemon) {
        if (pokemon == null) return null;
        while (pokemon.baseForme != null && pokemon.baseForme != pokemon) pokemon = pokemon.baseForme;
        for (Pokemon before; (before = DiyPokemonWildRules.vanillaLinePrevious(pokemon)) != null && before != pokemon; ) pokemon = before;
        return pokemon;
    }

    private static boolean wild() {
        return selected.contains("WildEncounters");
    }

    private static boolean ordinary(Pokemon pokemon) {
        return pokemon != null && pokemon.number > 0 && !pokemon.actuallyCosmetic && !DiyPokemonLegendaries.is(pokemon);
    }

    private static boolean natural(Pokemon pokemon, int level) {
        return DiyPokemonWildRules.requiredLevel(pokemon) <= Math.max(1, level) && !DiyPokemonEvolutionLevels.pending(pokemon, level);
    }

    private static Set<Pokemon> wildLines(RomHandler rom) {
        Set<Pokemon> lines = new HashSet<>();
        for (EncounterSet area : rom.getEncounters(true)) for (Encounter slot : area.encounters) lines.add(line(slot.pokemon));
        return lines;
    }

    private static Set<Pokemon> starters(RomHandler rom) {
        Set<Pokemon> lines = new java.util.LinkedHashSet<>();
        for (Pokemon starter : rom.getStarters()) if (starter != null) lines.add(line(starter));
        return lines;
    }

    private static void keep(Pokemon line) {
        if (!ordinary(line) || reserved.size() < room) reserved.add(line);
    }

    // The lines that the replacement of a legendary cannot take.
    static Set<Pokemon> others(RomHandler rom, List<StaticEncounter> encounters) {
        plan(rom, encounters);
        Set<Pokemon> taken = new HashSet<>(fixedWild);
        taken.addAll(reserved);
        for (StaticEncounter encounter : encounters) if (encounter.pkmn != null && !encounter.restrictedPool) taken.add(line(encounter.pkmn));
        return taken;
    }

    // Gifts, fossils, eggs and battles: each one a line of its own, of similar strength. Megas: the places that need a Pokémon
    // that can Mega Evolve. The hidden grottos count as wild: they can repeat those, but not the lines of the rest.
    static int statics(RomHandler rom, List<StaticEncounter> encounters, Set<Integer> megas) {
        if (eventsSeen) return 0;
        plan(rom, encounters);
        eventsSeen = true;
        boolean change = selected.contains("StaticPokemon");
        List<Integer> order = new ArrayList<>(megas), rest = new ArrayList<>();
        for (int i = 0; i < encounters.size(); i++)
            if (!megas.contains(i)) (encounters.get(i).isEgg ? order : rest).add(i);
        order.addAll(rest);
        // Those of the wild too, unless there are not enough.
        Set<Pokemon> unwanted = new HashSet<>(fixedWild);
        int changed = 0;
        for (int grottos = 0; grottos < 2; grottos++)
            for (int place : order) {
                if (place >= encounters.size()) continue;
                StaticEncounter encounter = encounters.get(place);
                if (encounter.pkmn == null || encounter.restrictedPool != (grottos == 1)) continue;
                Pokemon line = line(encounter.pkmn);
                if (change && (reserved.contains(line) || grottos == 0 && unwanted.contains(line))) {
                    boolean mega = megas.contains(place);
                    Set<Pokemon> taken = new HashSet<>(reserved);
                    taken.addAll(unwanted);
                    Pokemon other = other(rom, encounters, encounter, taken, mega);
                    if (other == null && !reserved.contains(line)) other = encounter.pkmn;
                    if (other == null) other = other(rom, encounters, encounter, reserved, mega);
                    if (other == null) continue;
                    if (other != encounter.pkmn) {
                        replace(rom, encounter, other, mega);
                        changed++;
                    }
                    line = line(other);
                }
                if (grottos == 0) keep(line);
            }
        return changed;
    }

    private static Pokemon other(RomHandler rom, List<StaticEncounter> encounters, StaticEncounter encounter, Set<Pokemon> taken, boolean mega) {
        Pokemon now = encounter.pkmn;
        int level = encounter.isEgg ? 1 : encounter.level;
        List<Pokemon> options = new ArrayList<>(), similar = new ArrayList<>();
        for (Pokemon pokemon : rom.getPokemon()) {
            if (pokemon == null || pokemon.number < 1 || pokemon.actuallyCosmetic || DiyPokemonLegendaries.is(pokemon) != DiyPokemonLegendaries.is(now) ||
                taken.contains(line(pokemon)) || !natural(pokemon, level) || mega && stone(rom, pokemon) == 0 ||
                !DiyPokemonStatics.allowed(encounters, encounter, pokemon)) continue;
            options.add(pokemon);
            if (Math.abs(pokemon.bstForPowerLevels() - now.bstForPowerLevels()) <= 60) similar.add(pokemon);
        }
        List<Pokemon> from = similar.isEmpty() ? options : similar;
        return from.isEmpty() ? null : from.get(random.nextInt(from.size()));
    }

    private static int stone(RomHandler rom, Pokemon pokemon) {
        for (MegaEvolution mega : rom.getMegaEvolutions())
            if (mega.method == 1 && mega.argument > 0 && mega.from == pokemon) return mega.argument;
        return 0;
    }

    private static void replace(RomHandler rom, StaticEncounter encounter, Pokemon other, boolean mega) {
        List<StaticEncounter> all = new ArrayList<>(encounter.linkedEncounters);
        all.add(encounter);
        for (StaticEncounter one : all) {
            one.pkmn = other;
            one.forme = 0;
            one.resetMoves = true;
            if (mega) one.heldItem = stone(rom, other);
        }
    }

    // Shares out the lines but for those of the events, which take theirs from what is left.
    private static void plan(RomHandler rom, List<StaticEncounter> statics) {
        if (planned) return;
        planned = true;
        if (!wild()) fixedWild.addAll(wildLines(rom));
        List<Pokemon> free = new ArrayList<>();
        for (Pokemon pokemon : rom.getPokemon()) if (ordinary(pokemon) && line(pokemon) == pokemon) free.add(pokemon);
        room = free.size() * MOST / 10;
        Set<Pokemon> own = starters(rom);
        int needed = own.size() + statics.size() + (selected.contains("WonderTrades") ? 4 * TRADE_LINES_PAIR : 0) +
            (selected.contains("GymWheel") || selected.contains("MedalCards") ? EGG_LINES : 0) +
            (selected.contains("Trades") ? rom.getIngameTrades().size() : 0);
        if (free.size() - needed >= WILD_LINES) room = Math.max(room, needed);
        for (Pokemon line : own) keep(line);
        free.removeAll(own);
        Collections.shuffle(free, random);
        // The events and the wild Pokémon that are those of always go last.
        Set<Pokemon> avoid = new HashSet<>(fixedWild);
        if (!selected.contains("StaticPokemon")) for (StaticEncounter encounter : statics) if (encounter.pkmn != null) avoid.add(line(encounter.pkmn));
        free.sort((one, other) -> Boolean.compare(avoid.contains(one), avoid.contains(other)));

        if (selected.contains("WonderTrades")) {
            boolean kalos = DiyPokemonKalos3ds.is(rom);
            int[] caps = DiyPokemonLevelCurve.caps(selected.contains("FasterLevels"));
            for (int pair = 0; pair < (kalos ? 4 : 1); pair++) {
                Set<Pokemon> lines = new HashSet<>();
                int first = caps[pair * 2], last = caps[kalos ? pair * 2 + 1 : 7];
                for (Pokemon pokemon : new ArrayList<>(free)) {
                    if (lines.size() == (kalos ? TRADE_LINES_PAIR : TRADE_LINES) || reserved.size() >= room) break;
                    if (!tradable(rom, pokemon, first, last, kalos)) continue;
                    lines.add(pokemon);
                    take(pokemon, free);
                }
                traded.add(lines);
            }
        }
        if (selected.contains("GymWheel") || selected.contains("MedalCards")) {
            for (Pokemon pokemon : new ArrayList<>(free))
                if (strong(rom, pokemon) && eggs.size() < STRONG_EGG_LINES && reserved.size() < room) {
                    eggs.add(pokemon);
                    take(pokemon, free);
                }
            for (Pokemon pokemon : new ArrayList<>(free)) {
                if (eggs.size() >= EGG_LINES || reserved.size() >= room) break;
                if (strong(rom, pokemon)) continue;
                eggs.add(pokemon);
                take(pokemon, free);
            }
        }
        if (selected.contains("Trades"))
            for (int i = rom.getIngameTrades().size(); i > 0 && !free.isEmpty() && reserved.size() < room; i--) {
                spare.add(free.get(0));
                take(free.get(0), free);
            }
    }

    // Pokémon Boundless Black 2 numbers the species after the fifth generation in its own way.
    private static boolean strong(RomHandler rom, Pokemon pokemon) {
        return STRONG.contains(pokemon.number) && (pokemon.number <= 649 || rom.generationOfPokemon() > 5);
    }

    private static void take(Pokemon pokemon, List<Pokemon> free) {
        reserved.add(pokemon);
        free.remove(pokemon);
    }

    // Whether the line has somebody for a surprise trade at both levels; the same one, when the trades of two badges share the list.
    private static boolean tradable(RomHandler rom, Pokemon line, int first, int last, boolean same) {
        boolean early = false, late = false;
        for (Pokemon pokemon : rom.getPokemon()) {
            if (pokemon == null || line(pokemon) != line) continue;
            int level = DiyPokemonWonderTrade3ds.tradeLevel(pokemon), evolves = level < 0 ? 0 : DiyPokemonWildRules.evolvesAt(pokemon);
            boolean one = level >= 0 && level <= first && first < evolves, other = level >= 0 && level <= last && last < evolves;
            if (same) { one &= other; other = one; }
            early |= one;
            late |= other;
        }
        return early && late;
    }

    private static void ready(RomHandler rom) {
        if (!planned) plan(rom, rom.canChangeStaticPokemon() ? rom.getStaticPokemon() : Collections.emptyList());
    }

    // The lines that never appear in the wild.
    static Set<Pokemon> reserved(RomHandler rom) {
        if (!wild()) return Collections.emptySet();
        ready(rom);
        // The events of always.
        if (!eventsSeen && rom.canChangeStaticPokemon())
            for (StaticEncounter encounter : rom.getStaticPokemon()) if (encounter.pkmn != null && !encounter.restrictedPool) keep(line(encounter.pkmn));
        eventsSeen = true;
        return reserved;
    }

    // Whether a species can come out of a surprise trade, with any badges or with these two (Pokémon Y).
    static boolean traded(RomHandler rom, Pokemon pokemon, int pair) {
        ready(rom);
        if (traded.isEmpty()) return true;
        boolean any = false;
        for (int i = 0; i < traded.size(); i++) if (pair < 0 || pair == i) any |= traded.get(i).contains(line(pokemon));
        return any;
    }

    // For the eggs that Launcher DIY gives with a badge.
    static Set<Pokemon> eggs(RomHandler rom) {
        ready(rom);
        return eggs;
    }

    // What the people of the game give in exchange, at the level of the original one, and ask for: somebody who can be caught.
    static void trades(RomHandler rom, List<IngameTrade> trades, List<IngameTrade> original) {
        if (!selected.contains("Trades")) return;
        ready(rom);
        Set<Pokemon> left = new HashSet<>(spare), caught = wildLines(rom);
        List<Pokemon> askable = new ArrayList<>();
        for (Pokemon pokemon : rom.getPokemon()) if (ordinary(pokemon) && caught.contains(line(pokemon))) askable.add(pokemon);
        for (int i = 0; i < trades.size(); i++) {
            IngameTrade trade = trades.get(i);
            int level = i < original.size() ? DiyPokemonWildRules.vanillaLevel(original.get(i).givenPokemon) : 1;
            List<Pokemon> options = new ArrayList<>();
            for (Pokemon pokemon : rom.getPokemon()) if (ordinary(pokemon) && left.contains(line(pokemon)) && natural(pokemon, level)) options.add(pokemon);
            if (!options.isEmpty()) {
                trade.givenPokemon = options.get(random.nextInt(options.size()));
                left.remove(line(trade.givenPokemon));
            }
            if (trade.requestedPokemon != null && !askable.isEmpty() && !askable.contains(trade.requestedPokemon))
                trade.requestedPokemon = askable.get(random.nextInt(askable.size()));
        }
    }
}
