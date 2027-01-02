import com.dabomstew.pkrandom.ctr.GARCArchive;
import com.dabomstew.pkrandom.pokemon.Evolution;
import com.dabomstew.pkrandom.pokemon.IngameTrade;
import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.romhandlers.Gen6RomHandler;
import com.dabomstew.pkrandom.romhandlers.RomHandler;

import java.io.File;
import java.io.IOException;
import java.lang.reflect.Method;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.List;

import pptxt.N3DSTxtHandler;

// Pokémon Omega Ruby (USA, Rev. 2). The Rustboro trader (the kid in the house east of the Gym)
// accepts any Pokémon. Launcher DIY writes the offered species and level into the trade table
// in memory and reopens the trade after each Gym Badge, using the species pool written here.
final class DiyPokemonWonderTrade3ds {
    private static final int TABLE = 0x486AE4;
    private static final byte[] TABLE_PREFIX = DiyPokemonLevelCap3ds.hex("810b7a0097000a00000047006b000a00");
    private static final int REQUESTED_SPECIES = 0x20;
    private static final int REQUESTED_GENDER = 0x22;
    private static final int TRADER_TEXT = 551;
    // An empty trade nickname, which Launcher DIY fills in when the Pokémon arrives.
    private static final String NICKNAME = "";
    // Legendary and mythical species up to Generation VI.
    static final java.util.Set<Integer> LEGENDARY = new java.util.HashSet<>(java.util.Arrays.asList(
        144, 145, 146, 150, 151, 243, 244, 245, 249, 250, 251, 377, 378, 379, 380, 381, 382, 383, 384, 385, 386,
        480, 481, 482, 483, 484, 485, 486, 487, 488, 489, 490, 491, 492, 493, 494,
        638, 639, 640, 641, 642, 643, 644, 645, 646, 647, 648, 649, 716, 717, 718, 719, 720, 721));

    private DiyPokemonWonderTrade3ds() { }

    static String poolPath(String destination) {
        File rom = new File(destination);
        String name = rom.getName();
        int dot = name.lastIndexOf('.');
        return new File(rom.getParentFile(), (dot > 0 ? name.substring(0, dot) : name) + " - Prodigiosos.txt").getPath();
    }

    // Runs before the handler saves its tables and texts.
    static void prepare(Gen6RomHandler rom) throws IOException {
        List<IngameTrade> trades = rom.getIngameTrades();
        trades.get(0).nickname = NICKNAME;
        rom.setIngameTrades(trades);
        try {
            Method get = Gen6RomHandler.class.getDeclaredMethod("getStrings", boolean.class, int.class);
            Method set = Gen6RomHandler.class.getDeclaredMethod("setStrings", boolean.class, int.class, List.class);
            get.setAccessible(true);
            set.setAccessible(true);
            @SuppressWarnings("unchecked")
            List<String> lines = (List<String>) get.invoke(rom, true, TRADER_TEXT);
            DiyPokemonLevelCap3ds.require(lines.size() > 9 && lines.get(5).contains("[VAR PKNAME(0002)]"),
                "Unexpected Omega Ruby trader text");
            lines.set(5, "I do surprise trades! Every Gym\\nBadge you earn gets you two.\\c\\n" +
                "Want to trade me one of your Pokémon\\nfor a surprise Pokémon of mine?");
            lines.set(9, "Come back after your next Gym Badge\\nfor two more surprise trades!");
            set.invoke(rom, true, TRADER_TEXT, lines);
        } catch (ReflectiveOperationException error) {
            throw new IOException("Omega Ruby trader text is unavailable", error);
        }
    }

    // Spanish story text and trade nicknames. The handler only rewrites the English files.
    static final String SPANISH_STORY = "a/0/8/5";
    static final String SPANISH_STRINGS = "a/0/7/7";
    private static final int TRADE_NAMES = 132;
    private static final int FIRST_TRADE_NAME = 18;
    private static final int ORAS = 1;

    static void patchSpanish(GARCArchive story, GARCArchive strings) throws IOException {
        List<String> lines = N3DSTxtHandler.readTexts(story.getFile(TRADER_TEXT), true, ORAS);
        DiyPokemonLevelCap3ds.require(lines.size() > 9 && lines.get(5).contains("[VAR PKNAME(0002)]"),
            "Unexpected Omega Ruby Spanish trader text");
        lines.set(5, "¡Hago intercambios sorpresa! Por cada medalla\\nde gimnasio que consigas, te doy dos.\\c\\n" +
            "¿Quieres cambiarme uno de tus Pokémon\\npor un Pokémon sorpresa?");
        lines.set(9, "¡Vuelve cuando consigas otra medalla de gimnasio\\ny haremos dos intercambios sorpresa más!");
        story.setFile(TRADER_TEXT, N3DSTxtHandler.saveEntry(story.getFile(TRADER_TEXT), lines, ORAS));

        List<String> names = N3DSTxtHandler.readTexts(strings.getFile(TRADE_NAMES), true, ORAS);
        DiyPokemonLevelCap3ds.require(names.size() > FIRST_TRADE_NAME, "Unexpected Omega Ruby Spanish trade names");
        names.set(FIRST_TRADE_NAME, NICKNAME);
        strings.setFile(TRADE_NAMES, N3DSTxtHandler.saveEntry(strings.getFile(TRADE_NAMES), names, ORAS));
    }

