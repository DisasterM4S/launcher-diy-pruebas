import com.dabomstew.pkrandom.newnds.NARCArchive;
import com.dabomstew.pkrandom.pokemon.ItemList;
import com.dabomstew.pkrandom.pokemon.Move;
import com.dabomstew.pkrandom.pokemon.Trainer;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.nio.ByteBuffer;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Random;
import java.util.Set;
import java.util.TreeMap;
import java.util.TreeSet;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

// Black, White, Black 2, White 2 and Pokémon Boundless Black 2: what their people say and give. The phrases come from DiyPokemonFrases; only townspeople whose whole
// script is one message can lose it, because whoever gives, sells, explains or takes part in a scene has more code.
final class DiyPokemonBoundlessNpcs {
    static final String MAPS = "a/0/1/2";
    private static final int MAP_SIZE = 48, MAP_SCRIPT = 6, MAP_TEXT = 10;

    // ActorsPauseAll, SEPlay, ActorSetEyeToEye; then the message and LastKeyWait, ActorMessageClose, FinishAllEvents, ActorsUnpauseAll, VMHalt.
    private static final byte[] TALK = DiyPokemonDsBinary.hex("2E00A60047057400"), END = DiyPokemonDsBinary.hex("32003E0030002F000200");
    private static final int ACTOR_MESSAGE = 0x3C, PARENT_MESSAGE = 0x3D, SCRIPT_TEXT = 0x400;

    // A new row and a new page, as ZX writes them.
    static final String ROW = "\\xFFFE", PAGE = "\uF000\uBE01\\x0000" + ROW,
        SCROLL = "\uF000\uBE00\\x0000" + ROW;
    private static final int WIDTH = 36;

    private static final Set<String> STORY_TRAINERS = new HashSet<>(Arrays.asList(
        "Hugh", "Cheren", "Bianca", "N", "Colress", "Ghetsis", "Zinzolin", "Rood", "Iris", "Alder", "Benga", "Triad", "Benjamin",
        "Petrel", "Proton", "Ariana", "Archer", "Giovanni", "Silver", "Red", "Blue", "Lance", "Yancy", "Curtis"));
    private static final Pattern KEYWORD = words(
        "here", "take this", "take it", "give", "receive", "obtain", "tm", "tms", "hm", "hms", "badge", "badges", "gym", "team", "plasma",
        "rocket", "hugh", "cheren", "bianca", "juniper", "colress", "ghetsis", "zinzolin", "rood", "alder", "iris", "drayden", "roxie",
        "burgh", "elesa", "clay", "skyla", "marlon", "grimsley", "caitlin", "shauntal", "marshal", "benga", "fennel", "amanita", "lenora",
        "cress", "chili", "cilan", "brycen", "falkner", "bugsy", "whitney", "morty", "chuck", "jasmine", "pryce", "clair", "lance",
        "silver", "giovanni", "elm", "oak", "red", "blue", "kurt", "champion", "elite", "leader", "sage", "sages", "shadow",
        "please", "go to", "north", "south", "east", "west", "ahead", "pokédex", "key", "ticket", "berry", "berries", "it’s a", "it's a",
        "there’s a", "there's a", "save", "trade", "nurse", "heal", "buy", "sell", "money", "follow", "wait", "listen", "help", "need",
        "quick", "hurry", "flute", "ship", "thank you", "thanks", "legendary", "reshiram", "zekrom", "kyurem", "keldeo", "cobalion",
        "terrakion", "virizion", "tornadus", "thundurus", "landorus", "victini", "genesect", "meloetta", "lugia", "ho-oh", "celebi",
        "suicune", "entei", "raikou", "cresselia", "heatran", "regirock", "regice", "registeel", "latias", "latios", "answer", "question",
        "quiz", "prize", "reward", "coin", "coins", "kit", "case", "bike", "bicycle", "fossil", "musical", "prop", "props", "ribbon",
        "press", "button", "stylus", "touch screen", "handed", "exchange", "choose", "bring", "show me", "lend", "try this", "use this",
        "have this", "for you", "rod", "seeker", "swarm", "password", "code", "deliver", "parcel", "xtransceiver", "subway", "avenue",
        "pokéstar", "studio", "tournament", "medal", "medals", "mega", "stone", "stones", "ability", "abilities", "evolve", "evolves",
        "evolution", "level", "lv", "egg", "eggs", "day care", "season", "hidden", "grotto", "grottoes", "cut", "surf", "strength",
        "waterfall", "dive", "flash", "whirlpool", "rock climb", "rock smash", "fairy", "type", "types", "cave", "entrance", "exit",
        "elevator", "ferry", "train", "magnet", "tile", "switch", "shard", "shards", "move", "moves", "tutor", "come back", "come again");
    private static final Pattern SPEAKER = Pattern.compile("^[\\p{Lu}][\\p{L}’'. ]{0,15}: ?.*", Pattern.DOTALL);

