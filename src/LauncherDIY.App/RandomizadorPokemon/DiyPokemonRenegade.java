import com.dabomstew.pkrandom.constants.Gen4Constants;
import com.dabomstew.pkrandom.newnds.NARCArchive;
import com.dabomstew.pkrandom.pokemon.Effectiveness;
import com.dabomstew.pkrandom.pokemon.IngameTrade;
import com.dabomstew.pkrandom.pokemon.Move;
import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.pokemon.Trainer;
import com.dabomstew.pkrandom.pokemon.TrainerPokemon;
import com.dabomstew.pkrandom.pokemon.Type;
import com.dabomstew.pkrandom.romhandlers.Gen4RomHandler;

import java.io.IOException;
import java.io.RandomAccessFile;
import java.lang.reflect.Array;
import java.lang.reflect.Field;
import java.lang.reflect.Method;
import java.lang.reflect.Modifier;
import java.security.GeneralSecurityException;
import java.security.MessageDigest;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashMap;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

// Pokémon Following Renegade Platinum in Spanish, a fan patch of Platinum (USA): the same code with other scripts, texts,
// teams and levels. Here is only what differs from Platinum.
final class DiyPokemonRenegade {
    // SHA-256 of the cartridge header, which has the place of every table and changes with each release of the patch.
    private static final String HEADER = "38fd5a934a71c4e567dac392e6c50a29b452b20ffe07d07585b24d58d34b2ee8";
    private static final int TRAINERS = 1066;
    private static final String PERSONAL = "poketool/personal/pl_personal.narc", MOVES = "poketool/waza/pl_waza_tbl.narc",
        WILD = "fielddata/encountdata/pl_enc_data.narc";
    private static final int FAIRY = 9, MOVE_TYPE = 4, SPECIES = 493;
    static final int WILD_SIZE = 424;

    // The strongest Pokémon of the leaders go from 16 to 62 and Cynthia's from 78: there is less room left than in Platinum.
    static final int[][] CURVE = {
        {1, 1}, {5, 5}, {10, 11}, {16, 18}, {33, 38}, {44, 51}, {56, 64}, {62, 71}, {72, 84}, {78, 91}, {89, 100},
    };

