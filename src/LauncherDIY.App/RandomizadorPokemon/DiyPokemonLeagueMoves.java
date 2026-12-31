import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.pokemon.Trainer;
import com.dabomstew.pkrandom.pokemon.TrainerPokemon;
import com.dabomstew.pkrandom.romhandlers.RomHandler;

import java.util.List;
import java.util.Random;
import java.util.function.Predicate;

// The Elite Four and the Champion always bring usable moves, never a Growl or a Splash: neither fully random moves nor
// the random learnset of their Pokemon decide for them. It is not a competitive set, only one that puts up a fight.
final class DiyPokemonLeagueMoves {
    private DiyPokemonLeagueMoves() { }

    // Kanto's Champion is the rival, and Red or Cynthia after the League are tagged UBER. The trainers of generation 1
    // have no moves of their own: they always use the ones of their level.
    static boolean applies(RomHandler rom, Trainer trainer) {
        String tag = trainer.tag;
        if (tag == null || rom.generationOfPokemon() == 1) return false;
        if (tag.startsWith("ELITE") || tag.startsWith("CHAMPION") || tag.startsWith("UBER")) return true;
        String name = rom.getROMName();
        return tag.startsWith("RIVAL8") && (name.contains("Fire Red") || name.contains("Leaf Green"));
    }

    static void apply(RomHandler rom, List<Trainer> trainers, long seed) {
        apply(rom, trainers, seed, trainer -> applies(rom, trainer));
    }

    static void apply(RomHandler rom, List<Trainer> trainers, long seed, Predicate<Trainer> wanted) {
        DiyPokemonUsableMoves usable = new DiyPokemonUsableMoves(rom);
        for (Trainer trainer : trainers) {
            if (!wanted.test(trainer)) continue;
            trainer.setPokemonHaveCustomMoves(true);
            for (int slot = 0; slot < trainer.pokemon.size(); slot++) {
                TrainerPokemon pokemon = trainer.pokemon.get(slot);
                // Deterministic per trainer, slot and species, so repeated saves keep the same moves.
                long mixed = (seed ^ 0x4C454147L) * 0x9E3779B97F4A7C15L + trainer.index * 0xC2B2AE3D27D4EB4FL +
                    slot * 1000L + pokemon.pokemon.number;
                Random random = new Random(mixed ^ (mixed >>> 29));
                Pokemon form = pokemon.forme > 0 ? rom.getAltFormeOfPokemon(pokemon.pokemon, pokemon.forme) : pokemon.pokemon;
                pokemon.moves = usable.moveset(random, form == null ? pokemon.pokemon : form);
                pokemon.resetMoves = false;
            }
        }
    }
}
