import com.dabomstew.pkrandom.newnds.NARCArchive;
import com.dabomstew.pkrandom.pokemon.Evolution;
import com.dabomstew.pkrandom.pokemon.ItemList;
import com.dabomstew.pkrandom.pokemon.Move;
import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.pokemon.Trainer;
import com.dabomstew.pkrandom.pokemon.TrainerPokemon;
import com.dabomstew.pkrandom.romhandlers.RomHandler;
import thenewpoketext.PokeTextData;
import thenewpoketext.TextToPoke;

import java.io.IOException;
import java.io.RandomAccessFile;
import java.nio.ByteBuffer;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashMap;
import java.util.HashSet;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.Random;
import java.util.Set;

// Pokémon Platinum (USA, revision 0): where the extras of Omega Ruby and Pokémon Y live in this game. The rules that need
// code are Platino/diy.c, compiled into DiyPokemonPlatinumCode; here is its data, the items, the gifts and the texts.
// Diamond and Pearl (USA, revision 5) and HeartGold (USA) share almost everything: Game has what changes.
final class DiyPokemonPlatinum {
    // Options that exist in Platinum only through DiyPokemonPlatinumRom.
    static final Set<String> OPTIONS = Collections.unmodifiableSet(new LinkedHashSet<>(Arrays.asList(
        "GymPowerCurve", "TrainerRandomMoves", "BossTeams", "NoStaticLegendaries", "FasterLevels", "GiftItems", "PoliticalNpcs",
        "HeartScales", "MartRareCandies", "QuickBalls", "ShinyRate", "ForgetHms", "FastEggs", "FieldHms", "FixedBattleStyle",
        "HealingAfterOpponent", "Permadeath", "NuzlockeAssist", "NuzlockeDuplicates", "LeagueRules", "Vials", "WonderTrades",
        "ShowdownExport", "SaveReminder", "RotatingTeam", "GymWheel", "MedalCards")));
    // The ones of Diamond, Pearl and HeartGold that need their module: the rest of Platinum's depend on Launcher DIY reading the game.
    static final Set<String> DIAMOND_OPTIONS = Collections.unmodifiableSet(new LinkedHashSet<>(Arrays.asList(
        "GiftItems", "PoliticalNpcs", "HeartScales", "MartRareCandies", "QuickBalls", "ShinyRate", "ForgetHms", "FastEggs", "FieldHms",
        "FixedBattleStyle", "HealingAfterOpponent", "Permadeath", "NuzlockeAssist", "NuzlockeDuplicates", "LeagueRules", "Vials",
        "WonderTrades")));

    // Aaron, Bertha, Flint, Lucian and Cynthia, first League run. Before the games below, which copy it.
    static final int[] LEAGUE_TRAINERS = {261, 262, 263, 264, 267};

    // Where each game keeps its things.
    static final class Game {
        String code, scripts, texts, itemData;
        int revision, levelCap, bagInitHook, autoload, bagInitEntry, bagInit;
        String[] module;
        String[][] hooks;
        int[][] overlays, tmTexts;       // First address of each overlay with a hook; TM, text file and line that names its move.
        int descriptions, names, articles, plurals, traderScript, traderText, tradeNames, trainerText, mapHeaders, maps;
        Set<Integer> notGifts;           // Menus and sellers, scarves for the Pokémon with a condition and prizes.
        int[] leagueTrainers = LEAGUE_TRAINERS;
        String trainerLines = "poketool/trmsg/trtbl.narc";
        // HeartGold numbers some script commands differently and has another map header.
        boolean johto;
        int setVar = 0x28, bufferItem = 0xD1, mapScript = 4, mapText = 8;
    }

    static final Game PLATINUM = platinum();
    private static final Game DIAMOND = diamond("ADAE", DiyPokemonDiamondCode.CODE, DiyPokemonDiamondCode.HOOKS,
        DiyPokemonDiamondCode.LEVEL_CAP, DiyPokemonDiamondCode.BAG_INIT);
    private static final Game PEARL = diamond("APAE", DiyPokemonPearlCode.CODE, DiyPokemonPearlCode.HOOKS,
        DiyPokemonPearlCode.LEVEL_CAP, DiyPokemonPearlCode.BAG_INIT);
    private static final Game HEARTGOLD = heartGold();
    private static final Game[] GAMES = {PLATINUM, DIAMOND, PEARL, HEARTGOLD};