    private DiyPokemonBoundlessNpcs() { }

    private static Pattern words(String... words) {
        return Pattern.compile("(?<![\\p{L}])(?:" + String.join("|", Arrays.stream(words).map(Pattern::quote).toArray(String[]::new)) + ")(?![\\p{L}])");
    }

    private static int word(byte[] data, int at) {
        return DiyPokemonPlatinum.word(data, at);
    }

    private static boolean matches(byte[] data, int at, byte[] pattern) {
        if (at + pattern.length > data.length) return false;
        for (int i = 0; i < pattern.length; i++) if (data[at + i] != pattern[i]) return false;
        return true;
    }

    // A text bank with that number of lines: the ones it lacks, empty. Header of 16 bytes, section size, then offset, length and
    // an unused number for each line; each one has its own key.
    static byte[] moreLines(byte[] bank, int count) throws IOException {
        int before = word(bank, 2), more = count - before, header = 16, table = header + 4;
        if (more <= 0) return bank;
        ByteBuffer old = DiyPokemonDsBinary.buffer(bank);
        if (word(bank, 0) != 1 || old.getInt(12) != header) throw new IOException("Unexpected text bank");
        ByteBuffer data = DiyPokemonDsBinary.buffer(new byte[bank.length + more * 10]);
        data.put(bank, 0, table + before * 8);
        for (int i = 0; i < before; i++) data.putInt(table + i * 8, old.getInt(table + i * 8) + more * 8);
        int texts = table + count * 8, end = texts + bank.length - table - before * 8;
        for (int i = before; i < count; i++) {
            data.putInt(table + i * 8, end - header + (i - before) * 2);
            data.putShort(table + i * 8 + 4, (short)1);
            data.putShort(end + (i - before) * 2, (short)((i + 3) * 0x2983 ^ 0xFFFF));
        }
        data.position(texts);
        data.put(bank, table + before * 8, bank.length - table - before * 8);
        data.putShort(2, (short)count);
        data.putInt(4, data.capacity() - header);
        data.putInt(header, data.capacity() - header);
        return data.array();
    }

    // Script file -> text banks of the maps that use it.
    private static Map<Integer, Set<Integer>> banks(DiyPokemonBoundlessRom rom) throws IOException {
        byte[] maps = rom.readNARC(MAPS).files.get(0);
        Map<Integer, Set<Integer>> banks = new TreeMap<>();
        for (int at = 0; at + MAP_SIZE <= maps.length; at += MAP_SIZE)
            banks.computeIfAbsent(word(maps, at + MAP_SCRIPT), key -> new TreeSet<>()).add(word(maps, at + MAP_TEXT));
        return banks;
    }

    // ---- Phrases

    // Text bank -> lines of townspeople who only say that.
    static Map<Integer, Set<Integer>> townspeople(DiyPokemonBoundlessRom rom, NARCArchive scripts) throws IOException {
        Map<Integer, Set<Integer>> lines = new TreeMap<>();
        for (Map.Entry<Integer, Set<Integer>> entry : banks(rom).entrySet()) {
            int bank = entry.getValue().iterator().next();
            if (entry.getValue().size() > 1 || entry.getKey() >= scripts.files.size() || bank == Trader.of(rom).text) continue;
            byte[] script = scripts.files.get(entry.getKey());
            for (int at = 0; at + TALK.length + 6 < script.length; at++) {
                if (!matches(script, at, TALK)) continue;
                int message = at + TALK.length, command = word(script, message);
                if ((command != ACTOR_MESSAGE && command != PARENT_MESSAGE) || word(script, message + 2) != SCRIPT_TEXT) continue;
                if (matches(script, message + (command == ACTOR_MESSAGE ? 12 : 10), END))
                    lines.computeIfAbsent(bank, key -> new TreeSet<>()).add(word(script, message + 4));
            }
        }
        return lines;
    }

