import com.dabomstew.pkrandom.pokemon.Encounter;
import com.dabomstew.pkrandom.pokemon.EncounterSet;
import com.dabomstew.pkrandom.pokemon.StaticEncounter;
import com.dabomstew.pkrandom.pokemon.Trainer;
import com.dabomstew.pkrandom.pokemon.TrainerPokemon;
import com.dabomstew.pkrandom.romhandlers.RomHandler;

import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.List;

// "Progresión más rápida" in Omega Ruby: every trainer, wild and static Pokémon is raised along one curve of the
// original level, gentle at the start and steeper later. Roxanne's 14 becomes 16, Norman's 30 becomes 43,
// Wallace's 46 becomes 68, the Elite Four's 50-55 become 77-85 and Steven's 59 becomes 90; the rematches reach
// 100. The obedience caps per badge follow the same curve, so each one is still the next leader's strongest
// Pokémon.
final class DiyPokemonLevelCurve {
    // Original level -> new level, linear between points.
    private static final int[][] POINTS = {
        {1, 1}, {5, 5}, {10, 11}, {14, 16}, {30, 43}, {46, 68}, {55, 85}, {59, 90}, {70, 98}, {79, 100},
    };
    static final int[] HOENN_CAPS = {14, 16, 21, 28, 30, 35, 45, 46, 100};
    // Pokémon Y uses its own curve and leaders (DiyPokemonKalos3ds); set once per run.
    private static int[][] points = POINTS;
    private static int[] baseCaps = HOENN_CAPS;

    private DiyPokemonLevelCurve() { }

    // The highest level of each leader of the other games, the same ones as in their level caps.
    private static final java.util.Map<String, int[]> OTHERS = new java.util.HashMap<>();
    static {
        String[][] games = {
            {"RED BLUE", "14 21 24 29 43 43 47 50"}, {"YELLOW", "12 21 28 32 50 50 54 55"}, {"GOLD SILVER CRYSTAL", "9 16 20 25 30 31 35 40"},
            {"RUBY SAPPHIRE", "15 18 23 28 31 33 42 43"}, {"EMERALD", "15 19 24 29 31 33 42 46"}, {"FIRERED LEAFGREEN", "14 21 24 29 43 43 47 50"},
            {"DIAMOND PEARL", "14 22 30 30 36 39 42 49"}, {"HEARTGOLD SOULSILVER", "13 17 19 25 31 34 35 41"},
            {"BLACK WHITE", "14 20 23 27 31 35 39 43"}, {"BLACK2 WHITE2", "13 18 24 30 33 39 48 51"},
            // Not badges: the first grand trials, and the last ones as long as they are.
            {"SUN MOON", "15 27 39 48 100 100 100 100"}, {"ULTRASUN ULTRAMOON", "16 28 44 54 100 100 100 100"},
        };
        for (String[] game : games) {
            int[] caps = java.util.Arrays.stream((game[1] + " 100").split(" ")).mapToInt(Integer::parseInt).toArray();
            for (String name : game[0].split(" ")) OTHERS.put(name, caps);
        }
    }

    static void use(RomHandler rom) {
        points = POINTS;
        baseCaps = HOENN_CAPS;
        if (DiyPokemonKalos3ds.is(rom)) {
            points = DiyPokemonKalos3ds.CURVE;
            baseCaps = DiyPokemonKalos3ds.CAPS;
        } else if (rom instanceof DiyPokemonPlatinumRom && ((DiyPokemonPlatinumRom)rom).renegade()) {
            points = DiyPokemonRenegade.CURVE;
            baseCaps = ((DiyPokemonPlatinumRom)rom).caps();
        } else if (DiyPokemonPlatinum.is(rom)) {
            points = DiyPokemonPlatinum.CURVE;
            baseCaps = DiyPokemonPlatinum.CAPS;
        } else if (DiyPokemonBoundless.is(rom)) {
            points = DiyPokemonBoundless.CURVE;
            baseCaps = DiyPokemonBoundless.CAPS;
        } else if (rom.generationOfPokemon() != 6) {
            // "Pokemon Red (U)", "Fire Red (U) 1.0", "Pokemon Black 2 (U)", "Pokemon Ultra Sun"
            String name = rom.getROMName().replaceAll("[(].*|Pokemon| ", "").toUpperCase(java.util.Locale.ROOT);
            baseCaps = OTHERS.getOrDefault(name, HOENN_CAPS);
        }
    }

    static int scale(int level) {
        // Red in Boundless Black 2 is above 100.
        if (level <= 0 || level > 100) return level;
        for (int i = 1; i < points.length; i++) {
            int[] low = points[i - 1], high = points[i];
            if (level > high[0]) continue;
            double t = (level - low[0]) / (double) (high[0] - low[0]);
            return Math.max(1, Math.min(100, (int) Math.round(low[1] + t * (high[1] - low[1]))));
        }
        return 100;
    }

    static void trainers(List<Trainer> trainers) {
        for (Trainer trainer : trainers)
            for (TrainerPokemon pokemon : trainer.pokemon) pokemon.level = scale(pokemon.level);
    }

    static void wild(List<EncounterSet> areas) {
        for (EncounterSet area : areas)
            for (Encounter encounter : area.encounters) {
                encounter.level = scale(encounter.level);
                if (encounter.maxLevel > 0) encounter.maxLevel = scale(encounter.maxLevel);
            }
    }

    static void statics(List<StaticEncounter> encounters) {
        for (StaticEncounter encounter : encounters) {
            if (encounter.isEgg) continue;
            encounter.level = scale(encounter.level);
            if (encounter.maxLevel > 0) encounter.maxLevel = scale(encounter.maxLevel);
            for (StaticEncounter linked : encounter.linkedEncounters) {
                // Boundless Black 2 has the same Foongus on several maps, each with its level.
                linked.level = points == DiyPokemonBoundless.CURVE ? scale(linked.level) : encounter.level;
                linked.maxLevel = encounter.maxLevel;
            }
        }
    }

    static int[] caps(boolean faster) {
        return faster ? caps() : baseCaps.clone();
    }

    // Caps by badges (0 to 8), the last one 100.
    static int[] caps() {
        int[] caps = new int[baseCaps.length];
        for (int i = 0; i < caps.length; i++) caps[i] = baseCaps[i] >= 100 ? 100 : scale(baseCaps[i]);
        return caps;
    }

    static String sidecarPath(String destination) {
        File rom = new File(destination);
        String name = rom.getName();
        int dot = name.lastIndexOf('.');
        return new File(rom.getParentFile(), (dot > 0 ? name.substring(0, dot) : name) + " - Niveles.txt").getPath();
    }

    // One line: the obedience cap for 0 to 8 badges. Launcher DIY reads it for the Move Reminder panel and the
    // level of Wonder Trades.
    static void writeSidecar(String destination) throws IOException {
        writeSidecar(destination, caps());
    }

    static void writeSidecar(String destination, int[] caps) throws IOException {
        StringBuilder text = new StringBuilder();
        for (int cap : caps) text.append(text.length() == 0 ? "" : " ").append(cap);
        text.append('\n');
        Files.write(new File(sidecarPath(destination)).toPath(), text.toString().getBytes(StandardCharsets.US_ASCII));
    }
}
