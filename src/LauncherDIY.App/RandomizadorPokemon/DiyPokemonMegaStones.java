import com.dabomstew.pkrandom.pokemon.Evolution;
import com.dabomstew.pkrandom.pokemon.EvolutionType;
import com.dabomstew.pkrandom.pokemon.MegaEvolution;
import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.romhandlers.RomHandler;

import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;

// Mega Stones for whole evolution lines, chosen by gender: a male Ralts brings the Galladite and a female
// one the Gardevoirite. The game only stores one held item per species, so the ROM gets the male stone and
// a sidecar list lets Launcher DIY swap it in the party for a female Pokemon (and the other way round).
final class DiyPokemonMegaStones {
    static final int MALE = 0, FEMALE = 1;

    private DiyPokemonMegaStones() { }

    // Species -> {stone for a male, stone for a female}. Genderless species use the male entry. ZX does not load
    // Gen 6 gender ratios, so the gender only matters through gender-locked evolutions (Kirlia to Gallade).
    static Map<Pokemon, int[]> choices(RomHandler rom, long seed) {
        Map<Pokemon, List<Integer>> megaStones = new LinkedHashMap<>();
        boolean swaps = !DiyPokemonBoundless.is(rom);
        for (MegaEvolution mega : DiyPokemonBoundless.megas(rom))
            // Method 1 is an equipped stone. For moves like Dragon Ascent, the argument is a move ID.
            if (mega.method == 1 && mega.argument > 0)
                megaStones.computeIfAbsent(mega.from, key -> new ArrayList<>()).add(mega.argument);
        Map<Pokemon, int[]> result = new LinkedHashMap<>();
        for (Pokemon species : rom.getPokemon()) {
            if (species == null) continue;
            Set<Integer> male = new LinkedHashSet<>(), female = new LinkedHashSet<>();
            collect(species, megaStones, MALE, male, new HashSet<>());
            collect(species, megaStones, FEMALE, female, new HashSet<>());
            if (male.isEmpty() && female.isEmpty()) continue;
            if (!swaps) {
                // Nobody changes the stone by gender there: the one that both can use comes first.
                Set<Integer> both = new LinkedHashSet<>(male);
                both.retainAll(female);
                if (!both.isEmpty()) male = female = both;
            }
            int maleStone = pick(male, female, seed ^ species.number);
            int femaleStone = pick(female, male, seed ^ (species.number * 31L));
            result.put(species, new int[] { maleStone, femaleStone });
        }
        return result;
    }

    // Stones of Megas reachable from this species by a Pokemon of the given gender.
    private static void collect(Pokemon species, Map<Pokemon, List<Integer>> stones, int gender, Set<Integer> out,
                                Set<Pokemon> seen) {
        if (species == null || !seen.add(species)) return;
        out.addAll(stones.getOrDefault(species, new ArrayList<>()));
        for (Evolution evolution : species.evolutionsFrom) {
            EvolutionType type = evolution.type;
            if (gender == MALE && (type == EvolutionType.STONE_FEMALE_ONLY || type == EvolutionType.LEVEL_FEMALE_ONLY))
                continue;
            if (gender == FEMALE && (type == EvolutionType.STONE_MALE_ONLY || type == EvolutionType.LEVEL_MALE_ONLY))
                continue;
            collect(evolution.to, stones, gender, out, seen);
        }
    }

    // Prefers the stones only this gender can use (Galladite for a male Ralts), then any it can use.
    private static int pick(Set<Integer> own, Set<Integer> other, long seed) {
        List<Integer> exclusive = new ArrayList<>(own);
        exclusive.removeAll(other);
        List<Integer> pool = !exclusive.isEmpty() ? exclusive : !own.isEmpty() ? new ArrayList<>(own) : new ArrayList<>(other);
        return pool.get((int) Math.floorMod(seed, (long) pool.size()));
    }

    // Runs at save time so randomized held items cannot replace a guaranteed Mega Stone.
    static void giveWild(RomHandler rom, long seed) {
        choices(rom, seed).forEach((species, stones) -> species.guaranteedHeldItem = stones[MALE]);
    }

    // Every event battle and gift whose line can Mega Evolve brings its stone, and none keeps the stone of another line.
    // Those that already have one of their own species keep it.
    static void giveStatics(RomHandler rom, List<com.dabomstew.pkrandom.pokemon.StaticEncounter> encounters, long seed) {
        Map<Pokemon, int[]> choices = choices(rom, seed);
        Set<Integer> all = new HashSet<>();
        for (MegaEvolution mega : rom.getMegaEvolutions()) if (mega.method == 1 && mega.argument > 0) all.add(mega.argument);
        for (com.dabomstew.pkrandom.pokemon.StaticEncounter encounter : encounters) {
            giveStatic(encounter, choices, all);
            for (com.dabomstew.pkrandom.pokemon.StaticEncounter linked : encounter.linkedEncounters) giveStatic(linked, choices, all);
        }
    }

    private static void giveStatic(com.dabomstew.pkrandom.pokemon.StaticEncounter encounter, Map<Pokemon, int[]> choices, Set<Integer> all) {
        int[] stones = choices.get(encounter.pkmn);
        if (stones != null && !encounter.isEgg && !encounter.canMegaEvolve()) encounter.heldItem = stones[MALE];
        else if (stones == null && all.contains(encounter.heldItem)) encounter.heldItem = 0;
    }

    static void giveTrades(RomHandler rom, List<com.dabomstew.pkrandom.pokemon.IngameTrade> trades, long seed) {
        Map<Pokemon, int[]> choices = choices(rom, seed);
        for (com.dabomstew.pkrandom.pokemon.IngameTrade trade : trades) {
            int[] stones = choices.get(trade.givenPokemon);
            if (stones != null) trade.item = stones[MALE];
        }
    }

    // Ground spots holding a Mega Stone get a random item from the (filtered) pool instead.
    static List<Integer> withoutGroundStones(RomHandler rom, List<Integer> field, long seed) {
        Set<Integer> stones = new HashSet<>();
        for (MegaEvolution mega : rom.getMegaEvolutions())
            if (mega.method == 1 && mega.argument > 0) stones.add(mega.argument);
        com.dabomstew.pkrandom.pokemon.ItemList pool = rom.getAllowedItems();
        java.util.Random random = new java.util.Random(seed ^ 0x6D656761L);
        List<Integer> result = new ArrayList<>(field);
        for (int i = 0; i < result.size(); i++)
            if (stones.contains(result.get(i))) result.set(i, pool.randomNonTM(random));
        return result;
    }

    static String sidecarPath(String destination) {
        File rom = new File(destination);
        String name = rom.getName();
        int dot = name.lastIndexOf('.');
        return new File(rom.getParentFile(), (dot > 0 ? name.substring(0, dot) : name) + " - Megapiedras.txt").getPath();
    }

    // "species maleStone femaleStone" for every species whose line can Mega Evolve (both equal when the
    // gender does not matter): Launcher DIY gives the stone to surprise trades and swaps it by gender.
    static void writeSidecar(RomHandler rom, long seed, String destination) throws IOException {
        StringBuilder text = new StringBuilder();
        choices(rom, seed).forEach((species, stones) -> {
            if (species.number <= 721)
                text.append(species.number).append(' ').append(stones[MALE]).append(' ').append(stones[FEMALE]).append('\n');
        });
        File file = new File(sidecarPath(destination));
        if (text.length() == 0) {
            Files.deleteIfExists(file.toPath());
            return;
        }
        Files.write(file.toPath(), text.toString().getBytes(StandardCharsets.US_ASCII));
    }
}