    static boolean replaceable(String line) {
        String plain = line.replace(PAGE, " ").replace(ROW, " ").replaceAll("\uF000\uBE01\\\\x0000$", "").replaceAll("\\s+", " ").trim();
        if (plain.contains("\\x") || plain.chars().anyMatch(c -> c >= 0xE000) || SPEAKER.matcher(plain).matches()) return false;
        return DiyPokemonPoliticalNpcs3ds.filler(plain, plain, KEYWORD);
    }

    // Returns the number of replaced lines.
    static int politics(DiyPokemonBoundlessRom rom, NARCArchive scripts, List<Trainer> trainers, long seed) throws IOException {
        Random random = new Random(seed ^ 0x504F4C4954494341L);
        DiyPokemonPoliticalNpcs3ds.Deck right = new DiyPokemonPoliticalNpcs3ds.Deck(random, DiyPokemonFrases.DERECHA);
        DiyPokemonPoliticalNpcs3ds.Deck left = new DiyPokemonPoliticalNpcs3ds.Deck(random, DiyPokemonFrases.IZQUIERDA);
        int replaced = 0;
        for (Map.Entry<Integer, Set<Integer>> entry : townspeople(rom, scripts).entrySet()) {
            List<String> text = rom.text(true, entry.getKey());
            boolean changed = false;
            for (int line : entry.getValue()) {
                if (line >= text.size() || !replaceable(text.get(line))) continue;
                text.set(line, phrase(random.nextBoolean() ? right : left));
                changed = true;
                replaced++;
            }
            if (changed) rom.text(true, entry.getKey(), text);
        }

        // Every trainer line has its trainer in the table; leaders, the League, rivals and commanders keep theirs.
        Set<String> names = new HashSet<>(STORY_TRAINERS);
        for (Trainer trainer : trainers) if (trainer.isBoss() || trainer.isImportant()) names.add(name(trainer));
        names.remove("Grunt");
        Set<Integer> kept = new HashSet<>();
        for (Trainer trainer : trainers) if (names.contains(name(trainer))) kept.add(trainer.index);
        int bank = rom.game.first() ? 189 : 381;
        List<String> text = rom.text(false, bank);
        byte[] table = rom.readNARC(rom.game.first() ? "a/0/9/0" : "a/0/8/9").files.get(0);
        if (table.length != text.size() * 4) throw new IOException("Unexpected trainer dialogue layout");
        Map<Integer, DiyPokemonPoliticalNpcs3ds.Deck> decks = new HashMap<>();
        for (int line = 0; line < text.size(); line++) {
            int trainer = word(table, line * 4);
            if (kept.contains(trainer)) continue;
            DiyPokemonPoliticalNpcs3ds.Deck deck = decks.computeIfAbsent(trainer, id -> random.nextBoolean() ? right : left);
            String value = text.get(line), end = PAGE.substring(0, PAGE.length() - ROW.length());
            if (!replaceable(value)) continue;
            text.set(line, phrase(deck) + (value.endsWith(end) ? end : ""));
            replaced++;
        }
        rom.text(false, bank, text);
        return replaced;
    }

    private static String name(Trainer trainer) {
        String name = trainer.fullDisplayName == null ? "" : trainer.fullDisplayName;
        return name.substring(name.lastIndexOf(' ') + 1);
    }

    // The phrases are set in Hoenn and name one of its cities: here it is Castelia City.
    private static String phrase(DiyPokemonPoliticalNpcs3ds.Deck deck) {
        return wrap(deck.next().replace("Férrica", "Porcelana").replace("Hoenn", "Teselia"));
    }

