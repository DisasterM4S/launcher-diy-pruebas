import com.dabomstew.pkrandom.RandomSource;
import com.dabomstew.pkrandom.exceptions.RandomizerIOException;
import com.dabomstew.pkrandom.romhandlers.Gen5RomHandler;

import java.io.IOException;
import java.nio.ByteBuffer;
import java.util.Arrays;

class DiyPokemonLevelCapDs extends Gen5RomHandler {
    private static final int ARM9_BASE = 0x02004000;
    private static final int MODULE_PARAMS = 0xFB0;
    // ZX reserves 0x1F0 bytes immediately after the original ITCM program.
    private static final int ZX_ITCM_SIZE = 0x1590;
    private static final int ITCM_END = 0x01FF8000 + ZX_ITCM_SIZE;
    private static final int CAP_LOOKUP_OFFSET = 0x68;
    private static final int CAP_ROUTINE = ITCM_END + CAP_LOOKUP_OFFSET;
    private static final int BW_ITCM_SIZE = 0x94C;
    private static final int BW_ITCM_END = 0x01FF8000 + BW_ITCM_SIZE;
    private static final int ANNOUNCE_OFFSET = 0xAC;
    private static final int CAP_WITH_DIFFICULTY = 0xE4;
    private static final String LEVEL_HOOKS =
        "0FB500F031F80299814202D20499023104910FBD" + // Stop surplus battle experience.
        "0FB500F027F80099814202D304990C3104910FBD" + // Check whether Rare Candy can be selected.
        "0FB500F01DF80099814202D304995C3104910FBD"; // Check again when applying Rare Candy.

    // Gives the native Day Care routine an EXP ceiling. If the Pokemon is already at or
    // above the cap, return its current EXP so it cannot gain or lose any on withdrawal.
    private static final String DAY_CARE_LIMIT =
        "B0B504460D4600000000074630469E2100220A4B00F010F8B84206D3" +
        "304608210022064B00F008F8B0BD204629463A46034B00F001F8B0BD184700BF0000000000000000";

    // Black and White have the same native badge accessors and no difficulty selector.
    private static final String BW_CAP_LOOKUP =
        "10B507480068002808D013F097FB13F049FC082802D203A1085C10BD642010BD00000000";
    private static final byte[] BW_GYM_LEVELS = {14, 20, 23, 27, 31, 35, 39, 43};

    // Read the active save, return 100 when no gym remains, and index the table as difficulty * 8 + badges.
    // The four BL instructions call the native save and Key System accessors in both US ROMs.
    private static final String CAP_LOOKUP =
        "70B50C4D2D68002D11D0284613F0DAF813F08CF908280AD2" +
        "0446284616F008FF16F048FFC000001903A1085C70BD642070BD00BF00000000";
    // Maximum party levels from trainer data, adjusted by the corresponding gym zone headers.
    // Table order follows the native Key System enum: Easy, Normal, Challenge.
    private static final byte[] GYM_LEVELS = {
        12, 17, 22, 28, 30, 36, 44, 47,
        13, 18, 24, 30, 33, 39, 48, 51,
        14, 19, 26, 32, 36, 42, 52, 55
    };

    private final boolean levelCap;
    private static final int NEW_GAME_OVERLAY = 279;
    private final boolean startingCandies;

    private final boolean faster;

    // Where the program asks for the cap in Black 2 and White 2, which DiyPokemonBoundless changes for the League; and in Black and White.
    static final int SEQUELS_CAP = ITCM_END + CAP_WITH_DIFFICULTY, FIRST_CAP = BW_ITCM_END + CAP_LOOKUP_OFFSET;

    byte[] levelCaps() {
        return caps("IRBO".equals(getROMCode()) || "IRAO".equals(getROMCode()) ? BW_GYM_LEVELS : GYM_LEVELS);
    }

    // The caps follow the levels of the trainers when those are raised.
    private byte[] caps(byte[] levels) {
        byte[] caps = levels.clone();
        if (faster) for (int i = 0; i < caps.length; i++) caps[i] = (byte) DiyPokemonLevelCurve.scale(caps[i]);
        return caps;
    }

