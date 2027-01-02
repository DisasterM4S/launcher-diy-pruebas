import com.dabomstew.pkrandom.newnds.NARCArchive;
import com.dabomstew.pkrandom.pokemon.Effectiveness;
import com.dabomstew.pkrandom.pokemon.MegaEvolution;
import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.pokemon.Trainer;
import com.dabomstew.pkrandom.pokemon.Type;
import com.dabomstew.pkrandom.romhandlers.RomHandler;

import java.io.File;
import java.io.IOException;
import java.io.RandomAccessFile;
import java.lang.reflect.InvocationTargetException;
import java.net.URL;
import java.net.URLClassLoader;
import java.nio.ByteBuffer;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.TreeSet;
import java.util.WeakHashMap;

// Black, White, Black 2 and White 2 (USA) with the rules that need code, and the patch of Black 2:
//
// Pokémon Boundless Black 2 v1.1.0, a fan patch of Black 2 (USA) with nine generations of Pokémon, the Fairy type and its
// own numbers for the new species. ZX has those limits all over its code, so this game uses the changed copy of some of
// its classes that the Boundless folder has. Here is only what goes around them.
final class DiyPokemonBoundless {
    private static final String CODE = "IMWE", CLASSES = "Boundless";

    // What works with its own data.
    private static final Set<String> OPTIONS = new LinkedHashSet<>(Arrays.asList(
        "Starters", "TwoEvolutionStarters", "RivalStarter", "WildEncounters", "SimilarWild", "NoWildLegendaries",
        "WildEvolutionLevels", "WildPowerCurve", "WildVariety", "WildHeldItems", "EasierCatching", "Trainers",
        "SimilarTrainers", "NoTrainerLegendaries", "EasyRivals", "HardRivals", "ExtremeRivals", "Types", "ShuffleStats",
        "Abilities", "Pickup", "Learnsets", "MovePower", "MoveAccuracy", "MoveType", "MovePp", "MoveCategory", "FieldItems",
        "Evolutions", "LevelEvolutions", "EasierEvolutions", "Tms", "TmCompatibility", "StaticPokemon", "Trades",
        "Tutors", "Shops", "UniversalHms", "FastText", "StartingRareCandies",
        "GymPowerCurve", "TrainerRandomMoves", "BossTeams", "NoStaticLegendaries", "FasterLevels", "WildMegaStones", "GiftItems",
        "PoliticalNpcs", "HeartScales", "MartRareCandies", "QuickBalls", "ShinyRate", "FastEggs", "FixedBattleStyle",
        "HealingAfterOpponent", "Permadeath", "NuzlockeAssist", "NuzlockeDuplicates", "LeagueRules", "Vials", "WonderTrades",
        "RotatingTeam", "GymWheel", "MedalCards", "SaveReminder", "ShowdownExport", DiyPokemonEviolite.OPTION));

    // What Black, White, Black 2 and White 2 share with it, and FieldHms, which the patch already has. The rest of its options
    // need Launcher DIY to read the save of the patch.
    static final Set<String> UNOVA_OPTIONS = new LinkedHashSet<>(Arrays.asList(
        "GiftItems", "PoliticalNpcs", "HeartScales", "MartRareCandies", "QuickBalls", "ShinyRate", "FastEggs", "FixedBattleStyle",
        "HealingAfterOpponent", "Permadeath", "NuzlockeAssist", "NuzlockeDuplicates", "LeagueRules", "Vials", "WonderTrades",
        "FieldHms", DiyPokemonEviolite.OPTION));

    // What is different in each game: its compiled module, its species, its trades and the places of its program.
    static final class Game {
        final String name, code;
        final int species, trades, base, freeMemoryAt, levelCap, autoloads, shift;
        final String[][] hooks;
        final String[] module;

        private Game(String name, String code, int species, int trades, int base, int freeMemoryAt, int levelCap, int autoloads, int shift,
                     String[][] hooks, String[] module) {
            this.name = name;
            this.code = code;
            this.species = species;
            this.trades = trades;
            this.base = base;
            this.freeMemoryAt = freeMemoryAt;
            this.levelCap = levelCap;
            this.autoloads = autoloads;
            this.shift = shift;
            this.hooks = hooks;
            this.module = module;
        }

        boolean patched() {
            return this == BOUNDLESS;
        }

