import com.dabomstew.pkrandom.constants.Moves;
import com.dabomstew.pkrandom.pokemon.Move;
import com.dabomstew.pkrandom.pokemon.MoveLearnt;
import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.romhandlers.RomHandler;
import java.util.ArrayList;
import java.util.Collections;
import java.util.Comparator;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Random;
import java.util.Set;

// Completely random level-up moves: every original learning level keeps a slot, and half as many
// extra slots are spread over levels 2-100. Moves are distinct within each learnset.
// Gen 6 loads a learnset into a fixed 104-byte buffer (25 moves plus the terminator); longer
// learnsets overflow it and hang the game, e.g. at the Move Reminder.
// Whatever the game, one of the moves learned between levels 50 and 60 is an attack of the Pokemon's own type, so it
// has to run once the types of this variant are decided.
final class DiyPokemonLearnsets {
    static final int MAX_MOVES = 25;
    private static final int EXTRA_PERCENT = 50;
    private static final int FIRST_EXTRA_LEVEL = 2;
    private static final int LAST_LEVEL = 100;
    static final int OWN_TYPE_FROM = 50;
    static final int OWN_TYPE_TO = 60;

    private DiyPokemonLearnsets() { }

    static void apply(RomHandler rom, long seed) {
        DiyPokemonDamage damage = new DiyPokemonDamage(rom);
        DiyPokemonUsableMoves usable = new DiyPokemonUsableMoves(rom);
        Map<Integer, Pokemon> species = species(rom);
        List<Integer> pool = new ArrayList<>();
        for (Move move : rom.getMoves()) {
            if (move != null && move.number > 0 && move.number != Moves.struggle) pool.add(move.number);
        }
        Map<Integer, List<MoveLearnt>> learnsets = rom.getMovesLearnt();
        for (Map.Entry<Integer, List<MoveLearnt>> entry : learnsets.entrySet()) {
            List<MoveLearnt> original = entry.getValue();
            if (original == null || original.isEmpty()) continue;
            long mixed = (seed ^ 0x4C45524EL) * 0x9E3779B97F4A7C15L + entry.getKey() * 0xC2B2AE3D27D4EB4FL;
            Random random = new Random(mixed ^ (mixed >>> 29));

            List<Integer> levels = new ArrayList<>();
            for (MoveLearnt learnt : original) levels.add(learnt.level);
            int firstLevel = Integer.MAX_VALUE;
            for (int level : levels) firstLevel = Math.min(firstLevel, level);
            int room = MAX_MOVES - original.size() - (firstLevel > 1 ? 1 : 0);
            int extra = Math.max(0, Math.min(room, (original.size() * EXTRA_PERCENT + 50) / 100));
            int span = LAST_LEVEL - FIRST_EXTRA_LEVEL + 1;
            for (int i = 0; i < extra; i++) {
                // One extra level inside each equal slice of 2-100, so the new moves are spread out.
                int from = FIRST_EXTRA_LEVEL + span * i / extra;
                int to = FIRST_EXTRA_LEVEL + span * (i + 1) / extra;
                levels.add(from + random.nextInt(Math.max(1, to - from)));
            }
            Collections.sort(levels);

            List<MoveLearnt> moves = new ArrayList<>(levels.size());
            Set<Integer> used = new HashSet<>();
            // The game takes the last four eligible moves at any encounter level.
            if (levels.get(0) > 1) levels.add(0, 1);
            while (levels.size() > MAX_MOVES) levels.remove(levels.size() - 1);
            int sinceAttack = 3;
            for (int level : levels) {
                if (used.size() >= pool.size()) break;
                int move;
                do {
                    move = pool.get(random.nextInt(pool.size()));
                } while (used.contains(move));
                if (sinceAttack == 3 && !damage.direct(move)) move = damage.draw(random, used);
                sinceAttack = damage.direct(move) ? 0 : sinceAttack + 1;
                used.add(move);
                MoveLearnt learnt = new MoveLearnt();
                learnt.move = move;
                learnt.level = level;
                moves.add(learnt);
            }
            moves.sort(Comparator.comparingInt(learnt -> learnt.level));
            ownType(usable, damage, species.get(entry.getKey()), original, moves, random, true);
            entry.setValue(moves);
        }
        rom.setMovesLearnt(learnsets);
    }