    // Two rows per page.
    static String wrap(String phrase) {
        StringBuilder text = new StringBuilder();
        int row = 0, rows = 0;
        for (String word : phrase.trim().split(" +")) {
            if (row > 0 && row + 1 + word.length() > WIDTH) {
                text.append(++rows % 2 == 0 ? PAGE : ROW);
                row = 0;
            } else if (row > 0) {
                text.append(' ');
                row++;
            }
            text.append(word);
            row += word.length();
        }
        return text.toString();
    }

    // ---- Gifts of townspeople and Gym Leaders

    // WorkSet 0x8000, item; WorkSet 0x8001, quantity: how every script hands over an item.
    private static final int WORK_SET = 0x2A, ITEM = 0x8000, COUNT = 0x8001, GIFT_SIZE = 12;
    private static final int ITEM_NAME = 0x4D, ITEM_NAME_EX = 0x4E;
    // Sellers, prizes, menus, hidden items and the ones that ask for the item they give.
    private static final Set<Integer> NOT_GIFTS = new HashSet<>(Arrays.asList(
        52, 78, 210, 222, 506, 508, 510, 658, 700, 740, 836, 928, 1241, 1321));
    private static final Set<Integer> NOT_GIFTS_IN_FIRST = new HashSet<>(Arrays.asList(
        66, 78, 152, 210, 222, 510, 740, 842, 865, 887, 896));
    private static final int HIDDEN_ITEMS = 0x277E;
    // Rock Smash and Whirlpool: they open the way in Johto.
    private static final Set<Integer> KEPT_TMS = new HashSet<>(Arrays.asList(94, 171));
    private static final int LONGER_TM_TEXT = 784; // it also says where to go next

    static int gifts(DiyPokemonBoundlessRom rom, NARCArchive scripts, List<Integer> originalMoves, long seed) throws IOException {
        Random random = new Random(seed ^ 0x4749465449544D53L);
        ItemList allowed = rom.getAllowedItems(), useful = rom.getNonBadItems();
        String[] names = rom.getItemNames();
        List<Integer> moves = rom.getTMMoves(), single = new ArrayList<>(), stacked = new ArrayList<>();
        for (int item = 1; item < names.length && item < 639; item++)
            if (useful.isAllowed(item) && !useful.isTM(item) && !kept(item)) single.add(item);
        for (int item : rom.getRegularShopItems())
            if (useful.isAllowed(item) && !useful.isTM(item) && !kept(item)) stacked.add(item);

        // The TMs change places among themselves: each one is still obtained once.
        Set<Integer> given = new TreeSet<>();
        Map<Integer, List<Integer>> gifts = new TreeMap<>();
        for (int file = 0; file < scripts.files.size(); file++) {
            if ((rom.game.first() ? NOT_GIFTS_IN_FIRST : NOT_GIFTS).contains(file)) continue;
            byte[] script = scripts.files.get(file);
            for (int at = 0; at + GIFT_SIZE <= script.length; at++) {
                if (!gift(script, at)) continue;
                int item = word(script, at + 4), count = word(script, at + 10), tm = machine(item);
                if (count < 1 || count > 99 || item == 0 || item >= names.length) continue;
                if (tm > 0 ? KEPT_TMS.contains(tm) : kept(item) || !allowed.isAllowed(item)) continue;
                if (tm > 0) given.add(tm);
                gifts.computeIfAbsent(file, key -> new ArrayList<>()).add(at);
            }
        }
        List<Integer> shuffled = new ArrayList<>(given);
        Collections.shuffle(shuffled, random);
        Map<Integer, Integer> newTms = new HashMap<>();
        for (int tm : given) newTms.put(tm, shuffled.get(newTms.size()));

        Map<Integer, Set<Integer>> banks = banks(rom);
        int changed = 0;
        for (Map.Entry<Integer, List<Integer>> entry : gifts.entrySet()) {
            byte[] script = scripts.files.get(entry.getKey());
            // The same item in one script is the same gift: whether there is room for it and then the item itself.
            Map<Integer, Integer> now = new TreeMap<>();
            for (int at : entry.getValue()) {
                int item = word(script, at + 4), tm = machine(item);
                if (!now.containsKey(item)) {
                    List<Integer> pool = word(script, at + 10) > 1 ? stacked : single;
                    now.put(item, tm > 0 ? item(newTms.get(tm)) : pool.get(random.nextInt(pool.size())));
                }
                put(script, at + 4, now.get(item));
                changed++;
            }
            for (int at = 0; at + 5 <= script.length; at++) {
                int command = word(script, at);
                if ((command != ITEM_NAME && command != ITEM_NAME_EX) || (script[at + 2] & 0xFF) > 7) continue;
                Integer item = now.get(word(script, at + 3));
                if (item != null) {
                    put(script, at + 3, item);
                    at += 4;
                }
            }
            for (int bank : banks.getOrDefault(entry.getKey(), Collections.emptySet())) {
                List<String> text = rom.text(true, bank);
                boolean edited = false;
                for (int line = 0; line < text.size(); line++) {
                    String before = text.get(line), after = before;
                    for (Map.Entry<Integer, Integer> gift : now.entrySet()) {
                        int tm = machine(gift.getKey());
                        if (tm > 0) {
                            int other = machine(gift.getValue());
                            String was = move(rom, originalMoves.get(tm - 1)), current = move(rom, moves.get(tm - 1));
                            after = tmLine(before, tm, was, current, other, move(rom, moves.get(other - 1)), !rom.game.first() && bank == LONGER_TM_TEXT);
                        } else {
                            after = rename(before, names[gift.getKey()], names[gift.getValue()]);
                        }
                        if (!after.equals(before)) break;
                    }
                    if (after.equals(before)) continue;
                    text.set(line, after);
                    edited = true;
                }
                if (edited) rom.text(true, bank, text);
            }
        }
        return changed;
    }

