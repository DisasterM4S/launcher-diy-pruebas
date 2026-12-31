import com.dabomstew.pkrandom.constants.Abilities;
import com.dabomstew.pkrandom.pokemon.MegaEvolution;
import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.pokemon.Trainer;
import com.dabomstew.pkrandom.pokemon.TrainerPokemon;
import com.dabomstew.pkrandom.romhandlers.RomHandler;

import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Random;
import java.util.Set;

// What the randomizer leaves wrong in the team of a trainer: the Mega Stone of the Pokemon that was there before, and the same
// species twice in the team of somebody important.
final class DiyPokemonTrainerTeams {
    private static final int POWER_MARGIN = 40;

    private DiyPokemonTrainerTeams() { }

    // Whoever Mega Evolves in the original game still does, with a species that can have that level. The starter that a rival
    // carries stays: it brings its own stone or none. Before the evolutions are fitted to the levels, that respect a Mega.
    static void megas(RomHandler rom, List<Trainer> trainers, boolean rivalStarter, boolean similarStrength, long seed) {
        Set<Integer> stones = new HashSet<>();
        for (MegaEvolution mega : DiyPokemonBoundless.megas(rom)) if (mega.method == 1 && mega.argument > 0) stones.add(mega.argument);
        for (Trainer trainer : trainers) {
            for (int slot = 0; slot < trainer.pokemon.size(); slot++) {
                TrainerPokemon member = trainer.pokemon.get(slot);
                if (!stones.contains(member.heldItem) || usable(member)) continue;
                boolean starter = rivalStarter && trainer.tag != null && (trainer.tag.startsWith("RIVAL") || trainer.tag.startsWith("FRIEND"));
                List<MegaEvolution> options = new ArrayList<>();
                for (MegaEvolution mega : member.pokemon.megaEvolutionsFrom)
                    if (member.forme == 0 && mega.method == 1 && mega.argument > 0) options.add(mega);
                if (options.isEmpty() && !starter) {
                    for (MegaEvolution mega : DiyPokemonBoundless.megas(rom))
                        if (mega.method == 1 && mega.argument > 0 && mega.from != null && !mega.from.actuallyCosmetic && !mega.from.isLegendary() &&
                            DiyPokemonWildRules.requiredLevel(mega.from) <= member.level && !contains(trainer, mega.from, member)) options.add(mega);
                    if (similarStrength) {
                        int closest = options.stream().mapToInt(mega -> distance(mega.from, member.pokemon)).min().orElse(0);
                        options.removeIf(mega -> distance(mega.from, member.pokemon) > closest + POWER_MARGIN);
                    }
                }
                if (options.isEmpty()) {
                    member.heldItem = 0;
                    member.hasMegaStone = false;
                    continue;
                }
                MegaEvolution mega = options.get(random(seed ^ 0x53544F4E45L, trainer, slot).nextInt(options.size()));
                if (mega.from != member.pokemon) replace(member, mega.from);
                member.heldItem = mega.argument;
                member.hasMegaStone = true;
            }
        }
    }

    // Leaders, rivals, villains and the League: the strongest of each species stays and the others become one of a similar power.
    static void repeated(RomHandler rom, List<Trainer> trainers, long seed) {
        for (Trainer trainer : trainers) {
            if (!DiyPokemonOras3ds.main(trainer)) continue;
            for (int slot = 0; slot < trainer.pokemon.size(); slot++) {
                TrainerPokemon member = trainer.pokemon.get(slot);
                if (usable(member) || !weakerCopy(trainer, slot)) continue;
                List<Pokemon> options = new ArrayList<>();
                for (Pokemon pokemon : rom.getPokemon())
                    if (pokemon != null && pokemon.number > 0 && !pokemon.actuallyCosmetic && !pokemon.isLegendary() && !pokemon.isUltraBeast() &&
                        pokemon.ability1 != Abilities.wonderGuard && pokemon.ability2 != Abilities.wonderGuard && pokemon.ability3 != Abilities.wonderGuard &&
                        DiyPokemonWildRules.requiredLevel(pokemon) <= member.level && !contains(trainer, pokemon, member)) options.add(pokemon);
                if (options.isEmpty()) continue;
                Pokemon before = member.pokemon;
                int closest = options.stream().mapToInt(pokemon -> distance(pokemon, before)).min().getAsInt();
                options.removeIf(pokemon -> distance(pokemon, before) > closest + POWER_MARGIN);
                replace(member, options.get(random(seed ^ 0x434F5059L, trainer, slot).nextInt(options.size())));
            }
        }
    }

    // Of two equal ones, the one with a Mega Stone stays, then the one with the highest level, then the last one.
    private static boolean weakerCopy(Trainer trainer, int slot) {
        TrainerPokemon member = trainer.pokemon.get(slot);
        for (int i = 0; i < trainer.pokemon.size(); i++) {
            TrainerPokemon other = trainer.pokemon.get(i);
            if (i != slot && other.pokemon.number == member.pokemon.number &&
                (usable(other) || other.level > member.level || other.level == member.level && i > slot)) return true;
        }
        return false;
    }

    private static boolean contains(Trainer trainer, Pokemon species, TrainerPokemon except) {
        for (TrainerPokemon other : trainer.pokemon) if (other != except && other.pokemon.number == species.number) return true;
        return false;
    }

    private static boolean usable(TrainerPokemon member) {
        if (member.forme != 0) return false;
        for (MegaEvolution mega : member.pokemon.megaEvolutionsFrom) if (mega.method == 1 && mega.argument > 0 && mega.argument == member.heldItem) return true;
        return false;
    }

    private static int distance(Pokemon one, Pokemon other) {
        return Math.abs(one.bstForPowerLevels() - other.bstForPowerLevels());
    }

    private static void replace(TrainerPokemon member, Pokemon species) {
        member.pokemon = species;
        member.forme = 0;
        member.formeSuffix = "";
        member.abilitySlot = 0;
        member.forcedGenderFlag = 0;
        member.resetMoves = true;
    }

    // Deterministic per trainer and slot, so repeated saves keep the same Pokemon.
    private static Random random(long seed, Trainer trainer, int slot) {
        long mixed = seed * 0x9E3779B97F4A7C15L + trainer.index * 0xC2B2AE3D27D4EB4FL + slot;
        return new Random(mixed ^ (mixed >>> 29));
    }
}
