import com.dabomstew.pkrandom.ctr.GARCArchive;
import pptxt.N3DSTxtHandler;

import java.io.IOException;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.Locale;
import java.util.Random;
import java.util.TreeSet;

// Pokémon Omega Ruby (USA, Rev. 2). Replaces filler lines of townspeople and the lines of regular trainers
// in the Spanish text with the satirical phrases of DiyPokemonFrases. Lines are classified with the English
// text (same indices) and only the Spanish files are rewritten, so other languages keep the original text.
final class DiyPokemonPoliticalNpcs3ds {
    static final String TRAINER_OFFSETS = "a/1/3/5";
    static final String ZONES = "a/0/1/3";
    static final String ENGLISH_STORY = "a/0/8/1";
    static final String ENGLISH_STRINGS = "a/0/7/3";
    private static final int ZONE_DATA = 536;
    private static final int ZONE_SIZE = 0x38;
    private static final int[] TRAINER_TEXTS = {23, 34, 35};
    private static final int SKIPPED_STORY_TEXT = 551; // Rustboro surprise trader
    private static final int ORAS = 1;
    private static final int WIDTH = 46;
    private static final String[] KEYWORDS = {
        "here", "take this", "take it", "give", "receive", "obtain", "tm", "hm", "badge", "gym", "team ",
        "aqua", "magma", "wally", "steven", "archie", "maxie", "birch", "may", "brendan", "devon", "stone",
        "please", "go to", "north", "south", "east", "west", "pokédex", "key", "ticket", "berry", "berries",
        "it’s a", "it's a", "there’s a", "there's a", "zinnia", "lisia", "wallace", "contest", "secret base",
        "mega", "draco", "orb", "save", "trade", "nurse", "heal", "buy", "sell", "money", "follow", "wait",
        "listen", "help", "need", "quick", "hurry", "eon", "flute", "ferry", "ship", "ss", "s.s.",
        "cable car", "thank you",
    };
    // Whole words: "here" must not block "there", nor "ss" every line with "grass" in it.
    private static final java.util.regex.Pattern KEYWORD = java.util.regex.Pattern.compile(
        "(?<![\\p{L}])(?:" + String.join("|", java.util.Arrays.stream(KEYWORDS)
            .map(word -> java.util.regex.Pattern.quote(word.trim())).toArray(String[]::new)) + ")(?![\\p{L}])");

    // Pokémon Y (USA): zone scripts and zone data (last file), English/Spanish texts and the table that gives the
    // trainer of each trainer-dialogue line ((trainer ID, message type) per line, file 1).
    static final String KALOS_ZONES = "a/0/1/2";
    static final String KALOS_ENGLISH_STORY = "a/0/8/2";
    static final String KALOS_SPANISH_STORY = "a/0/8/6";
    static final String KALOS_ENGLISH_STRINGS = "a/0/7/4";
    static final String KALOS_SPANISH_STRINGS = "a/0/7/8";
    static final String KALOS_TRAINER_LINES = "a/1/4/2";
    private static final int KALOS_TRAINER_TEXT = 22;
    private static final int XY = 0;
    private static final String[] KALOS_KEYWORDS = {
        "here", "take this", "take it", "give", "receive", "obtain", "tm", "hm", "badge", "gym", "team ",
        "flare", "shauna", "tierno", "trevor", "serena", "calem", "sycamore", "lysandre", "xerosic", "aliana",
        "celosia", "bryony", "mable", "az", "diantha", "sina", "dexio", "korrina", "gurkinn", "professor",
        "please", "go to", "north", "south", "east", "west", "pokédex", "key", "ticket", "berry", "berries",
        "it’s a", "it's a", "there’s a", "there's a", "mega", "ring", "holo caster", "skates", "save", "trade",
        "nurse", "heal", "buy", "sell", "money", "follow", "wait", "listen", "help", "need", "quick", "hurry",
        "flute", "train", "tmv", "taxi", "thank you", "power plant", "prism tower", "pokémon village",
        "ultimate weapon", "legendary", "xerneas", "yveltal", "zygarde", "correct", "wrong", "answer",
        "question", "quiz", "guess", "prize", "reward", "bingo", "too bad", "enjoy", "handed", "exchange", "rod",
        "you got", "fossil", "restore", "choose", "pick", "accept", "deliver", "bring", "show me", "lend",
        "try this", "use this", "have this", "for you",
    };
    private static final java.util.regex.Pattern KALOS_KEYWORD = java.util.regex.Pattern.compile(
        "(?<![\\p{L}])(?:" + String.join("|", java.util.Arrays.stream(KALOS_KEYWORDS)
            .map(word -> java.util.regex.Pattern.quote(word.trim())).toArray(String[]::new)) + ")(?![\\p{L}])");
    private static final java.util.regex.Pattern KALOS_STORY = java.util.regex.Pattern.compile(
        "\\b(flare|shauna|tierno|trevor|serena|calem|sycamore|lysandre|xerosic|aliana|celosia|bryony|mable|az|" +
        "diantha|sina|dexio|korrina|gurkinn|grunts?|team flare|you again|dad|father|mom|mother|boss|admin|" +
        "scientist|looker|emma|essentia)\\b|\\[var trname",
        java.util.regex.Pattern.CASE_INSENSITIVE);