    // Event battles, gifts and eggs, in the notation of ZX: script file and position of the species (with its cries and
    // pictures) and of the level. The eggs have no level.
    private static final String[] STATICS = {
        "{Species=[5:0x13F], Level=[5:0x141]}", // Squirtle (gift)
        "{Species=[5:0x1AF], Level=[5:0x1B1]}", // Charmander (gift)
        "{Species=[5:0x1FC], Level=[5:0x1FE]}", // Bulbasaur (gift)
        "{Species=[53:0x1E1], Level=[53:0x1E3]}", // Mudkip (gift)
        "{Species=[53:0x251], Level=[53:0x253]}", // Torchic (gift)
        "{Species=[53:0x29E], Level=[53:0x2A0]}", // Treecko (gift)
        "{Species=[70:0xD9, 70:0x112], Level=[70:0x114]}", // Beldum (gift)
        "{Species=[71:0xAF3]}", // Togepi (egg)
        "{Species=[82:0x121, 82:0x127, 82:0x165], Level=[82:0x167]}", // Porygon (gift)
        "{Species=[134:0xE2], Level=[134:0xE4]}", // Lapras (gift)
        "{Species=[136:0x567, 136:0x597, 136:0x5C7, 136:0x5F7, 136:0x6ED, 136:0x71B, 136:0x728, 136:0xBAB], Level=[136:0x72A]}", // Deoxys
        "{Species=[182:0xCF, 182:0xDC], Level=[182:0xDE]}", // Rayquaza
        "{Species=[216:0x142, 216:0x153], Level=[216:0x155]}", // Drifloon
        "{Species=[216:0x2BF, 216:0x2CC], Level=[216:0x2CE]}", // Zapdos
        "{Species=[218:0xF1, 218:0xF9], Level=[218:0xFB]}", // Beedrill
        "{Species=[219:0x2E4, 219:0x379, 219:0x418, 219:0x4B7, 219:0x556, 219:0x5F5, 219:0x694, 219:0x733, 219:0x7D2, 219:0x855, 219:0x862, 219:0xA3F], Level=[219:0x864]}", // Celebi
        "{Species=[238:0x46, 238:0x54, 238:0x63], Level=[238:0x65]}", // Arceus
        "{Species=[239:0xAB, 239:0xB8], Level=[239:0xBA]}", // Dialga
        "{Species=[240:0xAB, 240:0xB8], Level=[240:0xBA]}", // Palkia
        "{Species=[264:0x78, 264:0x199, 264:0x1A6], Level=[264:0x1A8]}", // Jirachi
        "{Species=[280:0x97, 280:0xA4], Level=[280:0xA6]}", // Mewtwo
        "{Species=[282:0x1A, 282:0x27], Level=[282:0x29]}", // Cresselia
        "{Species=[282:0x14B, 282:0x186, 282:0x193], Level=[282:0x195]}", // Latias
        "{Species=[282:0x1DC, 282:0x217, 282:0x224], Level=[282:0x226]}", // Latios
        "{Species=[284:0x1D2, 284:0x1DF], Level=[284:0x1E1]}", // Groudon
        "{Species=[286:0x71, 286:0x80], Level=[286:0x82]}", // Heatran
        "{Species=[291:0x35, 291:0x44, 389:0x81, 389:0x95], Level=[291:0x46, 389:0x97]}", // Giratina
        "{Species=[310:0x4F, 310:0x5E], Level=[310:0x60]}", // Shaymin
        "{Species=[317:0xCD, 317:0xF8, 317:0x106, 317:0x1B2, 317:0x1BE], Level=[317:0x1C0]}", // Regigigas
        "{Species=[318:0xDD, 318:0xEA], Level=[318:0xEC]}", // Gabite
        "{Species=[329:0x42C]}", // Riolu (egg)
        "{Species=[337:0x2A, 337:0x32], Level=[337:0x34]}", // Rotom
        "{Species=[339:0x82, 339:0x90], Level=[339:0x92]}", // Gengar
        "{Species=[353:0x20, 353:0x2D], Level=[353:0x2F]}", // Mesprit
        "{Species=[357:0x5D, 357:0x6A], Level=[357:0x6C]}", // Azelf
        "{Species=[361:0x1E, 361:0x2B], Level=[361:0x2D]}", // Uxie
        "{Species=[363:0x6C], Level=[363:0x6E]}", // Darkrai
        "{Species=[392:0x45E, 392:0x46B], Level=[392:0x46D]}", // Registeel
        "{Species=[394:0x45E, 394:0x46B], Level=[394:0x46D]}", // Regice
        "{Species=[396:0x45E, 396:0x46B], Level=[396:0x46D]}", // Regirock
        "{Species=[401:0xAA, 401:0xB7], Level=[401:0xB9]}", // Articuno
        "{Species=[401:0x13C, 401:0x149], Level=[401:0x14B]}", // Moltres
        "{Species=[401:0x218, 401:0x225], Level=[401:0x227]}", // Lugia
        "{Species=[401:0x307, 401:0x314], Level=[401:0x316]}", // Kyogre
        "{Species=[427:0x4E5, 427:0x500, 427:0x50D], Level=[427:0x50F]}", // Mew
        "{Species=[439:0x15E, 439:0x16B], Level=[439:0x16D]}", // Raikou
        "{Species=[441:0x4B9, 441:0x4C6], Level=[441:0x4C8]}", // Spiritomb
        "{Species=[446:0xE0, 446:0xED, 446:0x1BC, 446:0x1C9], Level=[446:0xEF, 446:0x1CB]}", // Ho-Oh
        "{Species=[452:0x1C0, 452:0x1CD], Level=[452:0x1CF]}", // Entei
        "{Species=[456:0x154, 456:0x203]}", // Manaphy (egg)
        "{Species=[459:0x1A5, 459:0x1B2], Level=[459:0x1B4]}", // Suicune
        "{Species=[1055:0x2D6, 1055:0x2DC, 1055:0x325], Level=[1055:0x327]}", // Eevee (gift)
        "{Species=[1064:0x7A9], Level=[1064:0x7AB]}", // Chimchar (gift)
        "{Species=[1064:0x7E5], Level=[1064:0x7E7]}", // Piplup (gift)
        "{Species=[1064:0x821], Level=[1064:0x823]}", // Turtwig (gift)
        "{Species=[1070:0xFA], Level=[1070:0xFC]}", // Chikorita (gift)
        "{Species=[1070:0x230], Level=[1070:0x232]}", // Cyndaquil (gift)
        "{Species=[1070:0x277], Level=[1070:0x279]}", // Totodile (gift)
    };
    // Pokémon seen on the routes, one of ten each day: script file, battle command and first choice.
    private static final int[][] DAILY = {
        {216, 0x270, 0x3B0}, {220, 0x73, 0xA9}, {277, 0x129, 0x2C1}, {432, 0x1D6, 0x2F9}, {434, 0xA5, 0xDB}, {435, 0xDE, 0x16C},
        {438, 0x19E, 0x249}, {439, 0x10F, 0x1EC}, {441, 0x205, 0x3C0}, {447, 0x17C, 0x1FE}, {449, 0x1AB, 0x2FD}, {452, 0x171, 0x35C},
        {453, 0x3FF, 0x520}, {457, 0x1C4, 0x23E}, {459, 0x156, 0x2D4}, {466, 0xA6, 0x149}, {468, 0x197, 0x206}, {474, 0x11F, 0x155},
        {478, 0x101, 0x139}, {481, 0x199, 0x1F8},
    };
    private static final int DAILY_CHOICES = 10, CHOICE_SIZE = 19;
    // Eggs given at random in Hearthome City: script file, first choice and how many.
    private static final int[] EGGS = {31, 0x39E, 18};
    // Commands and variable that go right before a species.
    private static final Set<Integer> BEFORE_SPECIES = new HashSet<>(Arrays.asList(0x4C, 0x208, 0x96, 0x97, 0x124, 0x2BD, 0x318, 0x8004, 0x319));
    private static final int GIVE_POKEMON = 0x96;
    // Text file of the first three trades. The one of the fourth gives what it asks for, a Magikarp.
    private static final int[] TRADE_TEXTS = {74, 97, 574};