    private static Game platinum() {
        Game game = new Game();
        game.code = "CPUE";
        game.module = DiyPokemonPlatinumCode.CODE;
        game.hooks = DiyPokemonPlatinumCode.HOOKS;
        game.levelCap = DiyPokemonPlatinumCode.LEVEL_CAP;
        game.bagInitHook = DiyPokemonPlatinumCode.BAG_INIT;
        game.autoload = 0xBA0;
        game.bagInitEntry = 0xE58D0;
        game.bagInit = 0x0207D3D9;
        game.overlays = new int[][] {{5, 0x021D0D80}, {6, 0x0223E140}, {13, 0x0221FC20}, {16, 0x0223B140}, {84, 0x0223B5A0}};
        game.scripts = "fielddata/script/scr_seq.narc";
        game.texts = "msgdata/pl_msg.narc";
        game.itemData = "itemtool/itemdata/pl_item_data.narc";
        game.descriptions = 391;
        game.names = 392;
        game.articles = 393;
        game.plurals = 394;
        game.traderScript = 60;
        game.traderText = 74;
        game.tradeNames = 370;
        game.trainerText = 617;
        game.mapHeaders = 0xE601C;
        game.maps = 593;
        game.notGifts = new HashSet<>(Arrays.asList(92, 93, 135, 148));
        // The ones ZX rewrites for random TMs.
        game.tmTexts = new int[][] {
            {27, 561, 10}, {42, 594, 1}, {48, 61, 1}, {56, 517, 0}, {56, 517, 1}, {63, 143, 51}, {66, 504, 1}, {66, 504, 2}, {67, 98, 0},
            {76, 67, 4}, {77, 488, 2}, {78, 470, 2}, {88, 574, 2}, {92, 500, 1},
        };
        return game;
    }

    private static Game diamond(String code, String[] module, String[][] hooks, int levelCap, int bagInitHook) {
        Game game = new Game();
        game.code = code;
        game.revision = 5;
        game.module = module;
        game.hooks = hooks;
        game.levelCap = levelCap;
        game.bagInitHook = bagInitHook;
        game.autoload = 0xB68;
        game.bagInitEntry = 0xEE73C;
        game.bagInit = 0x0206EBA1;
        game.overlays = new int[][] {{5, 0x021D74E0}, {6, 0x022396A0}, {9, 0x02211E60}, {11, 0x0222D5C0}, {75, 0x021E6BA0}};
        game.scripts = "fielddata/script/scr_seq_release.narc";
        game.texts = "msgdata/msg.narc";
        game.itemData = "itemtool/itemdata/item_data.narc";
        game.descriptions = 343;
        game.names = 344;
        game.articles = 346;
        game.plurals = 347;
        game.traderScript = 58;
        game.traderText = 67;
        game.tradeNames = 326;
        game.trainerText = 558;
        game.mapHeaders = 0xEEDBC;
        game.maps = 559;
        game.notGifts = new HashSet<>(Arrays.asList(89, 90, 130));
        game.tmTexts = new int[][] {
            {42, 538, 1}, {48, 54, 2}, {56, 466, 1}, {56, 466, 2}, {63, 135, 35}, {66, 453, 1}, {67, 92, 0}, {76, 60, 4}, {77, 437, 2},
            {78, 419, 2}, {88, 518, 2}, {92, 449, 1},
        };
        return game;
    }

    private static Game heartGold() {
        Game game = new Game();
        game.code = "IPKE";
        game.johto = true;
        game.module = DiyPokemonHeartGoldCode.CODE;
        game.hooks = DiyPokemonHeartGoldCode.HOOKS;
        game.levelCap = DiyPokemonHeartGoldCode.LEVEL_CAP;
        game.bagInitHook = DiyPokemonHeartGoldCode.BAG_INIT;
        game.autoload = 0xBA0;
        game.bagInitEntry = 0xF6500;
        game.bagInit = 0x020781A1;
        game.overlays = new int[][] {{1, 0x021E5900}, {2, 0x02245B80}, {8, 0x0221BE20}, {12, 0x022378C0}, {15, 0x021F9380}, {23, 0x022598C0}};
        game.scripts = "a/0/1/2";
        game.texts = "a/0/2/7";
        game.itemData = "a/0/1/7";
        game.trainerLines = "a/0/5/7";
        game.descriptions = 221;
        game.names = 222;
        game.articles = 223;
        game.plurals = 224;
        game.traderScript = 864;
        game.traderText = 562;
        game.tradeNames = 200;
        game.trainerText = 728;
        game.mapHeaders = 0xF6BE0;
        game.mapScript = 6;
        game.mapText = 10;
        game.maps = 540;
        game.setVar = 0x29;
        game.bufferItem = 0xC2;
        // Will, Koga, Bruno, Karen and Lance.
        game.leagueTrainers = new int[] {245, 247, 418, 246, 244};
        game.notGifts = new HashSet<>(Arrays.asList(30, 76, 94, 251, 790, 804, 812, 906, 910));
        game.tmTexts = new int[][] {
            {1, 574, 6}, {7, 622, 4}, {23, 606, 5}, {30, 614, 5}, {45, 582, 7}, {51, 558, 4}, {59, 129, 3}, {59, 631, 7}, {89, 567, 5},
            {3, 469, 12}, {19, 492, 3}, {34, 485, 4}, {48, 531, 4}, {50, 53, 3}, {80, 462, 3}, {80, 462, 4}, {84, 514, 3}, {92, 454, 4},
            {5, 380, 12}, {10, 627, 2}, {11, 67, 7}, {12, 386, 2}, {29, 534, 1}, {36, 403, 6}, {37, 370, 2}, {44, 378, 8}, {47, 372, 2},
            {57, 345, 17}, {83, 397, 10}, {85, 452, 6},
        };
        return game;
    }

