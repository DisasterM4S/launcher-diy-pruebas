import com.dabomstew.pkrandom.pokemon.Encounter;
import com.dabomstew.pkrandom.pokemon.EncounterSet;
import com.dabomstew.pkrandom.pokemon.Evolution;
import com.dabomstew.pkrandom.pokemon.IngameTrade;
import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.pokemon.StaticEncounter;
import com.dabomstew.pkrandom.romhandlers.Gen2RomHandler;
import com.dabomstew.pkrandom.romhandlers.RomHandler;
import java.io.IOException;
import java.io.PrintStream;
import java.lang.reflect.Field;
import java.lang.reflect.Method;
import java.nio.file.Files;
import java.nio.file.Paths;
import java.util.List;
import java.util.Set;
import java.util.TreeMap;
import java.util.TreeSet;

// "Where is it?" of Launcher DIY: prints every way of getting each Pokemon, as it is in this very game.
//   DIY_GEN generation
//   DIY_WILD <tab> name of the place and method <tab> species:form:lowest:highest ...
//   DIY_FISH group landmark landmark ...      second generation: places whose water belongs to each fishing group
//   DIY_FIXED species level    DIY_STARTER species    DIY_TRADE wanted given    DIY_EVO from to
final class DiyPokemonPlaces {
    private DiyPokemonPlaces() { }

    static void print(RomHandler rom, String source) throws IOException {
        PrintStream out = new PrintStream(System.out, true, "UTF-8");
        out.println("DIY_GEN " + rom.generationOfPokemon());
        for (EncounterSet set : rom.getEncounters(true)) {
            StringBuilder text = new StringBuilder("DIY_WILD\t").append(set.displayName == null ? "" : set.displayName.replace('\t', ' ')).append('\t');
            for (Encounter one : set.encounters)
                if (one.pokemon != null)
                    text.append(number(one.pokemon)).append(':').append(one.formeNumber).append(':').append(one.level).append(':')
                        .append(Math.max(one.level, one.maxLevel)).append(' ');
            out.println(text);
        }
        if (rom.generationOfPokemon() == 2) fishing(rom, source, out);
        for (Pokemon one : rom.getPokemon())
            if (one != null)
                for (Evolution step : one.evolutionsFrom) out.println("DIY_EVO " + number(step.from) + " " + number(step.to));
        // Some games do not let these be read. The rest is still worth showing.
        try {
            for (StaticEncounter one : rom.getStaticPokemon())
                if (one.pkmn != null) out.println("DIY_FIXED " + number(one.pkmn) + " " + one.level);
        } catch (RuntimeException error) { error.printStackTrace(); }
        try {
            for (Pokemon one : rom.getStarters()) if (one != null) out.println("DIY_STARTER " + number(one));
        } catch (RuntimeException error) { error.printStackTrace(); }
        try {
            for (IngameTrade one : rom.getIngameTrades())
                if (one.givenPokemon != null)
                    out.println("DIY_TRADE " + (one.requestedPokemon == null ? 0 : number(one.requestedPokemon)) + " " + number(one.givenPokemon));
        } catch (RuntimeException error) { error.printStackTrace(); }
        out.println("DIY_END");
    }

    private static int number(Pokemon one) { return one.baseForme == null ? one.number : one.baseForme.number; }

    // Each map header has nine bytes: the sixth is its landmark and the last one its fishing group.
    private static void fishing(RomHandler rom, String source, PrintStream out) throws IOException {
        int table;
        try {
            Class<?> type = rom.getClass();
            while (type != Gen2RomHandler.class) type = type.getSuperclass();
            Field field = type.getDeclaredField("romEntry");
            field.setAccessible(true);
            Object entry = field.get(rom);
            Method value = entry.getClass().getDeclaredMethod("getValue", String.class);
            value.setAccessible(true);
            table = (Integer) value.invoke(entry, "MapHeaders");
        } catch (ReflectiveOperationException error) {
            error.printStackTrace();
            return;
        }
        byte[] data = Files.readAllBytes(Paths.get(source));
        final int groups = 26;
        int bank = table & ~0x3FFF;
        TreeMap<Integer, Set<Integer>> places = new TreeMap<>();
        for (int i = 0; i < groups; i++) {
            int start = bank + (word(data, table + 2 * i) & 0x3FFF);
            // The last group has no next one to tell where it ends.
            int end = i + 1 < groups ? bank + (word(data, table + 2 * i + 2) & 0x3FFF) : start;
            for (int at = start; at + 9 <= end && at + 9 <= data.length; at += 9)
                places.computeIfAbsent(data[at + 8] & 0xFF, key -> new TreeSet<>()).add(data[at + 5] & 0xFF);
        }
        for (int group : places.keySet()) {
            StringBuilder text = new StringBuilder("DIY_FISH ").append(group);
            for (int place : places.get(group)) text.append(' ').append(place);
            out.println(text);
        }
    }

    private static int word(byte[] data, int at) { return data[at] & 0xFF | (data[at + 1] & 0xFF) << 8; }
}