    DiyPokemonLevelCapDs(boolean levelCap, boolean startingCandies) {
        this(levelCap, startingCandies, false);
    }

    DiyPokemonLevelCapDs(boolean levelCap, boolean startingCandies, boolean faster) {
        super(RandomSource.instance());
        this.levelCap = levelCap;
        this.startingCandies = startingCandies;
        this.faster = faster;
    }

    static boolean supports(String code) {
        return "IRBO".equals(code) || "IRAO".equals(code) || "IREO".equals(code) || "IRDO".equals(code);
    }

    @Override
    protected void savingROM() {
        super.savingROM();
        String code = getROMCode();
        try {
            if (!levelCap && !startingCandies) return;
            if (DiyPokemonBoundless.is(this)) {
                if (!startingCandies) return;
                byte[] newGame = readOverlay(NEW_GAME_OVERLAY);
                writeARM9(DiyPokemonBoundless.startingCandies(readARM9(), newGame));
                writeOverlay(NEW_GAME_OVERLAY, newGame);
            } else if (!levelCap) {
                boolean sequels = "IREO".equals(code) || "IRDO".equals(code);
                boolean white = "IRAO".equals(code) || "IRDO".equals(code);
                writePatchedArm9(readARM9(), new byte[0], white, sequels);
            } else if ("IRBO".equals(code) || "IRAO".equals(code)) {
                patchBlackWhite("IRAO".equals(code));
            } else {
                patchSequels("IRDO".equals(code));
            }
        } catch (IOException e) {
            throw new RandomizerIOException(e);
        }
    }

    private void patchSequels(boolean white) throws IOException {
        int delta = white ? 0x40 : 0;
        int daycareDelta = white ? 0x38 : 0;
        byte[] arm9 = readARM9();
        byte[] battle = readOverlay(167);
        byte[] party = readOverlay(165);
        byte[] daycare = readOverlay(36);
        byte[] avenue = readOverlay(59);

        byte[] capLookup = DiyPokemonDsBinary.hex(CAP_LOOKUP);
        int table = CAP_WITH_DIFFICULTY + capLookup.length;
        byte[] limitDayCare = DiyPokemonDsBinary.hex(DAY_CARE_LIMIT);
        int dayCareEntry = table + GYM_LEVELS.length;
        byte[] payload = Arrays.copyOf(DiyPokemonDsBinary.hex(LEVEL_HOOKS), dayCareEntry + limitDayCare.length);
        System.arraycopy(capLookup, 0, payload, CAP_WITH_DIFFICULTY, capLookup.length);
        System.arraycopy(caps(GYM_LEVELS), 0, payload, table, GYM_LEVELS.length);

        ByteBuffer data = DiyPokemonDsBinary.buffer(payload);
        data.putShort(0x68, (short)0xE03C); // b to the difficulty-aware lookup.
        data.putInt(table - Integer.BYTES, 0x02140F60 + delta);
        writeDayCare(payload, limitDayCare, ITCM_END, dayCareEntry,
            white ? 0x0201CD25 : 0x0201CCF9, white ? 0x0201D5E1 : 0x0201D5B5);
        int avenueCheck = 0xC0;
        int avenueLimit = 0xD4;
        writeLevelGate(payload, ITCM_END, ANNOUNCE_OFFSET, 0x7A);
        writeLevelGate(payload, ITCM_END, avenueCheck, 0x58);
        data.putShort(avenueLimit, (short)0xB50F);
        data.putInt(avenueLimit + 2, DiyPokemonDsBinary.branch(ITCM_END + avenueLimit + 2, CAP_ROUTINE));
        data.putShort(avenueLimit + 6, (short)0x4285); // cmp r5, r0
        data.putShort(avenueLimit + 8, (short)0xD900); // bls return
        data.putShort(avenueLimit + 10, (short)0x4605); // mov r5, r0
        data.putShort(avenueLimit + 12, (short)0xBD0F);
        DiyPokemonDsBinary.hook(battle, 0x021998C0 + delta, 0x021BC1C4 + delta, "642A00D3", 0, ITCM_END);
        DiyPokemonDsBinary.hook(battle, 0x021998C0 + delta, 0x021A8E9C + delta, "64283CDA", ANNOUNCE_OFFSET, ITCM_END);
        DiyPokemonDsBinary.hook(party, 0x02199A00 + delta, 0x021A252A + delta, "642805D2", 0x14, ITCM_END);
        DiyPokemonDsBinary.hook(party, 0x02199A00 + delta, 0x021A2A7C + delta, "64282DDA", 0x28, ITCM_END);
        DiyPokemonDsBinary.hook(daycare, 0x0217F600 + delta, 0x021BD672 + daycareDelta, white ? "5FF699FF" : "5FF69FFF", dayCareEntry, ITCM_END);
        DiyPokemonDsBinary.hook(avenue, 0x021E58C0 + delta, 0x021E636E + delta, "64282BD2", avenueCheck, ITCM_END);
        DiyPokemonDsBinary.hook(avenue, 0x021E58C0 + delta, 0x021E637E + delta, "642D00D96425", avenueLimit, ITCM_END);

        writePatchedArm9(arm9, payload, white, true);
        writeOverlay(167, battle);
        writeOverlay(165, party);
        writeOverlay(36, daycare);
        writeOverlay(59, avenue);
    }