    static boolean isHeartGold(RomHandler rom) {
        return rom.generationOfPokemon() == 4 && "IPKE".equals(rom.getROMCode());
    }

    // Platinum, Diamond, Pearl or HeartGold; null for any other game.
    static Game game(String source) {
        try (RandomAccessFile file = new RandomAccessFile(source, "r")) {
            byte[] header = new byte[0x20];
            file.readFully(header);
            for (Game game : GAMES)
                if (game.code.equals(new String(header, 0x0C, 4, java.nio.charset.StandardCharsets.US_ASCII)) && header[0x1E] == game.revision)
                    return game;
        } catch (IOException ignored) {
            // Not a game it can read.
        }
        return null;
    }

    static boolean isDiamondOrPearl(RomHandler rom) {
        return rom.generationOfPokemon() == 4 && ("ADAE".equals(rom.getROMCode()) || "APAE".equals(rom.getROMCode()));
    }

    // Gym Leaders in badge order: Roark, Gardenia, Fantina, Maylene, Wake, Byron, Candice, Volkner.
    static final int[] LEADER_IDS = {246, 315, 318, 317, 316, 250, 319, 320};
    static final int LEAGUE_MARGIN = 3;
    // Strongest Pokémon of each leader, then no cap.
    static final int[] CAPS = {14, 22, 26, 32, 37, 41, 44, 50, 100};
    // "Progresión más rápida": Roark's 14 becomes 16, Volkner's 50 becomes 68, the Elite Four's 53-59 become 77-85
    // and Cynthia's 62 becomes 90, as in Omega Ruby.
    static final int[][] CURVE = {
        {1, 1}, {5, 5}, {10, 11}, {14, 16}, {26, 34}, {37, 50}, {44, 61}, {50, 68}, {53, 77}, {59, 85}, {62, 90},
        {70, 97}, {78, 100},
    };

    static final int VIAL = 43; // Berry Juice, which nobody sells or gives in Sinnoh.
    private static final int RARE_CANDY = 50, FULL_RESTORE = 23, MAX_ELIXIR = 41;

    // struct Config of diy.c.
    private static final int OPTIONS_AT = 4, BAG_INIT_AT = 8, CAPS_AT = 12, LEAGUE_AT = 20, ZONES_AT = 28, FAMILY_AT = 156,
        TRADE_LEVEL_AT = 1148, TRADE_EVOLVES_AT = 1644, TRADE_TIER_AT = 2140, TRADE_NAMES_AT = 2636,
        JOHTO_ZONES_AT = 2640, BADGE_CAPS_AT = 2896, COUNT_CAPS_AT = 2928, LEAGUE_CAP_AT = 2945;
    private static final int ZONES = 128, SPECIES = 493;
    private static final String[] FLAGS = {
        "MartRareCandies", "QuickBalls", "ShinyRate", "FastEggs", "FieldHms", "HealingAfterOpponent", "Permadeath",
        "NuzlockeAssist", "NuzlockeDuplicates", "LeagueRules", "Vials", "HeartScales", "StartingRareCandies", "WonderTrades",
    };
    private static final int ARM9 = 0x02000000, ITCM = 0x01FF8000;

    private DiyPokemonPlatinum() { }

    static boolean is(RomHandler rom) {
        return rom.generationOfPokemon() == 4 && "CPUE".equals(rom.getROMCode());
    }

    // ---- Code