    private static boolean gift(byte[] script, int at) {
        return word(script, at) == WORK_SET && word(script, at + 2) == ITEM && word(script, at + 6) == WORK_SET &&
            word(script, at + 8) == COUNT && !(at + GIFT_SIZE + 4 <= script.length && word(script, at + GIFT_SIZE + 2) == HIDDEN_ITEMS);
    }

    private static void put(byte[] data, int at, int value) {
        data[at] = (byte)value;
        data[at + 1] = (byte)(value >> 8);
    }

    // Poké Balls, fossils, berries, everything of the later generations that opens or evolves something, and Lucky Egg.
    // 504: the RageCandyBar that the Darmanitan statues ask for.
    private static boolean kept(int item) {
        return item >= 1 && item <= 16 || item >= 492 && item <= 500 || item == 576 || item >= 99 && item <= 105 || item == 572 ||
            item == 573 || item >= 149 && item <= 212 || item >= 639 || Arrays.asList(111, 112, 135, 136, 504).contains(item);
    }

    // Number of the TM of an item, 0 when it is not one: 1-92, 93-95 and the new ones.
    static int machine(int item) {
        return item >= 328 && item <= 419 ? item - 327 : item >= 618 && item <= 620 ? item - 525 :
            item >= 1024 && item < 1024 + 99 ? item - 928 : 0;
    }

    static int item(int machine) {
        return machine <= 92 ? machine + 327 : machine <= 95 ? machine + 525 : machine + 928;
    }

    private static String move(DiyPokemonBoundlessRom rom, int number) throws IOException {
        for (Move move : rom.getMoves()) if (move != null && move.number == number) return move.name;
        throw new IOException("Missing move " + number);
    }

    // What the giver says about the TM explains its move: it becomes a line about the new one.
    private static String tmLine(String line, int tm, String was, String current, int other, String move, boolean longer) {
        String plain = line.replace(PAGE, " ").replace(ROW, " ");
        String either = "(?:" + Pattern.quote(was) + "|" + Pattern.quote(current) + ")(?!\\p{L})";
        // The name of a move can be an ordinary word: alone it counts only when the line is about a TM.
        if (!Pattern.compile("TM0?" + tm + "(?!\\d)|(?s)TM.*(?<!\\p{L})" + either + "|That's " + either).matcher(plain).find()) return line;
        Matcher speaker = Pattern.compile("^(\\p{Lu}[\\p{L}’'. ]{0,15}: )").matcher(plain);
        String said = wrap((speaker.find() ? speaker.group(1) : "") + "TM" + (other < 10 ? "0" : "") + other + " contains " + move + "! Put it to good use!");
        String end = PAGE.substring(0, PAGE.length() - ROW.length());
        if (longer) return said + line.substring(Math.max(0, line.indexOf(PAGE)));
        return said + (line.endsWith(end) ? end : "");
    }

