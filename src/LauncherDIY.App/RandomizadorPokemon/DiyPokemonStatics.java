import com.dabomstew.pkrandom.pokemon.MegaEvolution;
import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.pokemon.StaticEncounter;
import com.dabomstew.pkrandom.romhandlers.RomHandler;

import java.util.ArrayList;
import java.util.List;
import java.util.Random;

// Event battles and gifts with a legendary or mythical Pokémon get a strong ordinary one instead: a
// non-legendary species with a base stat total from 480 to 599 that can have that level, each one used once
// while any is left. It runs after the level-fitting evolutions, which may grow a Pokémon into a legendary.
final class DiyPokemonStatics {
    static final int MIN_TOTAL = 480;
    static final int MAX_TOTAL = 600;

    private DiyPokemonStatics() { }

    static int replaceLegendaries(RomHandler rom, List<StaticEncounter> encounters, long seed) {
        Random random = new Random(seed ^ 0x4C4547454E44L);
        List<Pokemon> pool = new ArrayList<>();
        for (Pokemon pokemon : rom.getPokemon())
            if (pokemon != null && pokemon.number > 0 && !pokemon.isLegendary() && !pokemon.isUltraBeast() &&
                pokemon.bstForPowerLevels() >= MIN_TOTAL && pokemon.bstForPowerLevels() < MAX_TOTAL)
                pool.add(pokemon);
        List<Pokemon> left = new ArrayList<>(pool);
        java.util.Set<Pokemon> others = DiyPokemonDistinct.others(rom, encounters);
        left.removeIf(pokemon -> others.contains(DiyPokemonDistinct.line(pokemon)));
        int replaced = 0;
        for (StaticEncounter encounter : encounters) {
            if (encounter.pkmn == null || !encounter.pkmn.isLegendary() || pool.isEmpty()) continue;
            if (left.isEmpty()) left.addAll(pool);
            // A species that can have that level when one is left (Latios at 30 is not a Garchomp).
            List<Pokemon> fitting = new ArrayList<>();
            for (Pokemon candidate : left)
                if (DiyPokemonWildRules.requiredLevel(candidate) <= Math.max(1, encounter.level) &&
                    allowed(encounters, encounter, candidate)) fitting.add(candidate);
            // Else the strongest of those nobody else has: few of the strong ones can be at level 1.
            if (fitting.isEmpty()) {
                for (Pokemon candidate : rom.getPokemon())
                    if (candidate != null && candidate.number > 0 && !candidate.actuallyCosmetic && !DiyPokemonLegendaries.is(candidate) &&
                        candidate.bstForPowerLevels() < MAX_TOTAL && !others.contains(DiyPokemonDistinct.line(candidate)) &&
                        DiyPokemonWildRules.requiredLevel(candidate) <= Math.max(1, encounter.level) &&
                        allowed(encounters, encounter, candidate)) fitting.add(candidate);
                fitting.sort((one, other) -> Integer.compare(other.bstForPowerLevels(), one.bstForPowerLevels()));
                if (fitting.size() > 10) fitting = new ArrayList<>(fitting.subList(0, 10));
            }
            if (fitting.isEmpty())
                for (Pokemon candidate : pool) if (allowed(encounters, encounter, candidate)) fitting.add(candidate);
            if (fitting.isEmpty()) continue;
            Pokemon chosen = fitting.get(random.nextInt(fitting.size()));
            Pokemon line = DiyPokemonDistinct.line(chosen);
            left.removeIf(pokemon -> DiyPokemonDistinct.line(pokemon) == line);
            others.add(line);
            replace(encounter, chosen);
            if (encounter.linkedEncounters != null)
                for (StaticEncounter linked : encounter.linkedEncounters) replace(linked, chosen);
            replaced++;
        }
        return replaced;
    }

    // The randomizer forgets which encounters are those of the hidden grottos.
    static void grottos(List<StaticEncounter> encounters, List<StaticEncounter> written) {
        for (int i = 0; i < encounters.size() && i < written.size(); i++) {
            encounters.get(i).restrictedPool = written.get(i).restrictedPool;
            encounters.get(i).restrictedList = written.get(i).restrictedList;
        }
    }

    // The hidden grottos of Black 2 and White 2 only have some species, and the four of a group cannot be the same: the
    // randomizer would count them as one.
    static boolean allowed(List<StaticEncounter> encounters, StaticEncounter encounter, Pokemon species) {
        if (!encounter.restrictedPool) return true;
        if (!encounter.restrictedList.contains(species)) return false;
        int place = encounters.indexOf(encounter);
        for (int i = Math.max(0, place - 3); i < Math.min(encounters.size(), place + 4); i++)
            if (i != place && encounters.get(i).restrictedPool && encounters.get(i).pkmn == species) return false;
        return true;
    }

    // The places whose Pokémon Mega Evolves in the original game, because their story needs it (Korrina's Lucario in Pokémon Y,
    // that fights at the player's side): a final form that can do it at that level, with its stone, once randomized.
    static int keepMegas(RomHandler rom, List<StaticEncounter> encounters, java.util.Map<Integer, Pokemon> originals, boolean randomized, long seed) {
        int changed = 0;
        for (java.util.Map.Entry<Integer, Pokemon> entry : originals.entrySet()) {
            if (entry.getKey() >= encounters.size()) continue;
            StaticEncounter encounter = encounters.get(entry.getKey());
            // The same one as always is not a randomized one either.
            if (encounter.pkmn == entry.getValue() ? !randomized : encounter.canMegaEvolve() && !encounter.pkmn.isLegendary() &&
                DiyPokemonWildRules.requiredLevel(encounter.pkmn) <= encounter.level) continue;
            List<MegaEvolution> options = new ArrayList<>();
            for (MegaEvolution mega : rom.getMegaEvolutions())
                if (mega.method == 1 && mega.argument > 0 && mega.from != null && !mega.from.actuallyCosmetic && !mega.from.isLegendary() &&
                    mega.from != entry.getValue() && DiyPokemonWildRules.requiredLevel(mega.from) <= encounter.level) options.add(mega);
            if (options.isEmpty()) continue;
            MegaEvolution mega = options.get(new Random((seed ^ 0x4D454741L) * 0x9E3779B97F4A7C15L + entry.getKey()).nextInt(options.size()));
            replace(encounter, mega.from);
            encounter.heldItem = mega.argument;
            for (StaticEncounter linked : encounter.linkedEncounters) {
                replace(linked, mega.from);
                linked.heldItem = mega.argument;
            }
            changed++;
        }
        return changed;
    }

    private static void replace(StaticEncounter encounter, Pokemon chosen) {
        encounter.pkmn = chosen;
        encounter.forme = 0;
        encounter.heldItem = 0; // orbs and other items of the legendary
        encounter.resetMoves = true;
        encounter.restrictedPool = false;
    }

    // ZX reads an event with another forme (Primal Kyogre) as that forme and writes the number of its own record: an event that
    // nobody randomized goes back as the species and its forme.
    static List<StaticEncounter> formes(List<StaticEncounter> encounters) {
        for (StaticEncounter encounter : encounters) {
            species(encounter);
            for (StaticEncounter linked : encounter.linkedEncounters) species(linked);
        }
        return encounters;
    }

    private static void species(StaticEncounter encounter) {
        Pokemon pokemon = encounter.pkmn;
        if (pokemon == null || pokemon.formeNumber <= 0 || pokemon.baseForme == null || pokemon.baseForme == pokemon) return;
        encounter.forme = pokemon.formeNumber;
        encounter.pkmn = pokemon.baseForme;
    }
}