    // The module and its hooks, after the level cap and what ZX adds to ITCM.
    static void install(DiyPokemonPlatinumRom rom, Game game, Set<String> selected, int[] caps) throws IOException {
        byte[] module = DiyPokemonDsBinary.hex(String.join("", game.module));
        ByteBuffer config = DiyPokemonDsBinary.buffer(module);
        int flags = 0;
        for (int i = 0; i < FLAGS.length; i++) if (selected.contains(FLAGS[i])) flags |= 1 << i;
        config.putInt(OPTIONS_AT, flags);
        config.putInt(BAG_INIT_AT, game.bagInit);
        for (int i = 0; i < 8; i++) module[CAPS_AT + i] = (byte)caps[i];
        Map<Integer, Trainer> trainers = new HashMap<>();
        for (Trainer trainer : rom.getTrainers()) trainers.put(trainer.index, trainer);
        for (int i = 0; i < 8; i++) {
            int level = 0;
            for (TrainerPokemon pokemon : trainers.get(game.leagueTrainers[Math.min(i, game.leagueTrainers.length - 1)]).pokemon)
                level = Math.max(level, pokemon.level);
            module[LEAGUE_AT + i] = (byte)Math.min(100, level + LEAGUE_MARGIN);
        }
        for (int label = 0; label < ZONES; label++) module[ZONES_AT + label] = (byte)zone(label);
        if (game.johto) {
            boolean faster = selected.contains("FasterLevels");
            for (int label = 0; label < 256; label++) module[JOHTO_ZONES_AT + label] = (byte)johtoZone(label);
            DiyPokemonLevelCapGen4.writeHeartGoldCaps(module, BADGE_CAPS_AT, faster);
            // Quien ya ha ganado a Lance con sus reglas no debe ver bajar el tope al llegar a Kanto.
            if (selected.contains("LeagueRules"))
                for (int i = 17; i < 32; i += 2) module[BADGE_CAPS_AT + i] = (byte)Math.max(module[BADGE_CAPS_AT + i], module[LEAGUE_AT + 4]);
            for (int i = 0; i < JOHTO_COUNT_CAPS.length; i++)
                module[COUNT_CAPS_AT + i] = (byte)(faster ? DiyPokemonLevelCurve.scale(JOHTO_COUNT_CAPS[i]) : JOHTO_COUNT_CAPS[i]);
            module[LEAGUE_CAP_AT] = (byte)(faster ? DiyPokemonLevelCurve.scale(50) : 50);
        }
        int[] family = families(rom.getPokemon(), SPECIES);
        for (int species = 1; species <= SPECIES; species++) config.putShort(FAMILY_AT + species * 2, (short)family[species]);
        if (selected.contains("WonderTrades")) trades(rom, module);
        config.putInt(TRADE_NAMES_AT, TRADE_NAMES.length);

        byte[] arm9 = rom.arm9();
        ByteBuffer data = DiyPokemonDsBinary.buffer(arm9);
        int table = data.getInt(game.autoload) - ARM9, source = data.getInt(game.autoload + 8) - ARM9, size = data.getInt(table + 4);
        int start = DiyPokemonPlatinumCode.BASE - ITCM;
        if (data.getInt(table) != ITCM || size > start) throw new IOException("No room for the Sinnoh rules in ITCM");
        if (data.getInt(game.bagInitEntry) != game.bagInit) throw new IOException("Unexpected bag initializer");
        data.putInt(game.bagInitEntry, game.bagInitHook);
        byte[] payload = new byte[start - size + module.length];
        System.arraycopy(module, 0, payload, start - size, module.length);

        Map<Integer, byte[]> overlays = new HashMap<>();
        for (String[] hook : game.hooks) {
            if (Collections.disjoint(selected, Arrays.asList(hook[0].split(" ")))) continue;
            int overlay = Integer.parseInt(hook[1]), address = (int)Long.parseLong(hook[2], 16);
            if (overlay >= 0 && !overlays.containsKey(overlay)) overlays.put(overlay, rom.overlay(overlay));
            write(overlay < 0 ? arm9 : overlays.get(overlay), address - base(game, overlay), hook[3], hook[4], address);
        }
        for (Map.Entry<Integer, byte[]> overlay : overlays.entrySet()) rom.overlay(overlay.getKey(), overlay.getValue());
        rom.arm9(DiyPokemonLevelCapGen4.extendItcm(arm9, payload, game.autoload, table, source, size));
    }

    private static int base(Game game, int overlay) {
        for (int[] entry : game.overlays) if (entry[0] == overlay) return entry[1];
        return ARM9;
    }

    private static void write(byte[] code, int offset, String expected, String replacement, int address) throws IOException {
        byte[] before = DiyPokemonDsBinary.hex(expected), after = DiyPokemonDsBinary.hex(replacement);
        if (offset < 0 || offset + before.length > code.length ||
            !Arrays.equals(before, Arrays.copyOfRange(code, offset, offset + before.length)))
            throw new IOException("Unexpected Sinnoh code at " + Integer.toHexString(address));
        System.arraycopy(after, 0, code, offset, after.length);
    }

    // Place names that share a Nuzlocke zone have the same number; the rest (menus, unused, Battle Frontier) have none.
    static int zone(int label) {
        switch (label) {
            case 117: return 90;
            case 123: return 91;
            case 124: return 92;
            case 125: return 93;
            case 106: return 94;
            default: return label >= 1 && label <= 89 ? label : 0xFF;
        }
    }

    // Level of the trades with 1 to 16 badges: the one of the leaders already beaten.
    private static final int[] JOHTO_COUNT_CAPS = {13, 17, 19, 25, 31, 34, 35, 41, 50, 53, 54, 54, 55, 56, 59, 60};

    // From New Bark Town to the Cliff Edge Gate. The Safari Zone, its gate and the Pokéwalker have none.
    static int johtoZone(int label) {
        return label < 126 || label > 234 || label == 202 || label == 227 || label == 233 ? 0xFF : label - 126;
    }

    // Every species of an evolution line gets the lowest number of the line, with the evolutions of this variant.
    static int[] families(List<Pokemon> pokemon, int last) {
        int[] family = new int[last + 1];
        for (int i = 0; i <= last; i++) family[i] = i;
        for (Pokemon species : pokemon) {
            if (species == null || species.number > last) continue;
            for (Evolution evolution : species.evolutionsFrom)
                if (evolution.to != null && evolution.to.number <= last) join(family, species.number, evolution.to.number);
        }
        for (int i = 1; i <= last; i++) family[i] = root(family, i);
        return family;
    }