    static void patchCode(byte[] code) throws IOException {
        for (int i = 0; i < TABLE_PREFIX.length; i++)
            DiyPokemonLevelCap3ds.require(code[TABLE - TABLE_PREFIX.length + i] == TABLE_PREFIX[i],
                "Unexpected Omega Ruby trade table");
        code[TABLE + REQUESTED_SPECIES] = 0;
        code[TABLE + REQUESTED_SPECIES + 1] = 0;
        code[TABLE + REQUESTED_GENDER] = 3;
        code[TABLE + REQUESTED_GENDER + 1] = 0;
    }

    // Pokémon Y (USA). The Hiker of the house in the northwest of Santalune City (Farfetch'd for Bunnelby, trade 2) accepts any
    // Pokémon. Its script (zone 60) asks whether the trade is done with event flag 426. The game answers by itself, counting
    // two trades per Gym Badge (PokemonYWonderTrade.c), so nothing depends on Launcher DIY following the run: when it does,
    // it writes its own offer in the table; otherwise the game picks the species.
    private static final int Y_TRADE = 2;
    // Launcher DIY replaces it too (AzaharShowdownSession.UnnamedTrade); without it, the Pokémon would have no name at all.
    private static final String Y_NICKNAME = "Sorpresa";
    private static final int Y_TABLE = 0x4450C0;
    private static final int Y_ENTRY = 0x24;
    private static final byte[] Y_TABLE_PREFIX = DiyPokemonLevelCap3ds.hex("ba0a02015e000100bc0a150069000100");
    private static final int Y_TRADER_TEXT = 414;
    static final String Y_SPANISH_STORY = "a/0/8/6";
    static final String Y_SPANISH_STRINGS = "a/0/7/8";
    private static final int Y_TRADE_NAMES = 113;
    private static final int XY = 0;

    static void prepareKalos(Gen6RomHandler rom) throws IOException {
        List<IngameTrade> trades = rom.getIngameTrades();
        trades.get(Y_TRADE).nickname = Y_NICKNAME;
        rom.setIngameTrades(trades);
        try {
            Method get = Gen6RomHandler.class.getDeclaredMethod("getStrings", boolean.class, int.class);
            Method set = Gen6RomHandler.class.getDeclaredMethod("setStrings", boolean.class, int.class, List.class);
            get.setAccessible(true);
            set.setAccessible(true);
            @SuppressWarnings("unchecked")
            List<String> lines = (List<String>) get.invoke(rom, true, Y_TRADER_TEXT);
            DiyPokemonLevelCap3ds.require(lines.size() > 6 && lines.get(0).contains("[VAR PKNAME(0002)]"),
                "Unexpected Pokemon Y trader text");
            lines.set(0, "I do surprise trades! Every Gym\\nBadge you earn gets you two.\\c\\n" +
                "Want to trade me one of your Pokémon\\nfor a surprise Pokémon of mine?");
            lines.set(5, "Come back after your next Gym Badge\\nfor two more surprise trades!");
            set.invoke(rom, true, Y_TRADER_TEXT, lines);
        } catch (ReflectiveOperationException error) {
            throw new IOException("Pokemon Y trader text is unavailable", error);
        }
    }

