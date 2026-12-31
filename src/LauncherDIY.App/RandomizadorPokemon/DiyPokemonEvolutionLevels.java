import com.dabomstew.pkrandom.pokemon.Encounter;
import com.dabomstew.pkrandom.pokemon.EncounterSet;
import com.dabomstew.pkrandom.pokemon.Evolution;
import com.dabomstew.pkrandom.pokemon.EvolutionType;
import com.dabomstew.pkrandom.pokemon.IngameTrade;
import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.pokemon.StaticEncounter;
import com.dabomstew.pkrandom.pokemon.Trainer;
import com.dabomstew.pkrandom.pokemon.TrainerPokemon;
import com.dabomstew.pkrandom.romhandlers.RomHandler;

import java.util.ArrayList;
import java.util.List;
import java.util.Random;

// "Respetar el nivel de evolución" outside the wild: trainers, gifts and static encounters, starters
// and in-game trades never hand out a species before the level it evolves at. A species that is too
// evolved goes back along its original line; if that is not enough, a species of similar strength
// that is allowed at that level takes its place.
// It also works the other way: a Pokémon that has reached the level of its evolution comes already evolved
// (a Piplup at 18 is a Prinplup, at 40 an Empoleon). Evolutions without a level (stones, friendship,
// trade, a move) count from level 30. On the original line the level is this game's own (easier
// evolutions included); a random evolution also waits for the level its species needs.
final class DiyPokemonEvolutionLevels {
    private final Random random;
    private int changed;

    DiyPokemonEvolutionLevels(long seed) {
        random = new Random(seed ^ 0x45564F4C564C534CL);
    }

    int changed() {
        return changed;
    }

    void trainers(RomHandler rom, List<Trainer> trainers) {
        for (Trainer trainer : trainers) {
            for (TrainerPokemon member : trainer.pokemon) {
                // A Mega Evolution given by DiyPokemonGymRules keeps its species.
                if (member.hasMegaStone && member.canMegaEvolve()) continue;
                Pokemon fitted = fit(rom, member.pokemon, member.level);
                if (fitted == member.pokemon) continue;
                member.pokemon = fitted;
                member.forme = 0;
                member.formeSuffix = "";
                member.resetMoves = true;
                if (member.hasMegaStone) {
                    member.heldItem = 0;
                    member.hasMegaStone = false;
                }
                changed++;
            }
        }
    }

    void statics(RomHandler rom, List<StaticEncounter> encounters) {
        for (StaticEncounter encounter : encounters) {
            Pokemon fitted = fit(rom, encounter.pkmn, encounter.isEgg ? 1 : encounter.level);
            if (fitted == encounter.pkmn || !DiyPokemonStatics.allowed(encounters, encounter, fitted)) continue;
            encounter.pkmn = fitted;
            encounter.forme = 0;
            encounter.resetMoves = true;
            for (StaticEncounter linked : encounter.linkedEncounters) {
                linked.pkmn = fitted;
                linked.forme = 0;
                linked.resetMoves = true;
            }
            changed++;
        }
    }

    List<Pokemon> starters(RomHandler rom, List<Pokemon> starters, int level) {
        List<Pokemon> fitted = new ArrayList<>();
        for (Pokemon starter : starters) {
            Pokemon species = fit(rom, starter, level);
            if (species != starter) changed++;
            fitted.add(species);
        }
        return fitted;
    }

    // Trades keep the stage of the original reward: a first-stage Pokémon is replaced by a first stage.
    void trades(RomHandler rom, List<IngameTrade> trades, List<IngameTrade> original) {
        for (int i = 0; i < trades.size() && i < original.size(); i++) {
            IngameTrade trade = trades.get(i);
            int level = DiyPokemonWildRules.vanillaLevel(original.get(i).givenPokemon);
            Pokemon fitted = fit(rom, trade.givenPokemon, level);
            if (fitted == trade.givenPokemon) continue;
            trade.givenPokemon = fitted;
            changed++;
        }
    }

    static final int OTHER_EVOLUTIONS_AT = 30;

