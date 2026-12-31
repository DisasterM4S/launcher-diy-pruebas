import com.dabomstew.pkrandom.constants.Moves;
import com.dabomstew.pkrandom.pokemon.Move;
import com.dabomstew.pkrandom.pokemon.MoveCategory;
import com.dabomstew.pkrandom.romhandlers.RomHandler;
import java.util.*;

// Direct attacks usable on the first turn without a required item, ally, weather,
// previous move or sacrifice. A positive power alone also admits moves like Dream Eater.
final class DiyPokemonDamage {
    private static final int[] DIRECT = {
        Moves.pound, Moves.scratch, Moves.gust, Moves.wingAttack, Moves.vineWhip, Moves.tackle,
        Moves.bite, Moves.ember, Moves.flamethrower, Moves.waterGun, Moves.iceBeam, Moves.peck,
        Moves.drillPeck, Moves.thunderShock, Moves.rockThrow, Moves.confusion, Moves.quickAttack,
        Moves.swift, Moves.feintAttack, Moves.metalClaw, Moves.shadowBall, Moves.aerialAce,
        Moves.dragonClaw, Moves.mudShot, Moves.magicalLeaf, Moves.shockWave, Moves.auraSphere,
        Moves.powerGem, Moves.bulletPunch, Moves.bugBite, Moves.disarmingVoice, Moves.surf,
        Moves.thunderbolt, Moves.psychic, Moves.firePunch, Moves.icePunch, Moves.thunderPunch,
        Moves.waterPulse, Moves.psybeam, Moves.slash, Moves.crunch, Moves.bodySlam, Moves.airSlash,
        Moves.rockSlide, Moves.earthquake, Moves.bubbleBeam, Moves.acid, Moves.poisonSting,
        Moves.razorLeaf, Moves.absorb, Moves.megaDrain, Moves.gigaDrain, Moves.seedBomb,
        Moves.energyBall, Moves.darkPulse, Moves.dragonPulse, Moves.ironHead, Moves.flashCannon,
        Moves.brickBreak, Moves.crossChop, Moves.poisonJab, Moves.xScissor, Moves.signalBeam,
        Moves.shadowClaw, Moves.zenHeadbutt, Moves.moonblast, Moves.dazzlingGleam, Moves.playRough
    };
    private final List<Integer> attacks = new ArrayList<>();

    DiyPokemonDamage(RomHandler rom) {
        List<Move> moves = rom.getMoves();
        for (int id : DIRECT) {
            if (id >= moves.size()) continue;
            Move m = moves.get(id);
            if (m != null && m.category != MoveCategory.STATUS && m.power > 1 && m.pp > 0)
                attacks.add(id);
        }
        if (attacks.isEmpty()) throw new IllegalStateException("No direct attacks available");
    }

    boolean direct(int move) { return attacks.contains(move); }

    int draw(Random random, Set<Integer> used) {
        List<Integer> available = new ArrayList<>(attacks);
        available.removeAll(used);
        if (available.isEmpty()) throw new IllegalStateException("No unused direct attacks");
        return available.get(random.nextInt(available.size()));
    }
}