    private static int root(int[] family, int species) {
        while (family[species] != species) species = family[species];
        return species;
    }

    private static void join(int[] family, int one, int other) {
        int a = root(family, one), b = root(family, other);
        family[Math.max(a, b)] = Math.min(a, b);
    }

    // ---- Wonder trades: the girl of Oreburgh City who asked for a Machop; in HeartGold, the boy of Violet City and his Onix.

    // Lowest total of the strongest form of a line for each rarity: uncommon, rare, very rare (AzaharWonderTrades).
    private static final int[] RARITY = {450, 535, 600};

    private static void trades(RomHandler rom, byte[] module) {
        for (Pokemon species : rom.getPokemon()) {
            if (species == null || species.number > SPECIES || species.isLegendary() ||
                DiyPokemonWonderTrade3ds.LEGENDARY.contains(species.number) || DiyPokemonWonderTrade3ds.tradeEvolves(species)) continue;
            int level = Math.max(1, DiyPokemonWildRules.requiredLevel(species));
            int evolves = Math.min(101, DiyPokemonWildRules.evolvesAt(species));
            if (level > 100 || level >= evolves || !DiyPokemonDistinct.traded(rom, species, -1)) continue;
            module[TRADE_LEVEL_AT + species.number] = (byte)level;
            module[TRADE_EVOLVES_AT + species.number] = (byte)evolves;
            module[TRADE_TIER_AT + species.number] = (byte)tier(species);
        }
    }

    static int tier(Pokemon species) {
        int potential = DiyPokemonWonderTrade3ds.potential(species, new HashSet<>()), tier = 0;
        while (tier < RARITY.length && potential >= RARITY[tier]) tier++;
        return tier;
    }

    // Script commands. VAR_RESULT and the local variable the trade uses.
    private static final int RESULT = 0x800C, SLOT = 0x8004;

    static void traderScript(NARCArchive scripts, Game game) throws IOException {
        if (game.johto) {
            violetTrader(scripts, game);
            return;
        }
        byte[] file = scripts.files.get(game.traderScript);
        // The first entry is the trader; its code comes after the entries, three in Platinum and two in Diamond and Pearl.
        int own = DiyPokemonDsBinary.buffer(file).getInt(0) + 4;
        if (game == PLATINUM ? file.length != 232 && file.length != 251 || own != 0x0E : file.length != 212 || own != 0x0A)
            throw new IOException("Unexpected Oreburgh trader script");
        if (file[own] != 0x49)
            throw new IOException("Unexpected Oreburgh trader script");
        Script script = new Script(file);
        script.start();
        script.op(0x49, 1500).op(0x60).op(0x68);
        script.op(0x226).bytes(0).op(0x227, RESULT).op(0x22A);      // Is there a trade left?
        script.op(0x11, RESULT, 0).jump(1, "none");
        script.op(0x2C).bytes(0).op(0x3E, RESULT);                   // Offer it.
        script.op(0x11, RESULT, 0).jump(5, "no");
        script.op(0x34).op(0xBC, 6, 1, 0, 0).op(0xBD).op(0x2A5).op(0x193, RESULT).op(0xA1).op(0xBC, 6, 1, 1, 0).op(0xBD);
        script.op(0x11, RESULT, 0xFF).jump(1, "no");
        script.op(0x29, SLOT, RESULT).op(0x226).bytes(0).op(0x229, SLOT).op(0x22A);
        script.op(0x2C).bytes(1).op(0x31).op(0x34).op(0x61).op(2);
        script.label("no").op(0x2C).bytes(3).op(0x31).op(0x34).op(0x61).op(2);
        script.label("none").op(0x2C).bytes(4).op(0x31).op(0x34).op(0x61).op(2);
        scripts.files.set(game.traderScript, script.finish());
    }

    // The trader is the second of the three entries.
    private static void violetTrader(NARCArchive scripts, Game game) throws IOException {
        byte[] file = scripts.files.get(game.traderScript);
        ByteBuffer data = DiyPokemonDsBinary.buffer(file);
        int own = data.getInt(4) + 8;
        if (own < 14 || own + 16 > file.length || word(file, own) != 0x49 || word(file, own + 4) != 0x60 || word(file, own + 6) != 0x68)
            throw new IOException("Unexpected Violet City trader script");
        Script script = new Script(file);
        script.entry = 4;
        script.start();
        script.op(0x49, 1500).op(0x60).op(0x68);
        script.op(0x1D6).bytes(0).op(0x1D7, RESULT).op(0x1DA);      // Is there a trade left?
        script.op(0x11, RESULT, 0).jump(1, "none");
        script.op(0x2D).bytes(1).op(0x2EA).op(0x2EC, RESULT).op(0x2EB);
        script.op(0x11, RESULT, 0).jump(5, "no");
        script.op(0x35).op(0xAE, 6, 1, 0, 0).op(0xAF).op(0x236).op(0x15F, RESULT).op(0x96).op(0xAE, 6, 1, 1, 0).op(0xAF);
        script.op(0x11, RESULT, 0xFF).jump(1, "no");
        script.op(0x2A, SLOT, RESULT).op(0x1D6).bytes(0).op(0x1D9, SLOT).op(0x1DA);
        script.op(0x2D).bytes(2).op(0x32).op(0x35).op(0x61).op(2);
        script.label("no").op(0x2D).bytes(4).op(0x32).op(0x35).op(0x61).op(2);
        script.label("none").op(0x2D).bytes(5).op(0x32).op(0x35).op(0x61).op(2);
        scripts.files.set(game.traderScript, script.finish());
    }

