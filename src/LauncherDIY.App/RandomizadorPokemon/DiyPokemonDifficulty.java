import com.dabomstew.pkrandom.RomFunctions;
import com.dabomstew.pkrandom.pokemon.Move;
import com.dabomstew.pkrandom.pokemon.MoveLearnt;
import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.pokemon.Trainer;
import com.dabomstew.pkrandom.pokemon.TrainerPokemon;
import com.dabomstew.pkrandom.romhandlers.RomHandler;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.Random;
import java.util.Set;

// How hard every rival is, with one choice: the levels of their Pokemon, how well trained these are, what they hold and,
// in the hardest one, the moves of the important trainers. Generation 1 only has levels, and generation 2 keeps each
// trainer in its place of the ROM, where a new item or move would not fit.
final class DiyPokemonDifficulty {
    // The first ones, against a starter that has just been chosen, stay as they are.
    private static final int FIRST_LEVEL = 5;
    // Before this level four strong moves would be too much for anybody.
    private static final int MOVES_LEVEL = 20;
    private static final int BEST = 31, MIDDLE = 15;

    // They do suit any Pokemon, but hardly change a battle.
    private static final List<String> WEAK = Arrays.asList("CHERI ", "CHESTO ", "PECHA ", "RAWST ", "ASPEAR ", "LEPPA ", "PERSIM ", "ORAN ", "BERRY JUICE",
        "WHITE HERB", "MENTAL HERB");

    private enum Kind { EASY, HARD, EXTREME }

    private final Kind kind;
    private final long seed;
    private boolean raised;

    private DiyPokemonDifficulty(Kind kind, long seed) {
        this.kind = kind;
        this.seed = seed;
    }

    // Null: as in the original game.
    static DiyPokemonDifficulty of(Set<String> selected, long seed) {
        return selected.contains("ExtremeRivals") ? new DiyPokemonDifficulty(Kind.EXTREME, seed)
            : selected.contains("HardRivals") ? new DiyPokemonDifficulty(Kind.HARD, seed)
            : selected.contains("EasyRivals") ? new DiyPokemonDifficulty(Kind.EASY, seed) : null;
    }

    static int count(Set<String> selected) {
        int count = 0;
        for (String option : new String[] {"EasyRivals", "HardRivals", "ExtremeRivals"}) if (selected.contains(option)) count++;
        return count;
    }

    // Only once: the randomizer reads back and writes the trainers several times.
    void levels(List<Trainer> trainers) {
        if (raised) return;
        raised = true;
        int percent = kind == Kind.EASY ? 90 : kind == Kind.HARD ? 110 : 120;
        for (Trainer trainer : trainers)
            for (TrainerPokemon pokemon : trainer.pokemon)
                if (pokemon.level > FIRST_LEVEL)
                    pokemon.level = Math.max(FIRST_LEVEL, Math.min(100, (pokemon.level * percent + 50) / 100));
    }

    void train(RomHandler rom, List<Trainer> trainers) {
        int generation = rom.generationOfPokemon();
        if (generation < 3) return;
        if (kind == Kind.EXTREME)
            DiyPokemonLeagueMoves.apply(rom, trainers, seed, trainer -> strong(trainer) && highest(trainer).level >= MOVES_LEVEL);
        Map<Integer, List<MoveLearnt>> learnsets = kind == Kind.EASY ? null : rom.getMovesLearnt();
        List<Move> moves = rom.getMoves();
        for (Trainer trainer : trainers) {
            if (kind != Kind.EASY && first(trainer)) continue;
            boolean strong = strong(trainer);
            for (TrainerPokemon pokemon : trainer.pokemon) {
                values(rom, pokemon, kind == Kind.EASY ? 0 : strong || kind == Kind.EXTREME ? BEST : MIDDLE);
                if (generation == 7) effort(pokemon, kind == Kind.EXTREME || strong);
            }
            if (kind == Kind.EASY) {
                for (TrainerPokemon pokemon : trainer.pokemon) if (!keeps(pokemon)) give(pokemon, 0);
            } else if (strong) {
                List<Integer> given = new ArrayList<>();
                for (int slot = 0; slot < trainer.pokemon.size(); slot++) item(rom, trainer, slot, moves, learnsets, given);
            } else if (kind == Kind.EXTREME && !trainer.pokemon.isEmpty()) {
                item(rom, trainer, trainer.pokemon.indexOf(highest(trainer)), moves, learnsets, new ArrayList<>());
            }
        }
    }

    // Leaders, rivals, villains and the League, but not the first battle against the rival.
    private static boolean strong(Trainer trainer) {
        return DiyPokemonOras3ds.main(trainer) && !first(trainer) && !trainer.pokemon.isEmpty();
    }