    // Runs after the political lines, which may rewrite townspeople texts of the same file.
    static void patchSpanishKalos(GARCArchive story, GARCArchive strings) throws IOException {
        List<String> lines = N3DSTxtHandler.readTexts(story.getFile(Y_TRADER_TEXT), true, XY);
        DiyPokemonLevelCap3ds.require(lines.size() > 6, "Unexpected Pokemon Y Spanish trader text");
        lines.set(0, "¡Hago intercambios sorpresa! Por cada medalla\\nde gimnasio que consigas, te doy dos.\\c\\n" +
            "¿Quieres cambiarme uno de tus Pokémon\\npor un Pokémon sorpresa?");
        lines.set(5, "¡Vuelve cuando consigas otra medalla de gimnasio\\ny haremos dos intercambios sorpresa más!");
        // The political lines may have taken the refusal line: the trade dialogue keeps its own.
        lines.set(4, "Pues qué pena... Si en algún momento te apetece,\\nme lo dices, ¿vale?");
        story.setFile(Y_TRADER_TEXT, N3DSTxtHandler.saveEntry(story.getFile(Y_TRADER_TEXT), lines, XY));

        List<String> names = N3DSTxtHandler.readTexts(strings.getFile(Y_TRADE_NAMES), true, XY);
        DiyPokemonLevelCap3ds.require(names.size() > Y_TRADE, "Unexpected Pokemon Y Spanish trade names");
        names.set(Y_TRADE, Y_NICKNAME);
        strings.setFile(Y_TRADE_NAMES, N3DSTxtHandler.saveEntry(strings.getFile(Y_TRADE_NAMES), names, XY));
    }

    private static final int Y_COUNTER_AT = 0x25E108, Y_COUNTER_LIMIT = 0x25EE88;
    private static final int Y_COUNTER_ORIGINAL = 0xED2D0B02;
    private static final byte[] Y_COUNTER = DiyPokemonLevelCap3ds.hex(
        "04e02de594e09fe50e0051e104e09de40200001a10402de9830000eb1080bde8000051e31088f7ea70209fe5020051e1" +
        "9324d005012082029324c005000051e3411402ea0010a0e3060000ea0110a0e3040000ea0210a0e3020000ea0310a0e3" +
        "000000ea0410a0e3020050e30200000a090050e310208fe201f192e70100a0e110402de9650000eb1080bde808043b00" +
        "98033b0060fd3a0060033b0040043b00aa01000010b5084b0121c25c074bc05c0023002803d15b009a42404110bd0400" +
        "0c401b194008f4e793040000dc02ffff454b02001b68f0b5002b12d0db69002b0fd01b68002b0cd0404841491d5c1f20" +
        "0978084018281cd8072049092840884217d1002a02d13b4b1888f0bd012a02d1394b1878f9e7022a04d1354b18781f23" +
        "1840f2e7354b1888032aeed0431e9841ebe733492c00585c0126002100280cd130481858304b43430800461eb041091a" +
        "012a07d12d4b585cd7e707003740c9194008ebe7022a05d1180a07236b43c0180f23d5e75b26490871431d0e1b04d80d" +
        "234b01355b1823494019884201d922494018b42189008842f5d80726c108595c06403141c907eed5002c01d0013ceae7" +
        "1a490130002aa8d00b88002b01d11800a3e79c05a40d84420cd10120042a9cd0b5229b0a920098181b2b00d995e7443a" +
        "981892e70231e7e7909e5e00db350100cc505400c0505400c4505400d050540024340000b0290100b179379e48e33500" +
        "50e33500d602000029fdffffbce4350000c09fe51cff2fe1d9e1350000c09fe51cff2fe1ade135000000000000000000");
    // Hooked instruction, its original word and the entry of the routine that replaces it.
    private static final int[][] Y_COUNTER_HOOKS = {
        {0x40170, 0xE3510000, 0x00}, {0x2E3250, 0xE3510000, 0x28},
        {0x2B0404, 0xE3500009, 0x44}, {0x2B0394, 0xE3500009, 0x4C}, {0x2AFD5C, 0xE3500009, 0x54},
        {0x2B035C, 0xE3500009, 0x5C}, {0x2B043C, 0xE3500009, 0x64},
    };
    private static final int POOL_SIZE = 91;