    // Wild slots evolve one by one; a horde (five slots that must share one species) evolves as a whole
    // by its lowest level.
    void wild(List<EncounterSet> areas) {
        for (EncounterSet area : areas) {
            if (area.encounters.isEmpty()) continue;
            if (area.displayName != null && area.displayName.contains("Horde")) {
                int lowest = area.encounters.stream().mapToInt(slot -> slot.level).min().getAsInt();
                Pokemon first = area.encounters.get(0).pokemon;
                Pokemon grown = grow(first, lowest);
                if (grown == first) continue;
                for (Encounter slot : area.encounters) {
                    if (slot.pokemon != first) continue;
                    slot.pokemon = grown;
                    slot.formeNumber = 0;
                    changed++;
                }
                continue;
            }
            for (Encounter slot : area.encounters) {
                Pokemon grown = grow(slot.pokemon, slot.level);
                if (grown == slot.pokemon) continue;
                slot.pokemon = grown;
                slot.formeNumber = 0;
                changed++;
            }
        }
    }

    // Follows this game's evolutions while the level allows the next stage; branches (Eevee) are random.
    // With random evolutions a stage can be stuck (Lillipup evolving at 16 into a Gothitelle that is not
    // allowed before 41): growth only ends on a stage that has no evolution left at its level.
    Pokemon grow(Pokemon pokemon, int level) {
        return grow(pokemon, level, 0);
    }

    private Pokemon grow(Pokemon pokemon, int level, int depth) {
        if (pokemon == null || depth > 4) return pokemon;
        List<Pokemon> settled = new ArrayList<>();
        for (Pokemon next : nextStages(pokemon, level)) {
            Pokemon grown = grow(next, level, depth + 1);
            if (!pending(grown, level) && !settled.contains(grown)) settled.add(grown);
        }
        return settled.isEmpty() ? pokemon : settled.get(random.nextInt(settled.size()));
    }

    static List<Pokemon> nextStages(Pokemon pokemon, int level) {
        List<Pokemon> next = new ArrayList<>();
        for (Evolution evolution : pokemon.evolutionsFrom) {
            if (evolution.to == null || evolution.to == pokemon || evolution.to.actuallyCosmetic ||
                    evolution.type == EvolutionType.LEVEL_IS_EXTRA || next.contains(evolution.to)) continue;
            // On the original line this game's level rules (easier evolutions: Pupitar at 40, not 55).
            boolean natural = DiyPokemonWildRules.vanillaPrevious(evolution.to) == pokemon;
            int required = natural ? 1 : DiyPokemonWildRules.requiredLevel(evolution.to);
            if (level >= Math.max(evolvesAt(evolution), required)) next.add(evolution.to);
        }
        return next;
    }

    // This species has an evolution its level has already reached.
    static boolean pending(Pokemon pokemon, int level) {
        for (Evolution evolution : pokemon.evolutionsFrom)
            if (evolution.to != null && evolution.to != pokemon && !evolution.to.actuallyCosmetic &&
                    evolution.type != EvolutionType.LEVEL_IS_EXTRA && level >= evolvesAt(evolution)) return true;
        return false;
    }

    static int evolvesAt(Evolution evolution) {
        return evolution.type.usesLevel() && evolution.extraInfo > 0 ? evolution.extraInfo : OTHER_EVOLUTIONS_AT;
    }

    Pokemon fit(RomHandler rom, Pokemon pokemon, int level) {
        Pokemon fitted = fitDown(rom, pokemon, level);
        return grow(fitted, Math.max(1, level));
    }

    private Pokemon fitDown(RomHandler rom, Pokemon pokemon, int level) {
        if (pokemon == null || DiyPokemonWildRules.requiredLevel(pokemon) <= Math.max(1, level)) return pokemon;
        Pokemon current = pokemon;
        while ((current = DiyPokemonWildRules.vanillaPrevious(current)) != null) {
            if (DiyPokemonWildRules.requiredLevel(current) <= Math.max(1, level)) return current;
        }
        int power = pokemon.bstForPowerLevels();
        List<Pokemon> allowed = new ArrayList<>();
        int closest = Integer.MAX_VALUE;
        for (Pokemon candidate : rom.getPokemon()) {
            if (candidate == null || candidate.actuallyCosmetic || candidate.isLegendary() || candidate.isUltraBeast()) continue;
            if (DiyPokemonWildRules.requiredLevel(candidate) > Math.max(1, level)) continue;
            allowed.add(candidate);
            closest = Math.min(closest, Math.abs(candidate.bstForPowerLevels() - power));
        }
        final int limit = closest + 25;
        allowed.removeIf(candidate -> Math.abs(candidate.bstForPowerLevels() - power) > limit);
        return allowed.isEmpty() ? pokemon : allowed.get(random.nextInt(allowed.size()));
    }
}
