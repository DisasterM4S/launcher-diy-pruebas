import com.dabomstew.pkrandom.constants.Moves;
import com.dabomstew.pkrandom.pokemon.Move;
import com.dabomstew.pkrandom.pokemon.MoveCategory;
import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.pokemon.Type;
import com.dabomstew.pkrandom.romhandlers.RomHandler;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collection;
import java.util.HashSet;
import java.util.List;
import java.util.Random;
import java.util.Set;
import java.util.function.Predicate;

// Moves worth a slot late in the game: attacks with decent power and accuracy that work on their own, and the status
// moves that change a battle. It reads the data of this variant, so random powers and types count as they end up.
final class DiyPokemonUsableMoves {
    private static final int MINIMUM_POWER = 60;
    private static final int MINIMUM_ACCURACY = 70;
    // Strong on paper only: they need a sleeping target, a berry or another move first, wait for a hit, act turns
    // later, knock out or half kill their user, or belong to a single species.
    private static final Set<Integer> UNRELIABLE = new HashSet<>(Arrays.asList(
        Moves.struggle, Moves.dreamEater, Moves.snore, Moves.selfDestruct, Moves.explosion, Moves.focusPunch,
        Moves.futureSight, Moves.doomDesire, Moves.lastResort, Moves.synchronoise, Moves.belch, Moves.hiddenPower,
        Moves.hyperspaceFury, Moves.burnUp, Moves.shellTrap, Moves.firstImpression, Moves.mindBlown));
    private static final int[] STATUS = {
        Moves.swordsDance, Moves.bulkUp, Moves.calmMind, Moves.nastyPlot, Moves.dragonDance, Moves.quiverDance,
        Moves.shellSmash, Moves.shiftGear, Moves.tailGlow, Moves.coil,
        Moves.thunderWave, Moves.toxic, Moves.willOWisp, Moves.glare, Moves.stunSpore, Moves.sleepPowder, Moves.spore,
        Moves.lovelyKiss, Moves.yawn, Moves.confuseRay, Moves.leechSeed,
        Moves.recover, Moves.softBoiled, Moves.milkDrink, Moves.slackOff, Moves.roost, Moves.moonlight,
        Moves.morningSun, Moves.synthesis, Moves.healOrder,
        Moves.reflect, Moves.lightScreen, Moves.spikes, Moves.toxicSpikes, Moves.stealthRock
    };

    private final List<Move> damaging = new ArrayList<>();
    private final List<Move> attacks = new ArrayList<>();
    private final List<Integer> status = new ArrayList<>();

    DiyPokemonUsableMoves(RomHandler rom) {
        List<Move> moves = rom.getMoves();
        for (Move move : moves) {
            // One PP: the Z-Moves, which nobody can learn.
            if (move == null || move.number <= 0 || move.category == MoveCategory.STATUS || move.pp <= 1 ||
                UNRELIABLE.contains(move.number)) continue;
            if (move.power > 1) damaging.add(move);
            if (move.power * Math.max(1, move.hitCount) >= MINIMUM_POWER && move.hitratio >= MINIMUM_ACCURACY &&
                !move.isChargeMove && !move.isRechargeMove) attacks.add(move);
        }
        for (int id : STATUS)
            if (id < moves.size() && moves.get(id) != null && moves.get(id).category == MoveCategory.STATUS) status.add(id);
    }

    boolean attack(int number) { return attacks.stream().anyMatch(move -> move.number == number); }

    boolean usable(int number) { return status.contains(number) || attack(number); }

    // The category this Pokemon hits harder with; null when both are close.
    static MoveCategory better(Pokemon pokemon) {
        if (pokemon.attack * 5 > pokemon.spatk * 6) return MoveCategory.PHYSICAL;
        if (pokemon.spatk * 5 > pokemon.attack * 6) return MoveCategory.SPECIAL;
        return null;
    }

    // An unused attack that passes the filter, from its better category if there is one. 0 when there is none.
    int attack(Random random, Predicate<Move> filter, MoveCategory better, Collection<Integer> used) {
        for (List<Move> source : Arrays.asList(attacks, damaging)) {
            List<Move> options = new ArrayList<>();
            for (Move move : source) if (!used.contains(move.number) && filter.test(move)) options.add(move);
            List<Move> preferred = new ArrayList<>();
            for (Move move : options) if (better == null || move.category == better) preferred.add(move);
            if (!preferred.isEmpty()) options = preferred;
            if (!options.isEmpty()) return options.get(random.nextInt(options.size())).number;
        }
        return 0;
    }

    // An attack of one of its own types; half of the times out of its natural level-up line when that has any.
    int ownType(Random random, Pokemon pokemon, Collection<Integer> line, Collection<Integer> used) {
        Predicate<Move> own = move -> move.type != null && (move.type == pokemon.primaryType || move.type == pokemon.secondaryType);
        boolean fromLine = random.nextBoolean();
        if (fromLine) {
            List<Integer> natural = new ArrayList<>();
            for (Move move : attacks)
                if (own.test(move) && line.contains(move.number) && !used.contains(move.number)) natural.add(move.number);
            if (!natural.isEmpty()) return natural.get(random.nextInt(natural.size()));
        }
        return attack(random, own, better(pokemon), used);
    }

    // Four different moves: an attack of each of its types, others of new types and, half of the times, a status move.
    int[] moveset(Random random, Pokemon pokemon) {
        MoveCategory better = better(pokemon);
        List<Integer> moves = new ArrayList<>();
        Set<Type> covered = new HashSet<>();
        for (Type type : new Type[] { pokemon.primaryType, pokemon.secondaryType }) {
            if (type == null || !covered.add(type)) continue;
            int move = attack(random, candidate -> candidate.type == type, better, moves);
            if (move > 0) moves.add(move);
        }
        if (!status.isEmpty() && random.nextBoolean()) moves.add(status.get(random.nextInt(status.size())));
        while (moves.size() < 4) {
            int move = attack(random, candidate -> !covered.contains(candidate.type), better, moves);
            if (move == 0) move = attack(random, candidate -> true, null, moves);
            if (move == 0) break;
            for (Move candidate : damaging) if (candidate.number == move) covered.add(candidate.type);
            moves.add(move);
        }
        java.util.Collections.shuffle(moves, random);
        int[] result = new int[4];
        for (int i = 0; i < result.length && i < moves.size(); i++) result[i] = moves.get(i);
        return result;
    }
}
