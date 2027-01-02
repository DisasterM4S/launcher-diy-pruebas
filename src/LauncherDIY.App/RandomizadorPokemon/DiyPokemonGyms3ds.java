import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.romhandlers.RomHandler;

import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.List;

// "Equipo rotatorio", "Ruleta de medallas" and "Cartas de medalla" in Omega Ruby, Pokemon Y and Platinum. Launcher DIY does them while
// the game runs, so nothing changes in the ROM: the sidecar says which ones the variant has and the TMs worth winning.
final class DiyPokemonGyms3ds {
    private DiyPokemonGyms3ds() {}

    static boolean supports(RomHandler rom) {
        return DiyPokemonGymRules.isHoenn3ds(rom) || DiyPokemonKalos3ds.is(rom) || DiyPokemonPlatinum.is(rom) || DiyPokemonBoundless.is(rom);
    }

    static String sidecarPath(String destination) {
        File rom = new File(destination);
        String name = rom.getName();
        int dot = name.lastIndexOf('.');
        return new File(rom.getParentFile(), (dot > 0 ? name.substring(0, dot) : name) + " - Gimnasios.txt").getPath();
    }

    // Cap, dead: whether the game itself has a level cap and permadeath. Written only for the DS games: in the others it is seen in their code.
    static void writeSidecar(RomHandler rom, String destination, boolean rotation, boolean wheel, boolean cards, boolean cap, boolean dead) throws IOException {
        StringBuilder text = new StringBuilder();
        if (DiyPokemonPlatinum.is(rom) || DiyPokemonBoundless.is(rom)) {
            if (cap || DiyPokemonBoundless.is(rom)) text.append("tope\n"); // Boundless always has it.
            if (dead) text.append("muertos\n");
        }
        if (rotation) text.append("rotatorio\n");
        if (wheel) text.append("ruleta\n");
        if (cards) text.append("cartas\n");
        if (wheel || cards) {
            DiyPokemonUsableMoves usable = new DiyPokemonUsableMoves(rom);
            List<Integer> moves = rom.getTMMoves();
            for (int i = 0; i < moves.size() && (i < 100 || DiyPokemonBoundless.is(rom)); i++)
                if (usable.usable(moves.get(i))) text.append("mt ").append(item(rom, i + 1)).append(' ').append(moves.get(i)).append('\n');
        }
        // The lines of its eggs, by their first species: nobody else in the variant has them.
        if (wheel || cards) for (Pokemon egg : DiyPokemonDistinct.eggs(rom)) text.append("huevo ").append(egg.number).append('\n');
        Files.write(new File(sidecarPath(destination)).toPath(), text.toString().getBytes(StandardCharsets.US_ASCII));
    }

    // Item number of each TM in the sixth generation, the same for the 92 of the fourth and the 95 of the fifth.
    // Boundless Black 2 has its own for the rest.
    private static int item(RomHandler rom, int tm) {
        if (tm > 95 && DiyPokemonBoundless.is(rom)) return 928 + tm;
        return tm <= 92 ? 327 + tm : tm <= 95 ? 618 + tm - 93 : 690 + tm - 96;
    }
}