    private void patchBlackWhite(boolean white) throws IOException {
        int delta = white ? 0x20 : 0;
        int dayCareDelta = white ? 0x18 : 0;
        byte[] arm9 = readARM9();
        byte[] battle = readOverlay(93);
        byte[] party = readOverlay(91);
        byte[] dayCare = readOverlay(21);
        byte[] lookup = DiyPokemonDsBinary.hex(BW_CAP_LOOKUP);
        byte[] dayCareLimit = DiyPokemonDsBinary.hex(DAY_CARE_LIMIT);
        int dayCareEntry = 0xC0;
        byte[] payload = Arrays.copyOf(DiyPokemonDsBinary.hex(LEVEL_HOOKS), dayCareEntry + dayCareLimit.length);

        DiyPokemonDsBinary.buffer(lookup).putInt(lookup.length - Integer.BYTES, 0x02146168 + delta);
        System.arraycopy(lookup, 0, payload, CAP_LOOKUP_OFFSET, lookup.length);
        System.arraycopy(caps(BW_GYM_LEVELS), 0, payload, CAP_LOOKUP_OFFSET + lookup.length, BW_GYM_LEVELS.length);
        writeLevelGate(payload, BW_ITCM_END, ANNOUNCE_OFFSET, 0x7C);
        writeDayCare(payload, dayCareLimit, BW_ITCM_END, dayCareEntry,
            white ? 0x02017E39 : 0x02017E1D, white ? 0x020185A1 : 0x02018585);

        DiyPokemonDsBinary.hook(battle, 0x021B6100 + delta, 0x021D69C4 + delta, "642A00D3", 0, BW_ITCM_END);
        DiyPokemonDsBinary.hook(battle, 0x021B6100 + delta, 0x021C5384 + delta, "64283DDA", ANNOUNCE_OFFSET, BW_ITCM_END);
        DiyPokemonDsBinary.hook(party, 0x021B6240 + delta, 0x021BDEBA + delta, "642805D2", 0x14, BW_ITCM_END);
        DiyPokemonDsBinary.hook(party, 0x021B6240 + delta, 0x021BE408 + delta, "64282DDA", 0x28, BW_ITCM_END);
        DiyPokemonDsBinary.hook(dayCare, 0x02187F00 + delta, 0x021C355A + dayCareDelta,
            white ? "55F615F8" : "55F613F8", dayCareEntry, BW_ITCM_END);

        writePatchedArm9(arm9, payload, white, false);
        writeOverlay(93, battle);
        writeOverlay(91, party);
        writeOverlay(21, dayCare);
    }