        // Black and White: another program, other files and no modes of difficulty.
        boolean first() {
            return this == BLACK || this == WHITE;
        }

        String tradesPath() {
            return first() ? "a/1/6/5" : "a/1/6/3";
        }

        // A byte for each item: the pockets of the Bag of a battle where it is.
        String battlePockets() {
            return first() ? "a/2/3/2" : "a/2/2/8";
        }
    }

    static final Game BOUNDLESS = new Game("Boundless Black 2", CODE, 1085, 35, DiyPokemonBoundlessCode.BASE, 0x0207B3F0, 0, 6, 0,
        DiyPokemonBoundlessCode.HOOKS, DiyPokemonBoundlessCode.CODE);
    static final Game BLACK2 = new Game("Black 2", "IREO", 649, 31, DiyPokemonBlack2Code.BASE, DiyPokemonBlack2Code.FREE_MEMORY_AT,
        DiyPokemonBlack2Code.LEVEL_CAP, 4, 0, DiyPokemonBlack2Code.HOOKS, DiyPokemonBlack2Code.CODE);
    static final Game WHITE2 = new Game("White 2", "IRDO", 649, 31, DiyPokemonWhite2Code.BASE, DiyPokemonWhite2Code.FREE_MEMORY_AT,
        DiyPokemonWhite2Code.LEVEL_CAP, 4, 0x40, DiyPokemonWhite2Code.HOOKS, DiyPokemonWhite2Code.CODE);
    static final Game BLACK = new Game("Black", "IRBO", 649, 13, DiyPokemonBlackCode.BASE, DiyPokemonBlackCode.FREE_MEMORY_AT,
        DiyPokemonBlackCode.LEVEL_CAP, 4, 0, DiyPokemonBlackCode.HOOKS, DiyPokemonBlackCode.CODE);
    static final Game WHITE = new Game("White", "IRAO", 649, 13, DiyPokemonWhiteCode.BASE, DiyPokemonWhiteCode.FREE_MEMORY_AT,
        DiyPokemonWhiteCode.LEVEL_CAP, 4, 0x20, DiyPokemonWhiteCode.HOOKS, DiyPokemonWhiteCode.CODE);

    // Leaders in badge order (Cheren, Roxie, Burgh, Elesa, Clay, Skyla, Drayden, Marlon), and the same ones in Challenge Mode.
    static final int[] LEADER_IDS = {156, 157, 154, 153, 158, 155, 159, 160}, CHALLENGE_LEADER_IDS = {764, 765, 766, 767, 768, 769, 770, 771};
    // Shauntal, Grimsley, Caitlin, Marshal and Iris, in the order of LEAGUE_ZONES.
    static final int[] LEAGUE_TRAINERS = {38, 39, 40, 41, 341}, CHALLENGE_LEAGUE_TRAINERS = {772, 774, 773, 775, 776};
    private static final int[] LEAGUE_ZONES = {140, 142, 141, 143, 144};
    // In Black and White, Shauntal, Grimsley, Marshal and Caitlin, and then N and Ghetsis, whose castle goes by its place name.
    private static final int[][] FIRST_LEAGUE = {{228}, {230}, {229}, {231}, {586, 587, 232}};
    private static final int[] FIRST_LEAGUE_ZONES = {140, 141, 142, 143, 45};
    private static final int LEAGUE_PLACE = 44, LEAGUE_MARGIN = 3;
    // The level caps that the patch has already, by badges.
    static final int[] CAPS = {15, 21, 28, 34, 38, 45, 53, 58, 74};
    // "Progresión más rápida": Marlon's 58 becomes 70, the Elite Four's 66-72 become 80-85 and Iris's 74 becomes 90.
    static final int[][] CURVE = {
        {1, 1}, {5, 5}, {10, 11}, {15, 17}, {27, 36}, {38, 51}, {45, 59}, {58, 70}, {66, 80}, {72, 85}, {74, 90}, {85, 97}, {100, 100},
    };

    private DiyPokemonBoundless() { }

    // Also true for its variants.
    static boolean matches(String source) {
        return game(source) == BOUNDLESS;
    }

