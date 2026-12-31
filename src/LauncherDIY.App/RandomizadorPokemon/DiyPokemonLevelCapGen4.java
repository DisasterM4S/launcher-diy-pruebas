import com.dabomstew.pkrandom.RandomSource;
import com.dabomstew.pkrandom.exceptions.RandomizerIOException;
import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.romhandlers.Gen4RomHandler;

import java.io.IOException;
import java.io.RandomAccessFile;
import java.nio.ByteBuffer;
import java.util.Arrays;
import java.util.LinkedHashMap;
import java.util.Map;

class DiyPokemonLevelCapGen4 extends Gen4RomHandler {
    private static final int ARM9 = 0x02000000;
    private static final int ITCM = 0x01FF8000;
    private static final String GET_LEVEL_CAP =
        "10B507480068002808D00000000000000000082802D203A1085C10BD642010BD00000000";
    private static final String LEVEL_GATE = "0FB5000000000099814202D30499003104910FBD";
    private static final String EXP_CEILING = "0DB50000000001460DBC051C00BD";
    // Load the profile, then scan mask/level pairs in ascending level order.
    // The League cap applies after Johto until the profile's game-clear bit is set.
    private static final String HEARTGOLD_LOOKUP =
        "10B511480068002813D000F000F80400A07E0EA100F00FF800280BD1607FC00701D1322010BD" +
        "E07F0DA100F004F8002800D1642010BD0A784B780231002A01D01042F8D118007047";
    private static final int LAST_SPECIES = 493, FORME_RECORDS = 2;
    private static final int LEAGUE_CAP = 34;
    private static final byte[] JOHTO_CAPS = {1, 13, 2, 17, 4, 19, 8, 25, 16, 31, 64, 34, 32, 35, (byte)128, 41, 0, 0};
    private static final byte[] KANTO_CAPS = {16, 50, 4, 53, 1, 54, 2, 54, 32, 55, 8, 56, 64, 59, (byte)128, 60, 0, 0};
    private static final int CAPS = 36;
    private static final int CANDY_MENU = 44;
    private static final int CANDY_USE = 64;
    private static final int DAY_CARE = 84;
    private static final int BATTLE = 104;
    private static final int LIMIT_EXP = 124;
    private static final int HEARTGOLD_CAP = 140;

    private final boolean levelCap;
    private final boolean startingCandies;
    private final int levelLookup;

    DiyPokemonLevelCapGen4(boolean levelCap, boolean startingCandies) {
        this(levelCap, startingCandies, 0, false);
    }

    // levelLookup: another function that gives the cap, 0 to write one with the original levels.
    DiyPokemonLevelCapGen4(boolean levelCap, boolean startingCandies, int levelLookup) {
        this(levelCap, startingCandies, levelLookup, false);
    }

    private final boolean faster;

    // The caps follow the levels of the trainers when those are raised.
    private int cap(int level) {
        return faster ? DiyPokemonLevelCurve.scale(level) : level;
    }

    private byte[] caps(byte[] levels, int from, int step) {
        byte[] caps = levels.clone();
        for (int i = from; i < caps.length; i += step) if (caps[i] > 0) caps[i] = (byte) cap(caps[i]);
        return caps;
    }

    DiyPokemonLevelCapGen4(boolean levelCap, boolean startingCandies, int levelLookup, boolean faster) {
        super(RandomSource.instance());
        this.levelCap = levelCap;
        this.startingCandies = startingCandies;
        this.levelLookup = levelLookup;
        this.faster = faster;
    }

    // The randomizer reads the machines of the formes (Deoxys, Rotom...) two records after the place where it writes them.
    @Override
    public void setTMHMCompatibility(Map<Pokemon, boolean[]> compatibility) {
        Map<Pokemon, boolean[]> placed = new LinkedHashMap<>();
        for (Map.Entry<Pokemon, boolean[]> entry : compatibility.entrySet()) {
            Pokemon pokemon = entry.getKey();
            if (pokemon.number > LAST_SPECIES) {
                pokemon = new Pokemon();
                pokemon.number = entry.getKey().number + FORME_RECORDS;
            }
            placed.put(pokemon, entry.getValue());
        }
        super.setTMHMCompatibility(placed);
    }

    static boolean supports(String code, String source) {
        int wanted;
        if ("CPUE".equals(code) || "IPKE".equals(code)) {
            wanted = 0;
        } else if ("ADAE".equals(code) || "APAE".equals(code)) {
            wanted = 5;
        } else {
            return false;
        }
        try (RandomAccessFile file = new RandomAccessFile(source, "r")) {
            file.seek(0x1E);
            return file.read() == wanted;
        } catch (IOException ignored) {
            return false;
        }
    }

