import com.dabomstew.pkrandom.pokemon.Evolution;
import com.dabomstew.pkrandom.pokemon.MegaEvolution;
import com.dabomstew.pkrandom.pokemon.EvolutionType;
import com.dabomstew.pkrandom.pokemon.Move;
import com.dabomstew.pkrandom.pokemon.MoveLearnt;
import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.romhandlers.RomHandler;
import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.List;
import java.util.Map;

// Sidecar for the Move Reminder panel of Launcher DIY: the (randomized) data of every move and the level-up
// learnset of every species and form, so it can list what each Pokemon in the party or the PC can remember.
//   M number TYPE CATEGORY power accuracy pp
//   L species form level:move level:move ...
// and a second sidecar for the evolution panel with the (randomized or simplified) evolutions of the variant:
//   E fromSpecies fromForm toSpecies toForm TYPE extraInfo
//   A species form ability1 ability2 hiddenAbility   (the abilities as they are in the variant)
//   B species form hp attack defense spAtk spDef speed (the base stats as they are in the variant)
//   G species fromForm megaForm method argument       (Mega Evolutions: method 1 = held stone, 2 = known move)
final class DiyPokemonMoveData {
    private DiyPokemonMoveData() { }

    static String sidecarPath(String destination) {
        File rom = new File(destination);
        String name = rom.getName();
        int dot = name.lastIndexOf('.');
        return new File(rom.getParentFile(), (dot > 0 ? name.substring(0, dot) : name) + " - Movimientos.txt").getPath();
    }

    static String evolutionPath(String destination) {
        return sidecarPath(destination).replace(" - Movimientos.txt", " - Evoluciones.txt");
    }

    static void write(RomHandler rom, String destination) throws IOException {
        Files.write(new File(evolutionPath(destination)).toPath(), (evolutions(rom) + (DiyPokemonBoundless.is(rom) ? DiyPokemonBoundless.forms(rom) : "")).getBytes(StandardCharsets.US_ASCII));
        Files.write(new File(sidecarPath(destination)).toPath(), moves(rom).getBytes(StandardCharsets.US_ASCII));
    }

    static String moves(RomHandler rom) {
        StringBuilder text = new StringBuilder("# Launcher DIY movimientos 1\n");
        for (Move move : rom.getMoves()) {
            if (move == null || move.number <= 0) continue;
            text.append("M ").append(move.number).append(' ').append(move.type == null ? "NONE" : move.type.name())
                .append(' ').append(move.category == null ? "STATUS" : move.category.name())
                .append(' ').append(move.power).append(' ').append((int) Math.round(move.hitratio))
                .append(' ').append(move.pp).append('\n');
        }
        Map<Integer, List<MoveLearnt>> learnsets = rom.getMovesLearnt();
        for (Pokemon pokemon : rom.getPokemonInclFormes()) {
            if (pokemon == null) continue;
            List<MoveLearnt> moves = learnsets.get(pokemon.number);
            if (moves == null || moves.isEmpty()) continue;
            int species = pokemon.baseForme == null ? pokemon.number : pokemon.baseForme.number;
            int form = pokemon.baseForme == null ? 0 : pokemon.formeNumber;
            text.append("L ").append(species).append(' ').append(form);
            for (MoveLearnt learnt : moves) text.append(' ').append(learnt.level).append(':').append(learnt.move);
            text.append('\n');
        }
        return text.toString();
    }

    static String evolutions(RomHandler rom) {
        StringBuilder text = new StringBuilder("# Launcher DIY evoluciones 4\n");
        // Written right after randomizing, the evolutions must read as the saved variant does when loaded again:
        // Feebas's beauty method is gone once "Evolucionar solo por nivel" adds a level, and Shedinja is not in
        // the table but appears with Ninjask (ZX adds it when loading).
        for (Pokemon pokemon : rom.getPokemonInclFormes()) {
            if (pokemon == null) continue;
            text.append("A ").append(species(pokemon)).append(' ').append(form(pokemon)).append(' ')
                .append(pokemon.ability1).append(' ').append(pokemon.ability2).append(' ').append(pokemon.ability3)
                .append('\n');
            text.append("B ").append(species(pokemon)).append(' ').append(form(pokemon)).append(' ')
                .append(pokemon.hp).append(' ').append(pokemon.attack).append(' ').append(pokemon.defense).append(' ')
                .append(pokemon.spatk).append(' ').append(pokemon.spdef).append(' ').append(pokemon.speed).append('\n');
            boolean shedinja = false;
            for (Evolution evolution : pokemon.evolutionsFrom)
                shedinja |= evolution.type == EvolutionType.LEVEL_IS_EXTRA;
            for (Evolution evolution : pokemon.evolutionsFrom) {
                if (evolution.to == null || evolution.type == null) continue;
                if (evolution.type == EvolutionType.LEVEL_HIGH_BEAUTY && replaced(pokemon, evolution)) continue;
                Pokemon to = evolution.to;
                int toSpecies = to.baseForme == null ? to.number : to.baseForme.number;
                int toForm = to.baseForme == null ? evolution.forme : to.formeNumber;
                text.append("E ").append(species(pokemon)).append(' ').append(form(pokemon))
                    .append(' ').append(toSpecies).append(' ').append(toForm)
                    .append(' ').append(evolution.type.name()).append(' ').append(evolution.extraInfo).append('\n');
                if (evolution.type == EvolutionType.LEVEL_CREATE_EXTRA && !shedinja)
                    text.append("E ").append(species(pokemon)).append(' ').append(form(pokemon))
                        .append(" 292 0 LEVEL_IS_EXTRA ").append(evolution.extraInfo).append('\n');
            }
        }
        if (rom.hasMegaEvolutions())
            for (MegaEvolution mega : rom.getMegaEvolutions()) {
                if (mega.from == null || mega.to == null) continue;
                text.append("G ").append(species(mega.from)).append(' ').append(form(mega.from)).append(' ')
                    .append(mega.to.formeNumber).append(' ').append(mega.method).append(' ').append(mega.argument)
                    .append('\n');
            }
        return text.toString();
    }

    private static boolean replaced(Pokemon pokemon, Evolution beauty) {
        for (Evolution other : pokemon.evolutionsFrom)
            if (other != beauty && other.to == beauty.to && other.type != EvolutionType.LEVEL_HIGH_BEAUTY) return true;
        return false;
    }

    static int species(Pokemon pokemon) {
        return pokemon.baseForme == null ? pokemon.number : pokemon.baseForme.number;
    }

    static int form(Pokemon pokemon) {
        return pokemon.baseForme == null ? 0 : pokemon.formeNumber;
    }
}