    // The other consoles keep the randomizer's own learnsets; only the attack of its own type is added to them.
    static void ownTypes(RomHandler rom, Map<Integer, List<MoveLearnt>> learnsets, long seed) {
        DiyPokemonDamage damage = new DiyPokemonDamage(rom);
        DiyPokemonUsableMoves usable = new DiyPokemonUsableMoves(rom);
        Map<Integer, Pokemon> species = species(rom);
        Map<Integer, List<MoveLearnt>> natural = rom.getMovesLearnt();
        for (Map.Entry<Integer, List<MoveLearnt>> entry : learnsets.entrySet()) {
            if (entry.getValue() == null || entry.getValue().isEmpty()) continue;
            long mixed = (seed ^ 0x53544142L) * 0x9E3779B97F4A7C15L + entry.getKey() * 0xC2B2AE3D27D4EB4FL;
            startAttack(damage, entry.getValue(), new Random(mixed));
            ownType(usable, damage, species.get(entry.getKey()), natural.getOrDefault(entry.getKey(), Collections.emptyList()),
                entry.getValue(), new Random(mixed ^ (mixed >>> 29)), false);
        }
    }

    // Something to attack with from the first battle: the last of the moves it starts with, when none of them is an attack.
    private static void startAttack(DiyPokemonDamage damage, List<MoveLearnt> moves, Random random) {
        int first = moves.stream().mapToInt(learnt -> learnt.level).min().getAsInt();
        Set<Integer> used = new HashSet<>();
        MoveLearnt last = null;
        for (MoveLearnt learnt : moves) {
            used.add(learnt.move);
            if (learnt.level > Math.max(5, first)) continue;
            if (damage.direct(learnt.move)) return;
            last = learnt;
        }
        last.move = damage.draw(random, used);
    }

    private static Map<Integer, Pokemon> species(RomHandler rom) {
        Map<Integer, Pokemon> species = new HashMap<>();
        for (Pokemon pokemon : rom.getPokemonInclFormes()) if (pokemon != null) species.put(pokemon.number, pokemon);
        return species;
    }

    // Changes one move learned between levels 50 and 60 for an attack of its own type. When nothing is learned there,
    // the attack is added; a learnset that cannot grow brings its last move to that range instead, unless it is one of
    // the few it has.
    private static void ownType(DiyPokemonUsableMoves usable, DiyPokemonDamage damage, Pokemon pokemon,
                                List<MoveLearnt> natural, List<MoveLearnt> moves, Random random, boolean canGrow) {
        if (pokemon == null) return;
        Set<Integer> line = new HashSet<>();
        for (MoveLearnt learnt : natural) line.add(learnt.move);
        Set<Integer> used = new HashSet<>();
        for (MoveLearnt learnt : moves) used.add(learnt.move);
        int attack = usable.ownType(random, pokemon, line, used);
        if (attack == 0) return;

        List<MoveLearnt> range = new ArrayList<>();
        for (MoveLearnt learnt : moves)
            if (learnt.level >= OWN_TYPE_FROM && learnt.level <= OWN_TYPE_TO) range.add(learnt);
        // The rule of an attack every few levels stays: a move that is not one of those goes first.
        List<MoveLearnt> spare = new ArrayList<>();
        for (MoveLearnt learnt : range) if (!damage.direct(learnt.move)) spare.add(learnt);
        if (!spare.isEmpty()) range = spare;

        MoveLearnt chosen;
        if (!range.isEmpty()) {
            chosen = range.get(random.nextInt(range.size()));
        } else {
            int level = OWN_TYPE_FROM + random.nextInt(OWN_TYPE_TO - OWN_TYPE_FROM + 1);
            if (canGrow && moves.size() < MAX_MOVES) {
                chosen = new MoveLearnt();
                moves.add(chosen);
            } else if (moves.size() > 4) {
                // The last one that is not an attack, so as not to take away the only one it starts with.
                chosen = moves.get(moves.size() - 1);
                for (MoveLearnt learnt : moves) if (!damage.direct(learnt.move)) chosen = learnt;
            } else {
                return;
            }
            chosen.level = level;
        }
        chosen.move = attack;
        moves.sort(Comparator.comparingInt(learnt -> learnt.level));
    }
}