    @Override
    protected void savingROM() {
        super.savingROM();
        if (!levelCap && !startingCandies) return;
        String code = getROMCode();
        boolean heartGold = "IPKE".equals(code);
        boolean platinum = "CPUE".equals(code);
        try {
            byte[] arm9 = readARM9();
            int params = heartGold || platinum ? 0xBA0 : 0xB68;
            ByteBuffer data = DiyPokemonDsBinary.buffer(arm9);
            int table = data.getInt(params) - ARM9;
            int tableEnd = data.getInt(params + 4) - ARM9;
            int source = data.getInt(params + 8) - ARM9;
            int expectedSource = heartGold ? 0x111860 : platinum ? 0x101D20 : 0x106FA0;
            int tableLength = heartGold || platinum ? 24 : 36;
            int nativeSize = heartGold ? 0x620 : platinum ? 0x660 : 0x700;
            if (source != expectedSource || table < source + nativeSize ||
                tableEnd != arm9.length || table != tableEnd - tableLength ||
                data.getInt(table) != ITCM || data.getInt(table + 8) != 0) {
                throw new IOException("Unexpected Gen IV ARM9 autoload layout");
            }
            // ZX may already have extended ITCM for its own routines.
            int itcmSize = data.getInt(table + 4);
            if (itcmSize != table - source - 0x60 || (itcmSize & 3) != 0) {
                throw new IOException("Unexpected Gen IV ITCM size");
            }
            int patchStart = ITCM + itcmSize;
            int capSize = levelCap ? (heartGold && levelLookup == 0 ? HEARTGOLD_CAP + 0x74 : 140) : 0;
            byte[] payload = new byte[capSize + (startingCandies ? 24 : 0)];
            if (levelCap) {
                patchLevelCap(arm9, payload, patchStart, heartGold, platinum);
            }
            if (startingCandies) {
                int tableEntry = heartGold ? 0xF6500 : platinum ? 0xE58D0 : 0xEE73C;
                int initializer = heartGold ? 0x020781A1 : platinum ? 0x0207D3D9 : 0x0206EBA1;
                DiyPokemonDsBinary.startingCandies(arm9, payload, capSize, patchStart + capSize,
                    tableEntry, initializer, heartGold ? 0x520 : 0x51C);
            }
            writeARM9(extendItcm(arm9, payload, params, table, source, itcmSize));
        } catch (IOException error) {
            throw new RandomizerIOException(error);
        }
    }

    private void patchLevelCap(byte[] arm9, byte[] payload, int patchStart, boolean heartGold, boolean platinum)
                               throws IOException {
        int battleOverlay = heartGold ? 12 : platinum ? 16 : 11;
        byte[] dayCare = heartGold ? arm9 : readOverlay(5);
        byte[] battle = readOverlay(battleOverlay);

        int lookup;
        if (heartGold && levelLookup == 0) {
            copy(payload, HEARTGOLD_LOOKUP, HEARTGOLD_CAP);
            lookup = patchStart + HEARTGOLD_CAP;
            ByteBuffer lookupCode = DiyPokemonDsBinary.buffer(payload);
            lookupCode.putInt(HEARTGOLD_CAP + 0x0A, DiyPokemonDsBinary.branch(lookup + 0x0A, 0x02028E9C));
            lookupCode.putInt(HEARTGOLD_CAP + 0x48, 0x021D2228);
            payload[HEARTGOLD_CAP + LEAGUE_CAP] = (byte) cap(50);
            System.arraycopy(caps(JOHTO_CAPS, 1, 2), 0, payload, HEARTGOLD_CAP + 0x4C, JOHTO_CAPS.length);
            System.arraycopy(caps(KANTO_CAPS, 1, 2), 0, payload, HEARTGOLD_CAP + 0x60, KANTO_CAPS.length);
        } else if (levelLookup != 0) {
            lookup = levelLookup;
        } else {
            lookup = patchStart;
            byte[] levels = platinum
                ? new byte[]{14, 22, 26, 32, 37, 41, 44, 50}
                : new byte[]{14, 22, 30, 30, 36, 39, 42, 49};
            writeLookup(payload, patchStart, platinum ? 0x021C0794 : 0x021C59C8,
                platinum ? 0x02025E38 : 0x020238F4, platinum ? 0x02025F58 : 0x020239F4, caps(levels, 0, 1));
        }

        // Platinum and HeartGold skip an unconditional branch when the Pokemon can gain EXP.
        writeGate(payload, patchStart, lookup, CANDY_MENU, 0x0C, false);
        writeGate(payload, patchStart, lookup, CANDY_USE, 0x38, false);
        writeGate(payload, patchStart, lookup, DAY_CARE, 0x28, false);
        boolean advanceBelow = heartGold || platinum;
        writeGate(payload, patchStart, lookup, BATTLE, advanceBelow ? 2 : 0xFE, advanceBelow);

        // Pokemon_ShouldLevelUp clamps pending experience before recalculating the level.
        // Reuse that clamp with the badge-dependent ceiling, including large one-battle gains.
        copy(payload, EXP_CEILING, LIMIT_EXP);
        DiyPokemonDsBinary.buffer(payload).putInt(LIMIT_EXP + 2,
            DiyPokemonDsBinary.branch(patchStart + LIMIT_EXP + 2, lookup));

        DiyPokemonDsBinary.hook(arm9, ARM9, heartGold ? 0x0208FEEA : platinum ? 0x0209656E : 0x0208442A,
            "642805D2", CANDY_MENU, patchStart);
        DiyPokemonDsBinary.hook(arm9, ARM9, heartGold ? 0x02090438 : platinum ? 0x02096ABA : 0x02084976,
            "64281BDA", CANDY_USE, patchStart);
        DiyPokemonDsBinary.hook(arm9, ARM9, heartGold ? 0x02070DEA : platinum ? 0x02076B4A : 0x0206911E,
            "6421051C", LIMIT_EXP, patchStart);
        DiyPokemonDsBinary.hook(dayCare, heartGold ? ARM9 : platinum ? 0x021D0D80 : 0x021D74E0,
            heartGold ? 0x0206C010 : platinum ? 0x021E6490 : 0x021EC6B4, "642813D0", DAY_CARE, patchStart);
        DiyPokemonDsBinary.hook(battle, heartGold ? 0x022378C0 : platinum ? 0x0223B140 : 0x0222D5C0,
            heartGold ? 0x02245A2C : platinum ? 0x02249008 : 0x0223A932,
            advanceBelow ? "642800D1" : "64287ED0", BATTLE, patchStart);
        if (!heartGold) {
            writeOverlay(5, dayCare);
        }
        writeOverlay(battleOverlay, battle);
    }