    // Story scenes are runs of consecutive lines; a line close to one that names a story character or
    // addresses the player by name belongs to a scene (Devon robbery, rival, Team Magma) and is kept.
    // Whole words only: "may" must not match "maybe" nor "team" match "steam", or ordinary townspeople
    // would be taken for story scenes.
    private static final java.util.regex.Pattern STORY = java.util.regex.Pattern.compile(
        "\\b(aqua|magma|wally|steven|archie|maxie|birch|may|brendan|devon|courtney|matt|tabitha|shelly|peeko|" +
        "briney|wanda|zinnia|grunts?|team aqua|team magma|you again|kid trainer|dad|father|mom|boss|keelhaul)\\b|mr\\. stone|\\[var trname",
        java.util.regex.Pattern.CASE_INSENSITIVE);
    private static final int SCENE_RADIUS = 2;
    // Townspeople of the first places that sit next to a scene line: Littleroot (66), Route 101 (226)
    // and Oldale (60). They are checked by hand and always get a phrase.
    private static final java.util.Map<Integer, int[]> TOWNSPEOPLE = new java.util.HashMap<>();
    static {
        TOWNSPEOPLE.put(66, new int[]{6, 8, 9, 13});
        TOWNSPEOPLE.put(226, new int[]{6, 7});
        TOWNSPEOPLE.put(60, new int[]{3, 6});
    }

    private DiyPokemonPoliticalNpcs3ds() { }

    // Scene lines do not always name a character (on Mt. Chimney the admin just says "Ahh... Ahh..."), and
    // replacing one can leave the cutscene waiting forever. Everything from the first line that
    // names a story character to the end of the file is taken as scene (Maxie's last line on Mt. Chimney names
    // no one either), besides the lines around each of them.
    static boolean[] storyScene(List<String> english) {
        return storyScene(english, STORY);
    }

    static boolean[] storyScene(List<String> english, java.util.regex.Pattern story) {
        boolean[] marked = new boolean[english.size()], scene = new boolean[english.size()];
        int first = -1;
        for (int line = 0; line < marked.length; line++) {
            marked[line] = story.matcher(english.get(line)).find();
            if (marked[line] && first < 0) first = line;
        }
        for (int line = 0; line < marked.length; line++) {
            if (!marked[line]) continue;
            for (int near = Math.max(0, line - SCENE_RADIUS); near <= Math.min(marked.length - 1, line + SCENE_RADIUS); near++)
                scene[near] = true;
        }
        for (int line = Math.max(first, 0); first >= 0 && line < scene.length; line++) scene[line] = true;
        return scene;
    }