    // Adds code at the end of a script file and points one of its entries there.
    private static final class Script {
        private final java.io.ByteArrayOutputStream out = new java.io.ByteArrayOutputStream();
        private final Map<String, Integer> labels = new HashMap<>();
        private final Map<Integer, String> jumps = new HashMap<>();
        private int start, entry;

        Script(byte[] file) {
            out.write(file, 0, file.length);
        }

        void start() {
            while (out.size() % 4 != 0) out.write(0);
            start = out.size();
        }

        Script op(int... values) {
            for (int value : values) bytes(value & 0xFF, value >> 8 & 0xFF);
            return this;
        }

        Script bytes(int... values) {
            for (int value : values) out.write(value);
            return this;
        }

        void jump(int condition, String label) {
            op(0x1C).bytes(condition);
            jumps.put(out.size(), label);
            bytes(0, 0, 0, 0);
        }

        Script label(String name) {
            labels.put(name, out.size());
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

    static void traderText(NARCArchive texts, Game game) throws IOException {
        if (game.johto) {
            violetText(texts, game);
            return;
        }
        Text text = new Text(texts, game.traderText);
        if (!text.lines.get(0).contains("MACHOP") && !text.lines.get(0).startsWith("Listen") && !text.lines.get(0).contains("Ponyta"))
            throw new IOException("Unexpected Oreburgh trader text");
        text.lines.set(0, OFFER);
        text.lines.set(1, THANKS);
        text.lines.set(3, DECLINED);
        text.lines.set(4, COME_BACK);
        text.save();
        Text names = new Text(texts, game.tradeNames);
        if (names.lines.size() != 8) throw new IOException("Unexpected trade names");
        names.lines.addAll(Arrays.asList(TRADE_NAMES));
        names.save();
    }

    private static final String OFFER = wrap("¡Hago intercambios sorpresa! Por cada medalla de Gimnasio que consigas, te doy dos.") +
            "\\p" + wrap("¿Me cambias uno de tus Pokémon por un Pokémon sorpresa?"),
        THANKS = wrap("¡Cuídalo mucho! Seguro que trae mucha historia."),
        DECLINED = wrap("Pues qué pena... Si cambias de idea, aquí estaré."),
        COME_BACK = wrap("¡Vuelve cuando consigas otra medalla y haremos dos intercambios sorpresa más!");

    private static void violetText(NARCArchive texts, Game game) throws IOException {
        Text text = new Text(texts, game.traderText);
        // The offer ends with the code that opens the menu.
        int menu = text.lines.size() == 6 ? text.lines.get(1).lastIndexOf("\\v") : -1;
        if (menu < 0) throw new IOException("Unexpected Violet City trader text");
        text.lines.set(1, OFFER + " " + text.lines.get(1).substring(menu));
        text.lines.set(2, THANKS);
        text.lines.set(4, DECLINED);
        text.lines.set(5, COME_BACK);
        text.save();
        Text names = new Text(texts, game.tradeNames);
        if (names.lines.size() != 26) throw new IOException("Unexpected trade names");
        names.lines.addAll(Arrays.asList(TRADE_NAMES));
        names.save();
    }

    // Figures of Spanish history, at most ten characters (the nickname limit of this generation). AzaharTradeNames has
    // the longer names of the 3DS games.
    static final String[] TRADE_NAMES = {
        "Viriato", "Séneca", "Trajano", "Adriano", "Teodosio", "Recaredo", "Pelayo", "Abderramán", "Almanzor", "El Cid",
        "Jimena", "Alfonso X", "Averroes", "Maimónides", "Jaime I", "Isabel I", "Fernando", "Colón", "Cisneros", "Juana I",
        "Carlos V", "Felipe II", "H. Cortés", "Pizarro", "Elcano", "Magallanes", "Orellana", "Balboa", "C. de Vaca", "De Lezo",
        "Cervantes", "Lope", "Quevedo", "Góngora", "Calderón", "Garcilaso", "S. Teresa", "Nebrija", "Velázquez", "Murillo",
        "Zurbarán", "El Greco", "Ribera", "Goya", "Sorolla", "Picasso", "Dalí", "Miró", "Gaudí", "Machado",
        "Lorca", "Unamuno", "Galdós", "Bécquer", "Rosalía", "Larra", "Juan Ramón", "Alberti", "Cernuda", "Ortega",
        "Zambrano", "Cajal", "S. Ochoa", "I. Peral", "La Cierva", "Servet", "Agustina", "M. Pineda", "Daoíz", "Velarde",
        "Espartero", "Prim", "Cánovas", "Sagasta", "Pi Margall", "Castelar", "Campoamor", "V. Kent", "C. Arenal", "P. Bazán",
        "Isabel II", "Carlos III", "Felipe V", "Suárez", "Falla", "Albéniz", "Granados", "Sarasate", "Casals", "Rodrigo",
        "Camarón", "L. Flores", "Buñuel", "Almodóvar",
    };

    // ---- Items

    static ItemList withoutVial(ItemList items) {
        ItemList copy = items.copy();
        copy.banSingles(VIAL);
        return copy;
    }

    // Data of an item: u16 price, then hold effect and parameter, uses and what it restores.
    static void items(DiyPokemonPlatinumRom rom, Game game, Set<String> selected) throws IOException {
        boolean candies = selected.contains("MartRareCandies"), league = selected.contains("LeagueRules"), vials = selected.contains("Vials");
        if (candies || league || vials) {
            NARCArchive items = rom.readNARC(game.itemData);
            if (candies) price(items, RARE_CANDY, 4800, 10);
            if (league) {
                price(items, FULL_RESTORE, 3000, 10);
                price(items, MAX_ELIXIR, 4500, 10);
            }
            if (vials) {
                price(items, VIAL, 100, 0);
                byte[] vial = items.files.get(VIAL);
                vial[2] = vial[3] = 0;                 // Nothing happens when held.
                vial[9] &= 7;                          // It is not in any battle pocket.
                vial[10] = 19;                         // Used from the Bag with a message (diyUseItemInBag).
                vial[11] = 0;
            }
            rom.writeNARC(game.itemData, items);
        }
    }

    private static void price(NARCArchive items, int item, int expected, int price) throws IOException {
        ByteBuffer data = DiyPokemonDsBinary.buffer(items.files.get(item));
        if ((data.getShort(0) & 0xFFFF) != expected) throw new IOException("Unexpected price of item " + item);
        data.putShort(0, (short)price);
    }

    static void vialText(NARCArchive texts, Game game) throws IOException {
        rename(texts, game.names, "Vial");
        rename(texts, game.articles, "Vial");
        rename(texts, game.plurals, "Viales");
        Text description = new Text(texts, game.descriptions);
        description.lines.set(VIAL, "Cura los PS, el estado y los PP de\\ntodo el equipo. Sus 2 cargas vuelven\\nal curarte en un Centro Pokémon.");
        description.save();
    }

    private static void rename(NARCArchive texts, int bank, String name) throws IOException {
        Text text = new Text(texts, bank);
        String line = text.lines.get(VIAL);
        String renamed = line.replaceAll("Berry Juices?|Zumos? de Baya", name);
        if (renamed.equals(line)) throw new IOException("Unexpected item name " + line);
        text.lines.set(VIAL, renamed.replaceFirst("^a \\\\vFF00", "un \\\\vFF00"));
        text.save();
    }

    // ---- Gifts of townspeople and Gym Leaders

    // SetVarFromValue VAR_0x8004, item; SetVarFromValue VAR_0x8005, quantity: how every script hands over an item.
    private static final int GIFT_SIZE = 12;
    private static final int FIRST_TM = 328, TMS = 92;

    static int gifts(DiyPokemonPlatinumRom rom, Game game, NARCArchive scripts, NARCArchive texts, long seed) throws IOException {
        Random random = new Random(seed ^ 0x4749465449544D53L);
        Set<Integer> kept = keptItems();
        ItemList allowed = rom.getAllowedItems(), useful = rom.getNonBadItems();
        List<Integer> single = new ArrayList<>(), stacked = new ArrayList<>(), tms = new ArrayList<>();
        String[] names = rom.getItemNames();
        for (int item = 1; item < names.length; item++)
            if (useful.isAllowed(item) && !useful.isTM(item) && !kept.contains(item)) single.add(item);
        for (int item : rom.getRegularShopItems())
            if (!kept.contains(item) && useful.isAllowed(item) && !useful.isTM(item)) stacked.add(item);
        // Every TM is obtained once at most: the given ones are never the ones on the ground.
        Set<Integer> ground = new HashSet<>(rom.getCurrentFieldTMs());
        for (int tm = 1; tm <= TMS; tm++) if (!ground.contains(tm) && tm != 70) tms.add(tm);
        Collections.shuffle(tms, random);
        Map<Integer, Integer> newTms = new HashMap<>();
        int changed = 0;
        for (int file = 0; file < scripts.files.size(); file++) {
            if (game.notGifts.contains(file)) continue;
            byte[] script = scripts.files.get(file);
            for (int at = 0; at + GIFT_SIZE <= script.length; at++) {
                if (word(script, at) != game.setVar || word(script, at + 2) != 0x8004 || word(script, at + 6) != game.setVar || word(script, at + 8) != 0x8005) continue;
                int item = word(script, at + 4), count = word(script, at + 10);
                if (item == 0 || item >= names.length || count < 1 || count > 99 || kept.contains(item) || !allowed.isAllowed(item)) continue;
                int replacement;
                if (allowed.isTM(item)) {
                    int tm = item - FIRST_TM + 1;
                    if (!newTms.containsKey(tm) && !tms.isEmpty()) newTms.put(tm, tms.remove(tms.size() - 1));
                    replacement = newTms.containsKey(tm) ? newTms.get(tm) + FIRST_TM - 1 : single.get(random.nextInt(single.size()));
                } else {
                    List<Integer> pool = count > 1 && !stacked.isEmpty() ? stacked : single;
                    replacement = pool.get(random.nextInt(pool.size()));
                }
                // The line that hands it over may say its name: BufferItemName, slot, item. The ones after it explain the original.
                for (int name = at - 5; name >= Math.max(0, at - 24); name--) {
                    if (word(script, name) != game.bufferItem || (script[name + 2] & 0xFF) > 7 || word(script, name + 3) != item) continue;
                    script[name + 3] = (byte)replacement;
                    script[name + 4] = (byte)(replacement >> 8);
                }
                script[at + 4] = (byte)replacement;
                script[at + 5] = (byte)(replacement >> 8);
                changed++;
            }
        }
        List<Integer> moves = rom.getTMMoves();
        for (int[] entry : game.tmTexts) {
            Integer tm = newTms.get(entry[0]);
            if (tm == null) continue;
            Text text = new Text(texts, entry[1]);
            String before = moveName(rom, moves.get(entry[0] - 1)), after = moveName(rom, moves.get(tm - 1));
            text.lines.set(entry[2], renameMove(text.lines.get(entry[2]), before, after)
                .replace(String.format("TM%02d", entry[0]), String.format("TM%02d", tm)));
            text.save();
        }
        return changed;
    }

    private static String moveName(RomHandler rom, int number) {
        for (Move move : rom.getMoves()) if (move != null && move.number == number) return move.name;
        throw new IllegalStateException("Missing move " + number);
    }

    // The name may be split between two rows; each page is laid out again.
    static String renameMove(String text, String before, String after) {
        StringBuilder result = new StringBuilder();
        String[] pages = text.split("\\\\p", -1);
        for (int i = 0; i < pages.length; i++) {
            if (i > 0) result.append("\\p");
            String plain = pages[i].replaceAll("\\\\[nl]", " ");
            result.append(plain.contains(before) ? wrap(plain.replace(before, after).trim()) : pages[i]);
        }
        return result.toString();
    }

    private static Set<Integer> keptItems() {
        Set<Integer> kept = new HashSet<>();
        for (int ball = 1; ball <= 16; ball++) kept.add(ball);
        for (int fossil = 99; fossil <= 105; fossil++) kept.add(fossil);
        for (int berry = 149; berry <= 212; berry++) kept.add(berry);
        // Odd Keystone (Spiritomb), the three orbs and Flash.
        kept.addAll(Arrays.asList(111, 112, 135, 136, FIRST_TM + 69));
        return kept;
    }

    static int word(byte[] data, int at) {
        return (data[at] & 0xFF) | (data[at + 1] & 0xFF) << 8;
    }

    // ---- Texts

    // A text file of the game. "\n" starts a row and "\p" a page, both written with the backslash as ZX does.
    static final class Text {
        private final NARCArchive archive;
        private final int bank;
        private final boolean compressed;
        final List<String> lines;

        Text(NARCArchive archive, int bank) {
            this.archive = archive;
            this.bank = bank;
            PokeTextData data = new PokeTextData(archive.files.get(bank));
            data.decrypt();
            lines = data.strlist;
            compressed = data.compressFlag;
        }

        void save() {
            PokeTextData data = new PokeTextData(TextToPoke.MakeFile(lines, compressed));
            data.SetKey(0xD00E);
            data.encrypt();
            archive.files.set(bank, data.get());
        }
    }

    private static final int WIDTH = 36;

    // Two rows per page.
    static String wrap(String phrase) {
        List<String> rows = new ArrayList<>();
        StringBuilder current = new StringBuilder();
        for (String word : phrase.split(" ")) {
            if (current.length() > 0 && current.length() + 1 + word.length() > WIDTH) {
                rows.add(current.toString());
                current.setLength(0);
            }
            if (current.length() > 0) current.append(' ');
            current.append(word);
        }
        rows.add(current.toString());
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < rows.size(); i++) {
            if (i > 0) text.append(i % 2 == 0 ? "\\p" : "\\n");
            text.append(rows.get(i));
        }
        return text.toString();
    }
}
