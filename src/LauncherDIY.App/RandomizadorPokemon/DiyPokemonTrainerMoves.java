import com.dabomstew.pkrandom.constants.Moves;
import com.dabomstew.pkrandom.RomFunctions;
import com.dabomstew.pkrandom.pokemon.Move;
import com.dabomstew.pkrandom.pokemon.MoveCategory;
import com.dabomstew.pkrandom.pokemon.MoveLearnt;
import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.pokemon.Trainer;
import com.dabomstew.pkrandom.pokemon.TrainerPokemon;
import com.dabomstew.pkrandom.romhandlers.RomHandler;

import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import java.util.Random;

// Gives every trainer Pokemon four distinct, fully random moves, bosses included.
final class DiyPokemonTrainerMoves {
    private DiyPokemonTrainerMoves() { }

    // A trainer with moves of its own whose Pokemon has none that hurts (a Kakuna that only knows Harden) gets an attack for its
    // level, of one of its types when there is one. Those that use the moves of their level are left as in the original game.
    static int withAttack(RomHandler rom, List<Trainer> trainers, long seed) {
        if (rom.generationOfPokemon() < 2) return 0;
        List<Move> moves = rom.getMoves();
        Map<Integer, List<MoveLearnt>> learnsets = rom.getMovesLearnt();
        DiyPokemonDamage damage = new DiyPokemonDamage(rom);
        int changed = 0;
        for (Trainer trainer : trainers) {
            if (!trainer.pokemonHaveCustomMoves()) continue;
            for (int slot = 0; slot < trainer.pokemon.size(); slot++) {
                TrainerPokemon member = trainer.pokemon.get(slot);
                Pokemon form = member.forme > 0 ? rom.getAltFormeOfPokemon(member.pokemon, member.forme) : member.pokemon;
                if (form == null) form = member.pokemon;
                int[] known = member.resetMoves ? RomFunctions.getMovesAtLevel(form.number, learnsets, member.level) : member.moves;
                boolean empty = true, attack = false;
                for (int move : known) {
                    empty &= move <= 0;
                    attack |= move > 0 && move < moves.size() && moves.get(move) != null && moves.get(move).power > 0 &&
                        moves.get(move).category != MoveCategory.STATUS;
                }
                // None at all: the game uses the ones of its level.
                if (attack || empty && !member.resetMoves) continue;
                int strongest = 40 + member.level;
                List<Integer> own = new ArrayList<>(), any = new ArrayList<>();
                for (Move move : moves) {
                    if (move == null || !damage.direct(move.number) || move.power > strongest) continue;
                    any.add(move.number);
                    if (move.type != null && (move.type == form.primaryType || move.type == form.secondaryType)) own.add(move.number);
                }
                List<Integer> options = own.isEmpty() ? any : own;
                // Deterministic per trainer, slot and species, so repeated saves keep the same move.
                long mixed = (seed ^ 0x41545441434BL) * 0x9E3779B97F4A7C15L + trainer.index * 0xC2B2AE3D27D4EB4FL + slot * 1000L + form.number;
                Random random = new Random(mixed ^ (mixed >>> 29));
                int[] fixed = java.util.Arrays.copyOf(known, 4);
                int at = 3;
                for (int i = 3; i >= 0; i--) if (fixed[i] <= 0) at = i;
                fixed[at] = options.isEmpty() ? damage.draw(random, java.util.Collections.emptySet()) : options.get(random.nextInt(options.size()));
                member.moves = fixed;
                member.resetMoves = false;
                changed++;
            }
        }
        return changed;
    }

    static void apply(RomHandler rom, List<Trainer> trainers, long seed) {
        DiyPokemonDamage damage = new DiyPokemonDamage(rom);
        List<Integer> pool = new ArrayList<>();
        for (Move move : rom.getMoves()) {
            if (move != null && move.number > 0 && move.number != Moves.struggle) pool.add(move.number);
        }
        for (Trainer trainer : trainers) {
            trainer.setPokemonHaveCustomMoves(true);
            for (int slot = 0; slot < trainer.pokemon.size(); slot++) {
                TrainerPokemon pokemon = trainer.pokemon.get(slot);
                // Deterministic per trainer and slot, so repeated saves keep the same moves.
                long mixed = (seed ^ 0x4D4F5645L) * 0x9E3779B97F4A7C15L + trainer.index * 0xC2B2AE3D27D4EB4FL + slot;
                Random random = new Random(mixed ^ (mixed >>> 29));
                List<Integer> left = new ArrayList<>(pool);
                int[] moves = new int[4];
                for (int i = 0; i < moves.length; i++) {
                    moves[i] = left.remove(random.nextInt(left.size()));
                }
                if (java.util.Arrays.stream(moves).noneMatch(damage::direct))
                    moves[random.nextInt(4)] = damage.draw(random, java.util.Collections.emptySet());
                pokemon.moves = moves;
                pokemon.resetMoves = false;
            }
        }
    }
}