    // Lines of a story text that may get a phrase.
    static boolean[] replaceable(int text, List<String> english, List<String> spanish) {
        boolean[] scene = storyScene(english), result = new boolean[english.size()];
        for (int line : TOWNSPEOPLE.getOrDefault(text, new int[0]))
            if (line < scene.length) scene[line] = false;
        for (int line = 0; line < english.size(); line++)
            result[line] = !scene[line] && filler(english.get(line), spanish.get(line));
        return result;
    }

    // Returns the number of replaced lines.
    static int apply(GARCArchive zones, GARCArchive englishStory, GARCArchive spanishStory,
                     GARCArchive englishStrings, GARCArchive spanishStrings, byte[] offsets, long seed) throws IOException {
        Random random = new Random(seed ^ 0x504F4C4954494341L);
        Deck right = new Deck(random, DiyPokemonFrases.DERECHA);
        Deck left = new Deck(random, DiyPokemonFrases.IZQUIERDA);
        TreeSet<Integer> starts = trainerStarts(offsets);
        TreeSet<Integer> protectedStarts = new TreeSet<>();
        // ORAS trainer IDs tagged LEADER, ELITE or CHAMPION, including rematches.
        for (int id : new int[]{271, 552, 553, 554, 555, 556, 557, 561, 563, 567, 569, 570, 571, 572,
                                680, 909, 910, 911, 912, 913, 942, 943}) {
            protectedStarts.add(((offsets[id * 2] & 255) | ((offsets[id * 2 + 1] & 255) << 8)) / 2);
        }
        boolean[] facilityRight = new boolean[372];
        for (int i = 0; i < facilityRight.length; i++) facilityRight[i] = random.nextBoolean();
        int replaced = 0;
        for (int text : storyTexts(zones.getFile(ZONE_DATA), englishStory.files.size())) {
            List<String> english, spanish;
            try {
                english = N3DSTxtHandler.readTexts(englishStory.getFile(text), true, ORAS);
                spanish = N3DSTxtHandler.readTexts(spanishStory.getFile(text), true, ORAS);
            } catch (Exception error) {
                continue; // Text with variables the handler cannot parse; keep it.
            }
            if (english.size() != spanish.size()) continue;
            boolean changed = false;
            boolean[] allowed = replaceable(text, english, spanish);
            for (int line = 0; line < english.size(); line++) {
                if (!allowed[line]) continue;
                spanish.set(line, wrap((random.nextBoolean() ? right : left).next()));
                changed = true;
                replaced++;
            }
            if (!changed) continue;
            try {
                spanishStory.setFile(text, N3DSTxtHandler.saveEntry(spanishStory.getFile(text), spanish, ORAS));
            } catch (Exception error) {
                continue; // Keep the original file if it cannot be rebuilt.
            }
        }
        for (int text : TRAINER_TEXTS) {
            List<String> english, spanish;
            try {
                english = N3DSTxtHandler.readTexts(englishStrings.getFile(text), true, ORAS);
                spanish = N3DSTxtHandler.readTexts(spanishStrings.getFile(text), true, ORAS);
            } catch (Exception error) {
                continue;
            }
            if (english.size() != spanish.size()) continue;
            if (english.size() != (text == 23 ? 2848 : facilityRight.length * 3))
                throw new IOException("Unexpected trainer dialogue layout");
            Deck deck = null; boolean protectedTrainer = false;
            for (int line = 0; line < english.size(); line++) {
                // Both facility tables use the same trainer order and three messages per trainer.
                if (text == 23 && starts.contains(line)) {
                    deck = random.nextBoolean() ? right : left;
                    protectedTrainer = protectedStarts.contains(line);
                }
                if (protectedTrainer) continue;
                if (text != 23) deck = facilityRight[line / 3] ? right : left;
                String value = english.get(line).replace("Gym Trainers", "Trainers").replace("Gym Trainer", "Trainer");
                // Leaders, the Elite Four and story battles speak in several boxes; keep those.
                if (value.contains("\\c") || !filler(value, spanish.get(line))) continue;
                spanish.set(line, wrap(deck.next()));
                replaced++;
            }
            spanishStrings.setFile(text, N3DSTxtHandler.saveEntry(spanishStrings.getFile(text), spanish, ORAS));
        }
        return replaced;
    }