    // League battles that change their team, and the commanders after the story: first trainer, how many and tag.
    private static final Object[][] TAGS = {
        {981, 3, "ELITE1"}, {984, 3, "ELITE2"}, {987, 3, "ELITE3"}, {990, 3, "ELITE4"}, {993, 3, "CHAMPION"},
        {959, 1, "THEMED:SATURN-STRONG"}, {972, 1, "THEMED:CYRUS-LEADER"}, {1060, 1, "THEMED:MARS-STRONG"},
        {1061, 1, "THEMED:JUPITER-STRONG"}, {1062, 1, "THEMED:SATURN-STRONG"}, {1063, 1, "THEMED:CYRUS-LEADER"},
    };

    // Turtwig, Chimchar and Piplup. ZX only updates the scripts that ask for them in Platinum.
    private static final int[] STARTERS = {387, 390, 393};
    private static final byte[] ASK_STARTER = {(byte)0xDE, 0, 0x0C, (byte)0x80};
    private static final int COMPARE = 0x11, RESULT = 0x800C, SWITCH = 0x8008;

    private DiyPokemonRenegade() { }

    // The game that comes out of the patch, before anything else changes it.
    static boolean isOriginal(String source) {
        try (RandomAccessFile file = new RandomAccessFile(source, "r")) {
            byte[] header = new byte[0x200];
            file.readFully(header);
            StringBuilder hash = new StringBuilder();
            for (byte value : MessageDigest.getInstance("SHA-256").digest(header)) hash.append(String.format("%02x", value));
            return HEADER.contentEquals(hash);
        } catch (IOException ignored) {
            return false;
        } catch (GeneralSecurityException error) {
            throw new IllegalStateException(error);
        }
    }

    // Also true for its variants.
    static boolean is(Gen4RomHandler rom) throws IOException {
        return rom.readNARC("poketool/trainer/trdata.narc").files.size() == TRAINERS;
    }