    // Null for the other games.
    static Game game(String source) {
        if (!source.toLowerCase().endsWith(".nds")) return null;
        try (RandomAccessFile file = new RandomAccessFile(source, "r")) {
            byte[] code = new byte[4];
            file.seek(0x0C);
            file.readFully(code);
            return byCode(new String(code, StandardCharsets.US_ASCII));
        } catch (IOException ignored) {
            return null;
        }
    }

    private static Game byCode(String code) {
        for (Game game : new Game[] {BOUNDLESS, BLACK2, WHITE2, BLACK, WHITE}) if (game.code.equals(code)) return game;
        return null;
    }

    static boolean is(RomHandler rom) {
        return CODE.equals(rom.getROMCode());
    }

    // Black, White, Black 2 or White 2, without the patch.
    static boolean isUnova(RomHandler rom) {
        Game game = byCode(rom.getROMCode());
        return game != null && !game.patched();
    }

    // Starts the randomizer again with the changed classes before those of ZX. False when it is already so.
    static boolean restart(String[] args) {
        ClassLoader system = ClassLoader.getSystemClassLoader();
        if (DiyPokemonBoundless.class.getClassLoader() != system) return false;
        try {
            List<URL> places = new ArrayList<>();
            for (String entry : System.getProperty("java.class.path").split(File.pathSeparator)) {
                File changed = new File(entry, CLASSES);
                if (changed.isDirectory()) places.add(0, changed.toURI().toURL());
                places.add(new File(entry).toURI().toURL());
            }
            ClassLoader loader = new URLClassLoader(places.toArray(new URL[0]), system.getParent());
            Thread.currentThread().setContextClassLoader(loader);
            loader.loadClass("DiyPokemonRandomizer").getMethod("main", String[].class).invoke(null, (Object)args);
            return true;
        } catch (InvocationTargetException error) {
            throw new IllegalStateException(error.getCause());
        } catch (IOException | ReflectiveOperationException error) {
            throw new IllegalStateException(error);
        }
    }

    // The type chart of the games that have the Fairy type.
    static void useFairies() {
        try {
            DiyPokemonRenegade.setFinal(Effectiveness.class, "gen2Through5Table", DiyPokemonRenegade.field(Effectiveness.class, "gen6PlusTable").get(null));
            DiyPokemonRenegade.setFinal(Type.class, "GEN2THROUGH5", Type.GEN6PLUS);
        } catch (ReflectiveOperationException error) {
            throw new IllegalStateException(error);
        }
    }

    // Its regional forms that evolve: they are in no list of ZX.
    @SuppressWarnings("unchecked")
    static List<Pokemon> formsThatEvolve(RomHandler rom) {
        if (!is(rom)) return Collections.emptyList();
        try {
            return (List<Pokemon>)rom.getClass().getMethod("getFormsThatEvolve").invoke(rom);
        } catch (ReflectiveOperationException error) {
            throw new IllegalStateException(error);
        }
    }

    // Its program has more parts than that of Black 2, and the last one ends just where there is room for this routine:
    // the 24 bytes before 0x01FFFFE0, in the fast memory of the console.
    static byte[] startingCandies(byte[] arm9, byte[] newGame) throws IOException {
        final int base = 0x02004000, params = 0xFB0, list = 0x020CA25C - base, last = list + 0x50, size = 0x6C28, room = 24;
        ByteBuffer data = DiyPokemonDsBinary.buffer(arm9);
        if (data.getInt(params) != base + list || data.getInt(params + 4) != base + arm9.length || list + 0x60 != arm9.length ||
                data.getInt(last) != 0x01FF93A0 || data.getInt(last + 4) != size)
            throw new IOException("Unexpected ARM9 layout in Boundless Black 2");
        byte[] routine = new byte[room];
        DiyPokemonDsBinary.startingCandies(arm9, routine, 0, 0x01FF93A0 + size, 0x8B294, 0x02007FD9, 0x7D8);
        DiyPokemonDsBinary.startingCandiesInSequels(newGame, false, 0x01FF93A0 + size);
        byte[] longer = new byte[arm9.length + room];
        System.arraycopy(arm9, 0, longer, 0, list);
        System.arraycopy(routine, 0, longer, list, room);
        System.arraycopy(arm9, list, longer, list + room, arm9.length - list);
        data = DiyPokemonDsBinary.buffer(longer);
        data.putInt(params, base + list + room);
        data.putInt(params + 4, base + longer.length);
        data.putInt(last + room + 4, size + room);
        return longer;
    }