    private static boolean first(Trainer trainer) {
        return trainer.skipImportant() || trainer.pokemon.stream().allMatch(pokemon -> pokemon.level <= FIRST_LEVEL);
    }

    private static TrainerPokemon highest(Trainer trainer) {
        TrainerPokemon highest = trainer.pokemon.get(0);
        for (TrainerPokemon pokemon : trainer.pokemon) if (pokemon.level >= highest.level) highest = pokemon;
        return highest;
    }

    // Individual values. The rest never get worse: some trainers of the original game already have good ones.
    private void values(RomHandler rom, TrainerPokemon pokemon, int value) {
        if (rom.generationOfPokemon() == 7) {
            int packed = pokemon.IVs & 0xC0000000;
            for (int stat = 0; stat < 6; stat++) {
                int now = pokemon.IVs >>> (stat * 5) & 0x1F;
                packed |= (kind == Kind.EASY ? value : Math.max(now, value)) << (stat * 5);
            }
            pokemon.IVs = packed;
            return;
        }
        // Omega Ruby and Alpha Sapphire: from 0 to 255, that ZX reads with a sign. X and Y: only its five lower bits.
        boolean hoenn = rom.generationOfPokemon() == 6 &&
            (rom.getROMName().contains("Omega Ruby") || rom.getROMName().contains("Alpha Sapphire"));
        int now = hoenn ? (pokemon.strength & 0xFF) * 31 / 255 : pokemon.IVs;
        pokemon.IVs = kind == Kind.EASY ? value : Math.max(now, value);
        if (rom.generationOfPokemon() != 6) return;
        if (hoenn) pokemon.strength = (pokemon.IVs * 255 + 30) / 31;
        else pokemon.strength = pokemon.strength & 0xE0 | pokemon.IVs;
    }

    // Effort values, that only the trainers of generation 7 have.
    private void effort(TrainerPokemon pokemon, boolean trained) {
        if (kind != Kind.EASY && !trained) return;
        boolean physical = pokemon.pokemon.attack >= pokemon.pokemon.spatk;
        byte full = (byte) (trained && kind != Kind.EASY ? 252 : 0);
        pokemon.hpEVs = (byte) (full == 0 ? 0 : 4);
        pokemon.atkEVs = physical ? full : 0;
        pokemon.spatkEVs = physical ? 0 : full;
        pokemon.defEVs = pokemon.spdefEVs = 0;
        pokemon.speedEVs = full;
    }

    // What makes it Mega Evolve or use a Z-Move stays with it.
    private static boolean keeps(TrainerPokemon pokemon) {
        return pokemon.hasZCrystal || pokemon.hasMegaStone && pokemon.canMegaEvolve();
    }

    private static void give(TrainerPokemon pokemon, int item) {
        pokemon.heldItem = item;
        pokemon.hasMegaStone = false;
    }

    // One that suits its types and its moves, different from those of the rest of its team.
    private void item(RomHandler rom, Trainer trainer, int slot, List<Move> moves, Map<Integer, List<MoveLearnt>> learnsets,
                      List<Integer> given) {
        TrainerPokemon pokemon = trainer.pokemon.get(slot);
        if (keeps(pokemon)) return;
        Pokemon form = pokemon.forme > 0 ? rom.getAltFormeOfPokemon(pokemon.pokemon, pokemon.forme) : pokemon.pokemon;
        int[] known = pokemon.resetMoves || !trainer.pokemonHaveCustomMoves() && rom.generationOfPokemon() < 7
            ? RomFunctions.getMovesAtLevel((form == null ? pokemon.pokemon : form).number, learnsets, pokemon.level) : pokemon.moves;
        List<Integer> options = new ArrayList<>(rom.getSensibleHeldItemsFor(pokemon, false, moves, known));
        options.removeIf(item -> item == null || item <= 0 || given.contains(item));
        String[] names = rom.getItemNames();
        options.removeIf(item -> item < names.length && names[item] != null && WEAK.stream().anyMatch(names[item].toUpperCase(Locale.ROOT)::startsWith));
        if (options.isEmpty()) return;
        // Deterministic per trainer, slot and species, so repeated saves keep the same item.
        long mixed = (seed ^ 0x4F424A45L) * 0x9E3779B97F4A7C15L + trainer.index * 0xC2B2AE3D27D4EB4FL + slot * 1000L +
            pokemon.pokemon.number;
        int item = options.get(new Random(mixed ^ (mixed >>> 29)).nextInt(options.size()));
        trainer.setPokemonHaveItems(true);
        give(pokemon, item);
        given.add(item);
    }
}