    // ZX has no Fairy type in this generation: it reads it as none and loses it. This goes before reading the game, and
    // only in this one: in Platinum that number is the type of Curse.
    static void readFairies() {
        Gen4Constants.typeTable[FAIRY] = Type.FAIRY;
    }

    // The type chart of the games that have it, and no item for it.
    private static void useFairies() throws ReflectiveOperationException {
        setFinal(Effectiveness.class, "gen2Through5Table", field(Effectiveness.class, "gen6PlusTable").get(null));
        setFinal(Type.class, "GEN2THROUGH5", Type.GEN6PLUS);
        Map<Type, List<Integer>> items = new HashMap<>(Gen4Constants.typeBoostingItems);
        items.put(Type.FAIRY, Collections.emptyList());
        setFinal(Gen4Constants.class, "typeBoostingItems", items);
    }

    static void setFinal(Class<?> type, String name, Object value) throws ReflectiveOperationException {
        Field field = field(type, name), modifiers = field(Field.class, "modifiers");
        modifiers.setInt(field, field.getModifiers() & ~Modifier.FINAL);
        field.set(null, value);
    }

    // Prepares ZX for this game: the Fairy type and where the event Pokémon are, instead of the places of Platinum.
    static void prepare(Gen4RomHandler rom) throws IOException {
        NARCArchive scripts = rom.readNARC(DiyPokemonPlatinum.PLATINUM.scripts);
        try {
            useFairies();
            Object entry = field(Gen4RomHandler.class, "romEntry").get(rom);
            Method parse = Gen4RomHandler.class.getDeclaredMethod("parseStaticPokemon", String.class);
            parse.setAccessible(true);
            List<Object> places = new ArrayList<>();
            List<Integer> eggs = new ArrayList<>();
            for (String place : places()) {
                check(scripts, place);
                if (!place.contains("Level")) eggs.add(places.size());
                places.add(parse.invoke(null, place));
            }
            field(entry.getClass(), "staticPokemon").set(entry, places);
            @SuppressWarnings("unchecked")
            Map<String, int[]> arrays = (Map<String, int[]>)field(entry.getClass(), "arrayEntries").get(entry);
            arrays.put("StaticEggPokemonOffsets", eggs.stream().mapToInt(Integer::intValue).toArray());
            // Nobody roams through a script any more: Mesprit and Cresselia wait in their places.
            for (Object roamer : (List<?>)field(entry.getClass(), "roamingPokemon").get(entry))
                for (String name : new String[]{"speciesScriptOffsets", "genderOffsets"}) {
                    Field offsets = field(roamer.getClass(), name);
                    offsets.set(roamer, Array.newInstance(offsets.getType().getComponentType(), 0));
                }
        } catch (ReflectiveOperationException error) {
            throw new IllegalStateException(error);
        }
    }

    static Field field(Class<?> type, String name) throws ReflectiveOperationException {
        Field field = type.getDeclaredField(name);
        field.setAccessible(true);
        return field;
    }

    static List<String> places() {
        List<String> places = new ArrayList<>(Arrays.asList(STATICS));
        for (int[] route : DAILY)
            for (int choice = 0; choice < DAILY_CHOICES; choice++)
                places.add(String.format("{Species=[%d:0x%X], Level=[%d:0x%X]}", route[0], route[2] + choice * CHOICE_SIZE + 4, route[0], route[1] + 4));
        for (int choice = 0; choice < EGGS[2]; choice++)
            places.add(String.format("{Species=[%d:0x%X]}", EGGS[0], EGGS[1] + choice * CHOICE_SIZE + 4));
        return places;
    }

    private static final Pattern POSITION = Pattern.compile("(\\d+):0x([0-9A-F]+)");

    private static void check(NARCArchive scripts, String place) throws IOException {
        int levels = place.indexOf("Level");
        Matcher position = POSITION.matcher(place);
        while (position.find()) {
            byte[] script = scripts.files.get(Integer.parseInt(position.group(1)));
            int at = Integer.parseInt(position.group(2), 16);
            boolean level = levels >= 0 && position.start() > levels;
            int value = at + 2 <= script.length ? DiyPokemonPlatinum.word(script, at) : 0;
            if (value < 1 || value > (level ? 100 : 493) || !level && !BEFORE_SPECIES.contains(DiyPokemonPlatinum.word(script, at - 2)))
                throw new IOException("Unexpected Pokémon at " + position.group());
        }
    }