    private void writePatchedArm9(byte[] arm9, byte[] payload, boolean white, boolean sequels) throws IOException {
        int delta = white ? (sequels ? 0x40 : 0x20) : 0;
        if (startingCandies) {
            int entry = sequels ? (white ? 0x8B2C0 : 0x8B294) : (white ? 0x99B74 : 0x99B5C);
            int initializer = sequels ? 0x02007FD9 : 0x02007CB9;
            int offset = payload.length;
            payload = Arrays.copyOf(payload, offset + 24);
            DiyPokemonDsBinary.startingCandies(arm9, payload, offset,
                (sequels ? ITCM_END : BW_ITCM_END) + offset, entry, initializer, 0x7D8);
            if (sequels) {
                byte[] newGame = readOverlay(NEW_GAME_OVERLAY);
                DiyPokemonDsBinary.startingCandiesInSequels(newGame, white, ITCM_END + offset);
                writeOverlay(NEW_GAME_OVERLAY, newGame);
            }
        }
        int table = (sequels ? 0x0209EDB0 : 0x020AA8AC) + delta;
        int source = (sequels ? 0x0209D740 : 0x020A9E80) + delta;
        writeARM9(extendItcm(arm9, payload, table, source, sequels ? ZX_ITCM_SIZE : BW_ITCM_SIZE));
    }

    private static void writeDayCare(byte[] payload, byte[] routine, int itcmEnd, int entry,
                                     int getPartyParameter, int levelExperience) {
        ByteBuffer data = DiyPokemonDsBinary.buffer(routine);
        data.putInt(6, DiyPokemonDsBinary.branch(itcmEnd + entry + 6, itcmEnd + CAP_LOOKUP_OFFSET));
        data.putInt(routine.length - 8, getPartyParameter);
        data.putInt(routine.length - 4, levelExperience);
        System.arraycopy(routine, 0, payload, entry, routine.length);
    }

    private static void writeLevelGate(byte[] payload, int itcmEnd, int offset, int skipWhenCapped) {
        System.arraycopy(payload, 0x14, payload, offset, 0x14);
        ByteBuffer data = DiyPokemonDsBinary.buffer(payload);
        data.putInt(offset + 2, DiyPokemonDsBinary.branch(itcmEnd + offset + 2, itcmEnd + CAP_LOOKUP_OFFSET));
        data.putShort(offset + 14, (short)(0x3100 | skipWhenCapped));
    }

    private static byte[] extendItcm(byte[] arm9, byte[] payload, int expectedList, int expectedSource,
                                     int currentItcmSize) throws IOException {
        ByteBuffer original = DiyPokemonDsBinary.buffer(arm9);
        int list = checkedAddress(original.getInt(MODULE_PARAMS), expectedList, "autoload table");
        int listEnd = checkedAddress(original.getInt(MODULE_PARAMS + 4), expectedList + 0x40, "autoload table end");
        int source = checkedAddress(original.getInt(MODULE_PARAMS + 8), expectedSource, "autoload data");
        if (listEnd != arm9.length || original.getInt(list) != 0x01FF8000 ||
                original.getInt(list + 4) != currentItcmSize || original.getInt(list + 8) != 0x01FF8000 ||
                original.getInt(list + 12) != 0) {
            throw new IOException("Unexpected ARM9 ITCM layout");
        }

        int insert = source + currentItcmSize;
        byte[] newArm9 = new byte[arm9.length + payload.length];
        System.arraycopy(arm9, 0, newArm9, 0, insert);
        System.arraycopy(payload, 0, newArm9, insert, payload.length);
        System.arraycopy(arm9, insert, newArm9, insert + payload.length, arm9.length - insert);
        ByteBuffer output = DiyPokemonDsBinary.buffer(newArm9);
        output.putInt(MODULE_PARAMS, ARM9_BASE + list + payload.length);
        output.putInt(MODULE_PARAMS + 4, ARM9_BASE + listEnd + payload.length);
        output.putInt(list + payload.length + 4, currentItcmSize + payload.length);
        return newArm9;
    }

    private static int checkedAddress(int actual, int expected, String label) throws IOException {
        if (actual != expected) {
            throw new IOException(String.format("Unexpected %s: %08X, expected %08X", label, actual, expected));
        }
        return actual - ARM9_BASE;
    }
}