    // caps: strongest Pokémon of each Gym Leader, the level of the trades after each badge.
    static void patchCodeKalos(byte[] code, RomHandler rom, java.util.Map<Pokemon, int[]> stones, int[] caps)
            throws IOException {
        // The trade table starts two entries earlier; Trades randomization rewrites the entries themselves.
        int start = Y_TABLE - Y_TRADE * Y_ENTRY;
        for (int i = 0; i < Y_TABLE_PREFIX.length; i++)
            DiyPokemonLevelCap3ds.require(code[start - Y_TABLE_PREFIX.length + i] == Y_TABLE_PREFIX[i],
                "Unexpected Pokemon Y trade table");
        code[Y_TABLE + REQUESTED_SPECIES] = 0;
        code[Y_TABLE + REQUESTED_SPECIES + 1] = 0;
        code[Y_TABLE + REQUESTED_GENDER] = 3;
        code[Y_TABLE + REQUESTED_GENDER + 1] = 0;
        // Random IVs, and the nature that tells the game that the offer is its own.
        for (int iv = 5; iv <= 10; iv++) code[Y_TABLE + iv] = 0x20;
        code[Y_TABLE + 0xC] = (byte) 0xFF;

        DiyPokemonLevelCap3ds.require(DiyPokemonLevelCap3ds.word(code, Y_COUNTER_AT) == Y_COUNTER_ORIGINAL,
            "Unexpected Pokemon Y code for the surprise trades");
        System.arraycopy(Y_COUNTER, 0, code, Y_COUNTER_AT, Y_COUNTER.length);
        int at = Y_COUNTER_AT + Y_COUNTER.length;
        for (int i = 0; i < 8; i++) code[at++] = (byte) caps[i];
        for (int i = at; i < at + 4 * POOL_SIZE; i++) code[i] = 0;
        // One species of each line: the game does not look at what it has already given.
        for (int pair = 0; pair < 4; pair++) {
            java.util.Map<Pokemon, Pokemon> chosen = new java.util.LinkedHashMap<>();
            for (Pokemon species : rom.getPokemon()) {
                int level = tradeLevel(species);
                if (level < 0 || level > caps[pair * 2] || caps[pair * 2 + 1] >= DiyPokemonWildRules.evolvesAt(species) ||
                    !DiyPokemonDistinct.traded(rom, species, pair)) continue;
                chosen.putIfAbsent(DiyPokemonDistinct.line(species), species);
            }
            DiyPokemonLevelCap3ds.require(!chosen.isEmpty(), "No species for the surprise trades");
            for (Pokemon species : chosen.values())
                code[at + pair * POOL_SIZE + (species.number - 1) / 8] |= (byte) (1 << (species.number - 1) % 8);
        }
        at += 4 * POOL_SIZE;
        for (java.util.Map.Entry<Pokemon, int[]> entry : stones.entrySet()) {
            int stone = entry.getValue()[DiyPokemonMegaStones.MALE], index = stone < 684 ? stone - 656 : stone - 724;
            if (entry.getKey().number > 721 || tradeLevel(entry.getKey()) < 0 || index < 0 || index > 63 || index < 28 != stone < 684)
                continue;
            if (at + 4 > Y_COUNTER_LIMIT) break; // Without room for more, that species comes without its stone.
            half(code, at, entry.getKey().number | index << 10);
            at += 2;
        }
        half(code, at, 0);
        for (int[] hook : Y_COUNTER_HOOKS) {
            DiyPokemonLevelCap3ds.require(DiyPokemonLevelCap3ds.word(code, hook[0]) == hook[1],
                "Unexpected Pokemon Y surprise trade code");
            DiyPokemonLevelCap3ds.word(code, hook[0],
                DiyPokemonLevelCap3ds.target(0xEA000000, hook[0], Y_COUNTER_AT + hook[2]));
        }
    }

    private static void half(byte[] code, int at, int value) {
        code[at] = (byte) value;
        code[at + 1] = (byte) (value >> 8);
    }

    // Lowest level a species of the surprise trades can have, or -1 when it never comes out of one.
    static int tradeLevel(Pokemon species) {
        if (species == null || species.number < 1 || species.number > 721 || tradeEvolves(species) ||
            LEGENDARY.contains(species.number) || species.isLegendary()) return -1;
        return DiyPokemonWildRules.requiredLevel(species);
    }

    // One line per species: national number and the lowest level it can have by evolving.
    // Species that evolve by trading are left out, so the received Pokémon never evolves on arrival.
    static void writePool(RomHandler rom, String destination) throws IOException {
        StringBuilder pool = new StringBuilder();
        for (Pokemon species : rom.getPokemon()) {
            int level = tradeLevel(species);
            if (level < 0 || !DiyPokemonDistinct.traded(rom, species, -1)) continue;
            // Third column: level at which it would already have evolved (101 when it never does by level).
            int evolves = Math.min(101, DiyPokemonWildRules.evolvesAt(species));
            // Fourth column: base stat total of the strongest form the line reaches (its trade rarity).
            if (level <= 100 && level < evolves)
                pool.append(species.number).append(' ').append(level).append(' ').append(evolves).append(' ')
                    .append(potential(species, new java.util.HashSet<>())).append('\n');
        }
        Files.write(new File(poolPath(destination)).toPath(), pool.toString().getBytes(StandardCharsets.US_ASCII));
    }

    static int potential(Pokemon species, java.util.Set<Pokemon> seen) {
        if (!seen.add(species)) return 0;
        int best = species.hp + species.attack + species.defense + species.spatk + species.spdef + species.speed;
        for (Evolution evolution : species.evolutionsFrom) best = Math.max(best, potential(evolution.to, seen));
        return best;
    }

    static boolean tradeEvolves(Pokemon species) {
        for (Evolution evolution : species.evolutionsFrom)
            if (evolution.type.name().startsWith("TRADE")) return true;
        return false;
    }
}