    // ---- Trainers

    // Six trainers that nobody uses have no team, and ZX needs one.
    static void fill(List<Trainer> trainers, List<Pokemon> pokemon) {
        for (Trainer trainer : trainers) {
            if (!trainer.pokemon.isEmpty()) continue;
            TrainerPokemon magikarp = new TrainerPokemon();
            magikarp.pokemon = pokemon.get(129);
            magikarp.level = 5;
            trainer.pokemon.add(magikarp);
        }
    }

    static void tag(List<Trainer> trainers) {
        Map<Integer, Trainer> byId = new HashMap<>();
        for (Trainer trainer : trainers) byId.put(trainer.index, trainer);
        for (Object[] tag : TAGS)
            for (int i = 0; i < (Integer)tag[1]; i++) byId.get((Integer)tag[0] + i).tag = (String)tag[2];
    }

    // The strongest Pokémon of each leader, then no cap.
    static int[] caps(List<Trainer> trainers) {
        int[] caps = new int[DiyPokemonPlatinum.LEADER_IDS.length + 1];
        caps[caps.length - 1] = 100;
        for (Trainer trainer : trainers)
            for (int i = 0; i < DiyPokemonPlatinum.LEADER_IDS.length; i++)
                if (trainer.index == DiyPokemonPlatinum.LEADER_IDS[i])
                    for (TrainerPokemon slot : trainer.pokemon) caps[i] = Math.max(caps[i], slot.level);
        return caps;
    }

    // ---- Wild Pokémon

    // Some areas end before the last rod, and ZX reads it always.
    static void fillWild(String path, NARCArchive archive) {
        if (!WILD.equals(path)) return;
        for (int i = 0; i < archive.files.size(); i++)
            if (archive.files.get(i).length < WILD_SIZE) archive.files.set(i, Arrays.copyOf(archive.files.get(i), WILD_SIZE));
    }

    // ---- Fairy type

    // ZX writes the Fairy type as another one.
    static void writeFairies(Gen4RomHandler rom) throws IOException {
        NARCArchive personal = rom.readNARC(PERSONAL);
        List<Pokemon> pokemon = rom.getPokemonInclFormes();
        for (int i = 1; i < pokemon.size(); i++) {
            Pokemon species = pokemon.get(i);
            if (species == null) continue;
            // The other formes come after two files of eggs.
            byte[] data = personal.files.get(i <= SPECIES ? i : i + 2);
            if (species.primaryType == Type.FAIRY) data[Gen4Constants.bsPrimaryTypeOffset] = FAIRY;
            if (species.secondaryType == Type.FAIRY || species.secondaryType == null && species.primaryType == Type.FAIRY)
                data[Gen4Constants.bsSecondaryTypeOffset] = FAIRY;
        }
        rom.writeNARC(PERSONAL, personal);
        NARCArchive moves = rom.readNARC(MOVES);
        for (Move move : rom.getMoves()) if (move != null && move.type == Type.FAIRY) moves.files.get(move.internalId)[MOVE_TYPE] = FAIRY;
        rom.writeNARC(MOVES, moves);
    }

    // ---- Starters

    // Script file -> positions where it compares the starter of the player, with the number of Platinum.
    static Map<Integer, Map<Integer, Integer>> starterChecks(NARCArchive scripts) {
        Map<Integer, Map<Integer, Integer>> checks = new LinkedHashMap<>();
        for (int file = 0; file < scripts.files.size(); file++) {
            byte[] script = scripts.files.get(file);
            boolean asks = false;
            for (int at = 0; at + 6 <= script.length; at++) {
                asks |= Arrays.equals(ASK_STARTER, Arrays.copyOfRange(script, at, at + 4));
                if (!asks || DiyPokemonPlatinum.word(script, at) != COMPARE) continue;
                int variable = DiyPokemonPlatinum.word(script, at + 2), species = DiyPokemonPlatinum.word(script, at + 4);
                for (int starter = 0; starter < STARTERS.length; starter++)
                    if (species == STARTERS[starter] && (variable == RESULT || variable == SWITCH))
                        checks.computeIfAbsent(file, key -> new LinkedHashMap<>()).put(at + 4, starter);
            }
        }
        return checks;
    }