    // Badge and cap pairs of Johto and then Kanto, for the lookup of Platino/diy.c.
    static void writeHeartGoldCaps(byte[] module, int at, boolean faster) {
        byte[][] regions = {JOHTO_CAPS, KANTO_CAPS};
        for (int region = 0; region < 2; region++)
            for (int i = 0; i < 16; i++) {
                int value = regions[region][i];
                module[at + region * 16 + i] = (byte)(i % 2 == 1 && faster ? DiyPokemonLevelCurve.scale(value) : value);
            }
    }

    private static void writeLookup(byte[] payload, int start, int savePointer, int trainerInfo, int badgeCount,
                                    byte[] levels) {
        copy(payload, GET_LEVEL_CAP, 0);
        ByteBuffer data = DiyPokemonDsBinary.buffer(payload);
        data.putInt(0x0A, DiyPokemonDsBinary.branch(start + 0x0A, trainerInfo));
        data.putInt(0x0E, DiyPokemonDsBinary.branch(start + 0x0E, badgeCount));
        data.putInt(CAPS - Integer.BYTES, savePointer);
        System.arraycopy(levels, 0, payload, CAPS, levels.length);
    }

    private static void writeGate(byte[] payload, int start, int lookup, int offset, int advance, boolean advanceBelow) {
        copy(payload, LEVEL_GATE, offset);
        ByteBuffer data = DiyPokemonDsBinary.buffer(payload);
        data.putInt(offset + 2, DiyPokemonDsBinary.branch(start + offset + 2, lookup));
        if (advanceBelow) {
            data.putShort(offset + 10, (short)0xD202); // bhs: keep the original capped return path.
        }
        data.putShort(offset + 14, (short)(0x3100 | advance));
    }

    private static void copy(byte[] destination, String src, int at) {
        byte[] bytes = DiyPokemonDsBinary.hex(src);
        System.arraycopy(bytes, 0, destination, at, bytes.length);
    }

    static byte[] extendItcm(byte[] arm9, byte[] payload, int params, int table, int source, int itcmSize) {
        int insert = source + itcmSize;
        byte[] result = Arrays.copyOf(arm9, arm9.length + payload.length);
        System.arraycopy(arm9, insert, result, insert + payload.length, arm9.length - insert);
        System.arraycopy(payload, 0, result, insert, payload.length);
        ByteBuffer expanded = DiyPokemonDsBinary.buffer(result);
        expanded.putInt(params, ARM9 + table + payload.length);
        expanded.putInt(params + 4, ARM9 + result.length);
        expanded.putInt(table + payload.length + 4, itcmSize + payload.length);
        return result;
    }
}