    // Only the page that names it is laid out again.
    private static String rename(String line, String before, String after) {
        if (before == null || before.length() < 4) return line;
        Pattern name = Pattern.compile("(?:\\b([Aa])n? )?(?<!\\p{L})" + Pattern.quote(before) + "(?!\\p{L})");
        StringBuilder result = new StringBuilder();
        for (String page : line.split(Pattern.quote(PAGE), -1)) {
            if (result.length() > 0) result.append(PAGE);
            Matcher match = name.matcher(page.replace(SCROLL, " ").replace(ROW, " "));
            if (!match.find()) {
                result.append(page);
                continue;
            }
            String article = match.group(1) == null ? "" : match.group(1) + ("AEIOU".indexOf(after.charAt(0)) < 0 ? " " : "n ");
            result.append(wrap(match.replaceAll(Matcher.quoteReplacement(article + after))));
        }
        return result.toString();
    }

    // ---- Vials

    // The two people who give a Berry Juice give a Moomoo Milk: the Berry Juice is now the Vial.
    static void vials(DiyPokemonBoundlessRom rom, NARCArchive scripts) throws IOException {
        for (byte[] script : scripts.files)
            for (int at = 0; at + GIFT_SIZE <= script.length; at++)
                if (gift(script, at) && word(script, at + 4) == DiyPokemonPlatinum.VIAL) put(script, at + 4, 33);
        for (int[] entry : rom.game.first() ? new int[][] {{53, 0}, {54, 1}, {279, 1}, {280, 2}}
                : new int[][] {{63, 0}, {64, 1}, {481, 1}, {482, 2}}) {
            List<String> text = rom.text(false, entry[0]);
            String line = text.get(DiyPokemonPlatinum.VIAL), now = entry[1] == 0
                ? "Cura los PS, el estado y los PP de" + ROW + "todo el equipo. Sus 2 cargas vuelven" + ROW + "al curarte en un Centro Pokémon."
                : line.replaceAll("Berry Juices?", entry[1] == 1 ? "Vial" : "Viales");
            if (now.equals(line)) throw new IOException("Unexpected item name " + line);
            text.set(DiyPokemonPlatinum.VIAL, now);
            rom.text(false, entry[0], text);
        }
    }

    // ---- Surprise trades: somebody of a Pokémon Center who only gives a piece of advice.

    private static final String TRADER_NAME = "Marcelo";
    private static final int ANSWER = 0x8010, SLOT = 0x8020, CHOSEN = 0x8021, CHECK = 0x8022,
        OFFERED = 0x40F1; // VAR_OFFERED of diy.c.

    // Whose script and text those are, and how each program checks and makes a trade.
    private enum Trader {
        ASPERTIA(870, 4, 172, 12, 13, "All right! Here's some advice", 37, 0x1B5, 0x1B4),
        STRIATON(16, 0, 13, 0, 2, "I've just learned that the more", 35, 0x1BF, 0x1BE);

        final int script, entry, text, advice, lines, names, check, trade;
        final String said;

        Trader(int script, int entry, int text, int advice, int lines, String said, int names, int check, int trade) {
            this.script = script;
            this.entry = entry;
            this.text = text;
            this.advice = advice;
            this.lines = lines;
            this.said = said;
            this.names = names;
            this.check = check;
            this.trade = trade;
        }

        static Trader of(DiyPokemonBoundlessRom rom) {
            return rom.game.first() ? STRIATON : ASPERTIA;
        }
    }