    // Pokémon Y: same rules with the Kalos story names. Trainers with a role in ZX (leaders, Elite Four, rivals,
    // Team Flare bosses) keep their lines; there is no Battle Maison text to change.
    static int applyKalos(GARCArchive zones, GARCArchive englishStory, GARCArchive spanishStory,
                          GARCArchive englishStrings, GARCArchive spanishStrings, byte[] trainerLines,
                          java.util.Set<Integer> protectedTrainers, long seed) throws IOException {
        Random random = new Random(seed ^ 0x504F4C4954494341L);
        Deck right = new Deck(random, DiyPokemonFrases.DERECHA);
        Deck left = new Deck(random, DiyPokemonFrases.IZQUIERDA);
        int replaced = 0;
        for (int text : storyTexts(zones.getFile(zones.files.size() - 1), englishStory.files.size(), -1)) {
            List<String> english, spanish;
            try {
                english = N3DSTxtHandler.readTexts(englishStory.getFile(text), true, XY);
                spanish = N3DSTxtHandler.readTexts(spanishStory.getFile(text), true, XY);
            } catch (Exception error) {
                continue;
            }
            if (english.size() != spanish.size()) continue;
            boolean[] scene = storyScene(english, KALOS_STORY);
            boolean changed = false;
            for (int line = 0; line < english.size(); line++) {
                if (scene[line] || !kalosFiller(english.get(line), spanish.get(line))) continue;
                spanish.set(line, wrap((random.nextBoolean() ? right : left).next()));
                changed = true;
                replaced++;
            }
            if (!changed) continue;
            try {
                spanishStory.setFile(text, N3DSTxtHandler.saveEntry(spanishStory.getFile(text), spanish, XY));
            } catch (Exception error) {
                continue;
            }
        }
        List<String> english = N3DSTxtHandler.readTexts(englishStrings.getFile(KALOS_TRAINER_TEXT), true, XY);
        List<String> spanish = N3DSTxtHandler.readTexts(spanishStrings.getFile(KALOS_TRAINER_TEXT), true, XY);
        if (english.size() != spanish.size() || trainerLines.length != english.size() * 4)
            throw new IOException("Unexpected trainer dialogue layout");
        java.util.Map<Integer, Deck> decks = new java.util.HashMap<>();
        for (int line = 0; line < english.size(); line++) {
            int trainer = (trainerLines[line * 4] & 255) | (trainerLines[line * 4 + 1] & 255) << 8;
            if (protectedTrainers.contains(trainer)) continue;
            Deck deck = decks.computeIfAbsent(trainer, id -> random.nextBoolean() ? right : left);
            String value = english.get(line).replace("Gym Trainers", "Trainers").replace("Gym Trainer", "Trainer");
            if (value.contains("\\c") || !kalosFiller(value, spanish.get(line))) continue;
            spanish.set(line, wrap(deck.next()));
            replaced++;
        }
        spanishStrings.setFile(KALOS_TRAINER_TEXT,
            N3DSTxtHandler.saveEntry(spanishStrings.getFile(KALOS_TRAINER_TEXT), spanish, XY));
        return replaced;
    }

