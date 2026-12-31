import com.dabomstew.pkrandom.pokemon.IngameTrade;
import com.dabomstew.pkrandom.romhandlers.Gen5RomHandler;

import java.lang.reflect.Field;
import java.lang.reflect.Method;
import java.util.ArrayList;
import java.util.Comparator;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.regex.Matcher;
import java.util.regex.Pattern;
import java.util.stream.Collectors;

// What the people who trade in Black 2 and White 2 say. ZX skips the first of them that comes after the trade that nobody
// uses (Emolga for Gigalith in Black 2), and in the text that two trades share it can change the same name twice.
final class DiyPokemonTradeTexts {
    private static final int FIRST_TRADE = 24; // the ones before are those of Curtis and Yancy

    private final Gen5RomHandler rom;
    private final int[] texts;
    private final List<IngameTrade> before;
    private final Map<Integer, List<String>> lines = new LinkedHashMap<>();

    // Before the trades change. Null when this game has nothing to correct.
    static DiyPokemonTradeTexts read(Gen5RomHandler rom) {
        String code = rom.getROMCode();
        return "IREO".equals(code) || "IRDO".equals(code) ? new DiyPokemonTradeTexts(rom) : null;
    }

    private DiyPokemonTradeTexts(Gen5RomHandler rom) {
        this.rom = rom;
        before = rom.getIngameTrades();
        try {
            Object entry = field(Gen5RomHandler.class, "romEntry").get(rom);
            texts = (int[])((Map<?, ?>)field(entry.getClass(), "arrayEntries").get(entry)).get("IngameTradePersonTextOffsets");
            for (int text : texts) if (!lines.containsKey(text)) lines.put(text, read(text));
        } catch (ReflectiveOperationException error) {
            throw new IllegalStateException(error);
        }
    }

    // After they change: the original lines with every name replaced at once.
    void write() {
        List<IngameTrade> after = rom.getIngameTrades();
        try {
            for (Map.Entry<Integer, List<String>> text : lines.entrySet()) {
                Map<String, String> names = new LinkedHashMap<>();
                for (int i = 0; i < texts.length; i++) {
                    if (texts[i] != text.getKey()) continue;
                    IngameTrade old = before.get(FIRST_TRADE + i), now = after.get(FIRST_TRADE + i);
                    names.put(old.givenPokemon.name, now.givenPokemon.name);
                    names.put(old.requestedPokemon.name, now.requestedPokemon.name);
                }
                // The longest first, in case one name is inside another.
                Pattern any = Pattern.compile("(\\ban? )?(" + names.keySet().stream().sorted(Comparator.comparing(String::length).reversed())
                    .map(Pattern::quote).collect(Collectors.joining("|")) + ")");
                List<String> said = new ArrayList<>();
                for (String line : text.getValue()) {
                    Matcher match = any.matcher(line);
                    StringBuffer changed = new StringBuffer();
                    while (match.find()) {
                        String now = names.get(match.group(2)), article = match.group(1) == null ? "" : "AEIOU".indexOf(now.charAt(0)) < 0 ? "a " : "an ";
                        match.appendReplacement(changed, Matcher.quoteReplacement(article + now));
                    }
                    // ZX reads this note and writes another one.
                    said.add(match.appendTail(changed).toString().replace("\u266A", "\\x266A"));
                }
                method("setStrings", boolean.class, int.class, List.class).invoke(rom, true, text.getKey(), said);
            }
        } catch (ReflectiveOperationException error) {
            throw new IllegalStateException(error);
        }
    }

    @SuppressWarnings("unchecked")
    private List<String> read(int text) throws ReflectiveOperationException {
        return new ArrayList<>((List<String>)method("getStrings", boolean.class, int.class).invoke(rom, true, text));
    }

    private static Method method(String name, Class<?>... types) throws ReflectiveOperationException {
        Method method = Gen5RomHandler.class.getDeclaredMethod(name, types);
        method.setAccessible(true);
        return method;
    }

    private static Field field(Class<?> owner, String name) throws ReflectiveOperationException {
        Field field = owner.getDeclaredField(name);
        field.setAccessible(true);
        return field;
    }
}