    // ---- Rules that need code: Negro2/diy.c, compiled into DiyPokemonBoundlessCode

    // The other forms of each species, which ZX does not know: their abilities and base stats, as DiyPokemonMoveData writes them.
    static String forms(RomHandler rom) throws IOException {
        List<byte[]> stats = ((DiyPokemonBoundlessRom)rom).readNARC("a/0/1/6").files;
        StringBuilder text = new StringBuilder();
        for (int species = 1; species <= BOUNDLESS.species; species++) {
            byte[] own = stats.get(species);
            int first = DiyPokemonPlatinum.word(own, 0x1C), forms = own[0x20] & 0xFF;
            for (int form = 1; first > 0 && form < forms && first + form - 1 < stats.size(); form++) {
                byte[] data = stats.get(first + form - 1);
                text.append("A ").append(species).append(' ').append(form);
                for (int slot = 0; slot < 3; slot++) text.append(' ').append(data[0x18 + slot] & 0xFF | (data[0x35 + slot] & 1) << 8);
                text.append("\nB ").append(species).append(' ').append(form);
                // Speed goes after the special ones.
                for (int at : new int[] {0, 1, 2, 4, 5, 3}) text.append(' ').append(data[at] & 0xFF);
                text.append('\n');
            }
        }
        return text.toString();
    }

    static final String ITEM_DATA = "a/0/2/4";
    // struct DiyConfig of diy.c.
    private static final int OPTIONS_AT = 4, CAPS_AT = 8, STORY_AT = 17, LEAGUE_AT = 117, LEAGUE_ZONES_AT = 122, PLACE_AT = 127,
        OFFER_AT = 128, WILD_ZONES_AT = 129, FIRST_NAME_AT = 130, NAMES_AT = 132, ZONES_AT = 134, PLACES = 176, ZONES = 128,
        LEVELS_AT = ZONES_AT + PLACES; // Only in the games without the patch.
    private static final String[] FLAGS = {
        "MartRareCandies", "QuickBalls", "HealingAfterOpponent", "Permadeath", "NuzlockeAssist", "NuzlockeDuplicates", "LeagueRules",
        "Vials", "HeartScales", "StartingRareCandies",
    };
    private static final int ARM9 = 0x02004000, PARAMS = 0xFB0;
    // First address of each overlay with a hook in Black 2: all of them are 64 bytes later in White 2.
    private static final int[][] OVERLAYS = {
        {12, 0x021503C0}, {33, 0x02176B00}, {36, 0x0217F600}, {142, 0x021998C0}, {165, 0x02199A00}, {167, 0x021998C0}, {168, 0x021DDA60}, {279, 0x021E8BE0}, {286, 0x021F4440},
    };
    // The same in Black: 32 bytes later in White.
    private static final int[][] FIRST_OVERLAYS = {
        {10, 0x02155160}, {21, 0x02187F00}, {70, 0x021B6100}, {91, 0x021B6240}, {93, 0x021B6100}, {197, 0x0220B120},
    };

    // The module fills the first Bag itself when there is more than the candies to put in it.
    static boolean ownBag(Set<String> selected) {
        return selected.contains("HeartScales") || selected.contains("Vials");
    }