    static void trader(DiyPokemonBoundlessRom rom, NARCArchive scripts) throws IOException {
        Trader trader = Trader.of(rom);
        List<String> text = rom.text(true, trader.text);
        if (text.size() != trader.lines || !text.get(trader.advice).startsWith(trader.said))
            throw new IOException("Unexpected text of the trader");
        text.set(trader.advice, wrap("¡Hago intercambios sorpresa! Por cada medalla de Gimnasio que consigas, te doy dos.") + PAGE +
            wrap("¿Me cambias uno de tus Pokémon por un Pokémon sorpresa?"));
        int thanks = text.size(), no = thanks + 1, none = thanks + 2, bad = thanks + 3, trade = rom.game.trades;
        text.add(wrap("¡Cuídalo mucho! Seguro que trae mucha historia."));
        text.add(wrap("Pues qué pena... Si cambias de idea, aquí estaré."));
        text.add(wrap("¡Vuelve cuando consigas otra medalla y haremos dos intercambios sorpresa más!"));
        text.add(wrap("Ese no te lo puedo cambiar, lo siento."));
        rom.text(true, trader.text, text);
        List<String> names = rom.text(false, trader.names);
        if (names.size() != trade * 2) throw new IOException("Unexpected trade names");
        names.addAll(Arrays.asList(DiyPokemonPlatinum.TRADE_NAMES));
        names.add(TRADER_NAME);
        rom.text(false, trader.names, names);

        Script script = new Script(scripts.files.get(trader.script), trader.entry);
        script.op(0x2E, 0xA6, 0x547, 0x74);
        // Black and White have no command that tells the species: to check any Pokémon leaves in that variable whether there is an offer.
        if (rom.game.first()) script.op(0x28, CHECK, 0, trader.check, CHECK, trade, 0).unless(OFFERED, 0, "offer");
        else script.op(0x28, CHECK, 0, 0x2C0, CHECK, trade).unless(CHECK, 0, "offer");
        script.say(none).jump("end");
        script.label("offer").op(PARENT_MESSAGE, SCRIPT_TEXT, trader.advice, 0, 0).op(0x47, ANSWER).unless(ANSWER, 0, "no");
        script.op(0x3E, 0x28, SLOT, 0, 0x28, CHOSEN, 0, 0x107);
        if (!rom.game.first()) script.op(0);
        script.op(CHOSEN, SLOT, 0).unless(CHOSEN, 1, "no");
        // It accepts any species, and this is what the check answers to that: an Egg gets another answer.
        script.op(0x28, CHECK, 0, trader.check, CHECK, trade, SLOT).unless(CHECK, 2, "bad");
        script.op(trader.trade, trade, SLOT).say(thanks).jump("end");
        script.label("no").say(no).jump("end");
        script.label("bad").say(bad);
        script.label("end").op(0x28, CHECK, 0, 0x28, CHOSEN, 0, 0x28, SLOT, 0, 0x30, 0x2F, 2);
        scripts.files.set(trader.script, script.finish());
    }

    // Adds code at the end of a script file and points one of its entries there.
    private static final class Script {
        private final ByteArrayOutputStream out = new ByteArrayOutputStream();
        private final Map<String, Integer> labels = new HashMap<>();
        private final Map<Integer, String> jumps = new HashMap<>();
        private final int entry, start;

        Script(byte[] file, int entry) {
            out.write(file, 0, file.length);
            while (out.size() % 4 != 0) out.write(0);
            this.entry = entry * 4;
            start = out.size();
        }

        Script op(int... values) {
            for (int value : values) {
                out.write(value);
                out.write(value >> 8);
            }
            return this;
        }

        Script say(int line) {
            return op(PARENT_MESSAGE, SCRIPT_TEXT, line, 0, 0, 0x32, 0x3E);
        }

        Script label(String name) {
            labels.put(name, out.size());
            return this;
        }

        private void target(String label) {
            jumps.put(out.size(), label);
            op(0, 0);
        }

        Script jump(String label) {
            op(0x1E);
            target(label);
            return this;
        }

        // Goes to the label unless the variable has that value.
        Script unless(int variable, int value, String label) {
            op(9, variable, 8, value, 0x11, 1, 0x1F);
            out.write(0xFF);
            target(label);
            return this;
        }

        byte[] finish() {
            while (out.size() % 4 != 0) out.write(0);
            byte[] file = out.toByteArray();
            ByteBuffer data = DiyPokemonDsBinary.buffer(file);
            for (Map.Entry<Integer, String> jump : jumps.entrySet())
                data.putInt(jump.getKey(), labels.get(jump.getValue()) - jump.getKey() - 4);
            data.putInt(entry, start - entry - 4);
            return file;
        }
    }
}