    static void writeStarters(NARCArchive scripts, Map<Integer, Map<Integer, Integer>> checks, List<Pokemon> starters) {
        for (Map.Entry<Integer, Map<Integer, Integer>> file : checks.entrySet())
            for (Map.Entry<Integer, Integer> check : file.getValue().entrySet())
                DiyPokemonDsBinary.buffer(scripts.files.get(file.getKey())).putShort(check.getKey(), (short)starters.get(check.getValue()).number);
    }

    // ---- Names of the given Pokémon, written in the dialogues

    // Position of each given species -> its number.
    static Map<String, Integer> gifts(NARCArchive scripts) {
        Map<String, Integer> gifts = new LinkedHashMap<>();
        for (String place : STATICS) {
            Matcher position = POSITION.matcher(place.substring(0, Math.max(place.indexOf("Level"), 0)));
            while (position.find()) {
                byte[] script = scripts.files.get(Integer.parseInt(position.group(1)));
                int at = Integer.parseInt(position.group(2), 16);
                if (DiyPokemonPlatinum.word(script, at - 2) == GIVE_POKEMON) gifts.put(position.group(), DiyPokemonPlatinum.word(script, at));
            }
        }
        return gifts;
    }

    static void renameGifts(byte[] arm9, NARCArchive scripts, NARCArchive texts, Map<String, Integer> before, List<Pokemon> pokemon) throws IOException {
        Map<Integer, Map<String, String>> names = new LinkedHashMap<>();
        for (Map.Entry<String, Integer> gift : gifts(scripts).entrySet()) {
            int old = before.get(gift.getKey()), now = gift.getValue();
            if (old != now) names.computeIfAbsent(Integer.parseInt(gift.getKey().split(":")[0]), key -> new LinkedHashMap<>())
                .put(pokemon.get(old).name, pokemon.get(now).name);
        }
        Map<Integer, Integer> textOf = DiyPokemonPlatinumNpcs.texts(DiyPokemonPlatinum.PLATINUM, arm9, scripts.files.size(), texts.files.size(), new HashSet<>());
        for (Map.Entry<Integer, Map<String, String>> script : names.entrySet()) rename(texts, textOf.get(script.getKey()), script.getValue());
    }

    // The girl of the wonder trades no longer asks for any of them.
    static void renameTrades(NARCArchive texts, List<IngameTrade> before, List<IngameTrade> now, boolean wonderTrades) throws IOException {
        for (int trade = wonderTrades ? 1 : 0; trade < TRADE_TEXTS.length; trade++) {
            Map<String, String> names = new LinkedHashMap<>();
            names.put(before.get(trade).requestedPokemon.name, now.get(trade).requestedPokemon.name);
            names.put(before.get(trade).givenPokemon.name, now.get(trade).givenPokemon.name);
            rename(texts, TRADE_TEXTS[trade], names);
        }
    }

    private static void rename(NARCArchive texts, int file, Map<String, String> names) throws IOException {
        DiyPokemonPlatinum.Text text = new DiyPokemonPlatinum.Text(texts, file);
        // After a line break, the name follows the letter of its code.
        Pattern old = Pattern.compile("(?:(?<!\\p{L})|(?<=\\\\[npl]))(?:" + String.join("|", names.keySet()) + ")(?!\\p{L})");
        boolean changed = false;
        for (int line = 0; line < text.lines.size(); line++) {
            Matcher name = old.matcher(text.lines.get(line));
            StringBuffer result = new StringBuffer();
            while (name.find()) name.appendReplacement(result, Matcher.quoteReplacement(names.get(name.group())));
            name.appendTail(result);
            if (result.toString().equals(text.lines.get(line))) continue;
            text.lines.set(line, result.toString());
            changed = true;
        }
        if (changed) text.save();
    }
}