    static void install(DiyPokemonBoundlessRom rom, Set<String> selected) throws IOException {
        Game game = rom.game;
        List<String[]> hooks = new ArrayList<>();
        for (String[] hook : game.hooks) {
            boolean levels = selected.contains("FasterLevels") || selected.contains("LeagueRules") || selected.contains("MedalCards");
            if ("LEVEL".equals(hook[0]) ? levels : !Collections.disjoint(selected, Arrays.asList(hook[0].split(" ")))) hooks.add(hook);
        }
        if (hooks.isEmpty()) return;

        byte[] module = DiyPokemonDsBinary.hex(String.join("", game.module));
        ByteBuffer config = DiyPokemonDsBinary.buffer(module);
        int flags = 0;
        for (int i = 0; i < FLAGS.length; i++) if (selected.contains(FLAGS[i])) flags |= 1 << i;
        config.putInt(OPTIONS_AT, flags);
        boolean faster = selected.contains("FasterLevels");
        int[] caps = DiyPokemonLevelCurve.caps(faster);
        for (int i = 0; i < caps.length; i++) module[CAPS_AT + i] = (byte)caps[i];
        for (int i = 0; i < 100; i++) module[STORY_AT + i] = (byte)(faster ? DiyPokemonLevelCurve.scale(i) : i);
        if (!game.patched()) {
            byte[] levels = rom.levelCaps();
            System.arraycopy(levels, 0, module, LEVELS_AT, levels.length);
        }
        for (int i = 0; i < LEAGUE_ZONES.length; i++) {
            int level = 0;
            for (int trainer : game.first() ? FIRST_LEAGUE[i] : new int[] {LEAGUE_TRAINERS[i], CHALLENGE_LEAGUE_TRAINERS[i]})
                level = Math.max(level, strongest(rom, trainer));
            module[LEAGUE_AT + i] = (byte)Math.min(100, level + LEAGUE_MARGIN);
            module[LEAGUE_ZONES_AT + i] = (byte)(game.first() ? FIRST_LEAGUE_ZONES : LEAGUE_ZONES)[i];
        }
        module[PLACE_AT] = LEAGUE_PLACE;
        zones(rom, module);
        if (selected.contains("WonderTrades") || selected.contains("NuzlockeDuplicates")) trades(rom, config, selected);

        byte[] arm9 = rom.arm9();
        ByteBuffer data = DiyPokemonDsBinary.buffer(arm9);
        if (data.getInt(game.freeMemoryAt - ARM9) != game.base)
            throw new IOException("Unexpected free memory in " + game.name);
        data.putInt(game.freeMemoryAt - ARM9, game.base + module.length);
        Map<Integer, byte[]> overlays = new HashMap<>();
        for (String[] hook : hooks) {
            int overlay = Integer.parseInt(hook[1]), address = (int)Long.parseLong(hook[2], 16);
            if (overlay >= 0 && !overlays.containsKey(overlay)) overlays.put(overlay, rom.overlay(overlay));
            byte[] code = overlay < 0 ? arm9 : overlays.get(overlay);
            int at = overlay < 0 ? place(data, address) : address - game.shift - base(game, overlay);
            byte[] before = DiyPokemonDsBinary.hex(hook[3]), after = DiyPokemonDsBinary.hex(hook[4]);
            if (at < 0 || at + after.length > code.length || !Arrays.equals(before, Arrays.copyOfRange(code, at, at + before.length)))
                throw new IOException("Unexpected " + game.name + " code at " + hook[2]);
            System.arraycopy(after, 0, code, at, after.length);
        }
        for (Map.Entry<Integer, byte[]> overlay : overlays.entrySet()) rom.overlay(overlay.getKey(), overlay.getValue());
        // The cap of each room of the League: ldr r3, [pc]; bx r3; address.
        if (!game.patched() && selected.contains("LevelCap") && selected.contains("LeagueRules")) {
            int cap = game.first() ? DiyPokemonLevelCapDs.FIRST_CAP : DiyPokemonLevelCapDs.SEQUELS_CAP;
            data.putInt(place(data, cap), 0x47184B00).putInt(place(data, cap + 4), game.levelCap);
        }
        rom.arm9(append(game, arm9, module));
    }

    private static int base(Game game, int overlay) throws IOException {
        for (int[] entry : game.first() ? FIRST_OVERLAYS : OVERLAYS) if (entry[0] == overlay) return entry[1];
        throw new IOException("Unknown overlay " + overlay);
    }

    // Where the ARM9 has the byte of that address: in the program itself or in one of the parts that it copies when it starts.
    private static int place(ByteBuffer data, int address) throws IOException {
        int source = data.getInt(PARAMS + 8) - ARM9, list = data.getInt(PARAMS) - ARM9, end = data.getInt(PARAMS + 4) - ARM9;
        if (address >= ARM9 && address < ARM9 + source) return address - ARM9;
        for (int entry = list; entry < end; entry += 16) {
            int start = data.getInt(entry), size = data.getInt(entry + 4);
            if (Integer.compareUnsigned(address, start) >= 0 && address - start < size) return source + address - start;
            source += size;
        }
        throw new IOException("Address out of the program: " + Integer.toHexString(address));
    }