    // Trainer IDs share offsets and are not sorted. Each offset points into the u16 message types.
    static TreeSet<Integer> trainerStarts(byte[] offsets) throws IOException {
        TreeSet<Integer> starts = new TreeSet<>();
        if (offsets.length != 950 * 2) throw new IOException("Unexpected trainer offset count");
        for (int i = 0; i < offsets.length; i += 2) {
            int offset = (offsets[i] & 255) | ((offsets[i + 1] & 255) << 8);
            if ((offset & 1) != 0 || offset >= 2848 * 2) throw new IOException("Invalid trainer offset");
            starts.add(offset / 2);
        }
        if (!starts.contains(0)) throw new IOException("Missing initial trainer offset");
        return starts;
    }

    static TreeSet<Integer> storyTexts(byte[] zoneData, int count) {
        return storyTexts(zoneData, count, SKIPPED_STORY_TEXT);
    }

    static TreeSet<Integer> storyTexts(byte[] zoneData, int count, int skipped) {
        TreeSet<Integer> texts = new TreeSet<>();
        for (int offset = 0; offset + ZONE_SIZE <= zoneData.length; offset += ZONE_SIZE) {
            int text = (zoneData[offset + 6] & 0xFF) | (zoneData[offset + 7] & 0xFF) << 8;
            if (text < count && text != skipped) texts.add(text);
        }
        return texts;
    }

    private static boolean filler(String english, String spanish) {
        return filler(english, spanish, KEYWORD);
    }

    // Pokémon Y: the text keeps its "\\n", "\\c" and "\\r" breaks inside the line, so they become spaces before
    // looking for whole words ("answer!\\cHere's your prize" must find "here"). Kalos signs are written in
    // Title Case ("Ambrette Aquarium", "Fossil Lab\\nWe restore..."), so a first row made only of capitalized
    // words is a sign and keeps its text.
    static boolean kalosFiller(String english, String spanish) {
        String plain = english.replace("\\n", " ").replace("\\c", " ").replace("\\r", " ").replaceAll("\\s+", " ").trim();
        String first = english.split("\\\\[ncr]", 2)[0].trim();
        if (first.matches("(\\p{Lu}[\\p{L}’'.-]*)( \\p{Lu}[\\p{L}’'.-]*){0,4}[!:]?")) return false;
        return filler(plain, spanish, KALOS_KEYWORD);
    }

    static boolean filler(String english, String spanish, java.util.regex.Pattern keyword) {
        String value = english.trim();
        if (value.isEmpty() || value.matches("(?s).*[\u2190-\u2193].*") || value.contains("[") || spanish.contains("[") || value.length() < 12) return false;
        if (value.endsWith("?") || value.endsWith("?!") || value.contains("...?")) return false;
        int capitals = 0;
        for (char c : value.toCharArray()) {
            capitals = Character.isUpperCase(c) ? capitals + 1 : 0;
            if (capitals >= 4) return false; // signs and place names
        }
        String lower = value.toLowerCase(Locale.ROOT);
        return !keyword.matcher(lower).find();
    }

    // Two lines per box, boxes separated like the game's own text.
    static String wrap(String phrase) {
        List<String> lines = new ArrayList<>();
        StringBuilder current = new StringBuilder();
        for (String word : phrase.split(" ")) {
            if (current.length() > 0 && current.length() + 1 + word.length() > WIDTH) {
                lines.add(current.toString());
                current.setLength(0);
            }
            if (current.length() > 0) current.append(' ');
            current.append(word);
        }
        lines.add(current.toString());
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < lines.size(); i++) {
            if (i > 0) text.append(i % 2 == 0 ? "\\c\\n" : "\\n");
            text.append(lines.get(i));
        }
        return text.toString();
    }

    // Draws every phrase once before repeating any.
    static final class Deck {
        private final Random random;
        private final List<String> cards = new ArrayList<>();

        private final String[] phrases;

        Deck(Random random, String[] phrases) {
            this.phrases = phrases;
            this.random = random;
        }

        String next() {
            if (cards.isEmpty()) {
                cards.addAll(Arrays.asList(phrases));
                Collections.shuffle(cards, random);
            }
            return cards.remove(cards.size() - 1);
        }
    }
}