    // One more part for the list of those that the ARM9 copies when it starts, with its data just before the list.
    private static byte[] append(Game game, byte[] arm9, byte[] module) throws IOException {
        ByteBuffer data = DiyPokemonDsBinary.buffer(arm9);
        int list = data.getInt(PARAMS) - ARM9, end = data.getInt(PARAMS + 4) - ARM9;
        if (end != arm9.length || end - list != game.autoloads * 16)
            throw new IOException("Unexpected ARM9 layout in " + game.name);
        ByteBuffer longer = DiyPokemonDsBinary.buffer(new byte[arm9.length + module.length + 16]);
        longer.put(arm9, 0, list).put(module).put(arm9, list, end - list);
        longer.putInt(game.base).putInt(module.length).putInt(0).putInt(0);
        longer.putInt(PARAMS, ARM9 + list + module.length);
        longer.putInt(PARAMS + 4, ARM9 + longer.capacity());
        return longer.array();
    }

    private static int strongest(RomHandler rom, int trainer) throws IOException {
        for (Trainer candidate : rom.getTrainers())
            if (candidate.index == trainer) return candidate.pokemon.stream().mapToInt(pokemon -> pokemon.level).max().orElse(0);
        throw new IOException("Missing trainer " + trainer);
    }

    // The Nuzlocke zones: maps with the same place name. First those with wild Pokémon, then the rest while there is room.
    private static void zones(DiyPokemonBoundlessRom rom, byte[] module) throws IOException {
        byte[] maps = rom.readNARC(DiyPokemonBoundlessNpcs.MAPS).files.get(0);
        Set<Integer> wild = new TreeSet<>(), rest = new TreeSet<>();
        for (int map = 0; map + 48 <= maps.length; map += 48) {
            int name = maps[map + 26] & 0xFF;
            if (name >= PLACES) throw new IOException("Unexpected place name " + name);
            ((DiyPokemonPlatinum.word(maps, map + 20) & 0x1FFF) == 0x1FFF ? rest : wild).add(name);
        }
        rest.removeAll(wild);
        Arrays.fill(module, ZONES_AT, ZONES_AT + PLACES, (byte)0xFF);
        int zone = 0;
        for (int name : wild) module[ZONES_AT + name] = (byte)zone++;
        module[WILD_ZONES_AT] = (byte)zone;
        for (int name : rest) if (zone < ZONES) module[ZONES_AT + name] = (byte)zone++;
        if (wild.size() > ZONES) throw new IOException("Too many zones");
    }

    // Two files after the trades of the game: the surprise trade, which diy.c fills, and the tables it chooses from.
    private static void trades(DiyPokemonBoundlessRom rom, ByteBuffer config, Set<String> selected) throws IOException {
        int count = rom.game.trades, most = rom.game.species;
        NARCArchive trades = rom.readNARC(rom.game.tradesPath());
        if (trades.files.size() != count) throw new IOException("Unexpected trades");
        ByteBuffer offer = DiyPokemonDsBinary.buffer(trades.files.get(rom.game.first() ? 0 : 26).clone());
        int first = count * 2; // DiyPokemonBoundlessNpcs adds them there.
        // Number, ability at random, nature, sex, trainer number, no item, any species of any sex and the names.
        int[][] fields = {{0, count}, {1, 1}, {2, 0}, {3, 5}, {12, 0xFF}, {13, 14921}, {19, 0}, {23, 0}, {24, 2}, {25, first},
            {26, first + DiyPokemonPlatinum.TRADE_NAMES.length}};
        for (int[] field : fields) offer.putInt(field[0] * 4, field[1]);
        trades.files.add(offer.array());

        ByteBuffer tables = DiyPokemonDsBinary.buffer(new byte[(most + 1) * 5]);
        int[] family = DiyPokemonPlatinum.families(rom.getPokemon(), most);
        for (int species = 1; species <= most; species++) tables.putShort(species * 2, (short)family[species]);
        int level = (most + 1) * 2, evolves = level + most + 1, tier = evolves + most + 1;
        for (Pokemon species : rom.getPokemon()) {
            if (species == null || species.isLegendary() || species.isUltraBeast() || DiyPokemonWonderTrade3ds.tradeEvolves(species)) continue;
            int minimum = Math.max(1, DiyPokemonWildRules.requiredLevel(species));
            int limit = Math.min(101, DiyPokemonWildRules.evolvesAt(species));
            if (minimum > 100 || minimum >= limit || selected.contains("WonderTrades") && !DiyPokemonDistinct.traded(rom, species, -1)) continue;
            tables.put(level + species.number, (byte)minimum);
            tables.put(evolves + species.number, (byte)limit);
            tables.put(tier + species.number, (byte)DiyPokemonPlatinum.tier(species));
        }
        trades.files.add(tables.array());
        rom.writeNARC(rom.game.tradesPath(), trades);
        config.put(OFFER_AT, (byte)count);
        config.putShort(FIRST_NAME_AT, (short)first);
        config.putShort(NAMES_AT, (short)DiyPokemonPlatinum.TRADE_NAMES.length);
    }

    // Data of an item: u16 price divided by ten, what it does when held, and its uses.
    static void items(DiyPokemonBoundlessRom rom, Set<String> selected) throws IOException {
        boolean candies = selected.contains("MartRareCandies"), league = selected.contains("LeagueRules"), vials = selected.contains("Vials");
        if (!candies && !league && !vials) return;
        NARCArchive items = rom.readNARC(ITEM_DATA);
        if (candies) price(items, 50, 480, 1);
        if (league) {
            price(items, 23, 300, 1);
            price(items, 41, 450, 1);
        }
        if (vials) {
            price(items, DiyPokemonPlatinum.VIAL, 10, 0);
            byte[] vial = items.files.get(DiyPokemonPlatinum.VIAL);
            vial[2] = vial[3] = 0; // Nothing happens when held.
            vial[9] &= 7;          // It is not in any battle pocket.
            vial[11] = 0;
            vial[22] = vial[30] = 0; // The 20 points it restored: now diy.c heals the party.
            NARCArchive battle = rom.readNARC(rom.game.battlePockets());
            battle.files.get(0)[DiyPokemonPlatinum.VIAL] = 0;
            rom.writeNARC(rom.game.battlePockets(), battle);
        }
        rom.writeNARC(ITEM_DATA, items);
    }

    private static void price(NARCArchive items, int item, int expected, int price) throws IOException {
        ByteBuffer data = DiyPokemonDsBinary.buffer(items.files.get(item));
        if (data.getShort(0) != expected) throw new IOException("Unexpected price of item " + item);
        data.putShort(0, (short)price);
    }

    // ---- Mega Evolutions: ZX knows none in this generation. The table of the patch: stone and species.

    private static final int MEGA_TABLE = 0xB1488, FIRST_STONE = 639, LAST_STONE = 730;
    private static final Map<RomHandler, List<MegaEvolution>> MEGAS = new WeakHashMap<>();

    static List<MegaEvolution> megas(RomHandler rom) {
        return is(rom) ? MEGAS.computeIfAbsent(rom, DiyPokemonBoundless::readMegas) : rom.getMegaEvolutions();
    }

    private static List<MegaEvolution> readMegas(RomHandler rom) {
        Map<Integer, Pokemon> species = new HashMap<>();
        for (Pokemon pokemon : rom.getPokemon()) if (pokemon != null) species.put(pokemon.number, pokemon);
        List<MegaEvolution> megas = new ArrayList<>();
        try {
            byte[] arm9 = ((DiyPokemonBoundlessRom)rom).arm9();
            for (int at = MEGA_TABLE; ; at += 4) {
                int stone = DiyPokemonPlatinum.word(arm9, at);
                if (stone < 600 || stone > 900) break;
                Pokemon from = species.get(DiyPokemonPlatinum.word(arm9, at + 2));
                if (stone < FIRST_STONE || stone > LAST_STONE || from == null) continue;
                MegaEvolution mega = new MegaEvolution(from, from, 1, stone);
                megas.add(mega);
                from.megaEvolutionsFrom.add(mega);
            }
        } catch (IOException error) {
            throw new IllegalStateException(error);
        }
        if (megas.size() < 60) throw new IllegalStateException("Unexpected Mega Stones in Boundless Black 2");
        return megas;
    }

    // Its level cap, its HMs without teaching them and the TMs of its HMs are already in the patch.
    static void limit(Set<String> options) {
        options.addAll(OPTIONS);
        options.retainAll(OPTIONS);
    }
}
