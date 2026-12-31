import java.io.IOException;

final class DiyPokemonFieldHms3ds {
    static final String PARTY_FILE = "DllPokeList.cro";
    static final String STATIC_FILE = "static.crs";
    private static final int STATIC_TEXT = 0x100000;
    private static final int STATIC_TEXT_SIZE = 0x479604;
    private static final int FIELD_CHECK = 0x479F20;
    private static final int VANILLA_KNOWS_MOVE = 0x3D3280;
    private static final int FIELD_MOVE_IMPORT = 0x11FEB0;
    private static final int FIELD_MOVE_RELOCATION = 0x1178B4;
    private static final int PARTY_MENU = 0x109D0;
    private static final int PARTY_GET_MOVE = 0x5F4;

    // r0: Pok?mon, r1: move. For the seven HMs, find the actual item in the save's
    // bag and use the same compatibility check as the TM/HM teaching screen.
    // Other moves use the original learned-move check. The caller handles badges,
    // map restrictions, eggs, and movement.
    private static final int[] FIELD_ROUTINE = {
        0xE28F20B0, 0xE0D230B2, 0xE3530000, 0x0AFD64D3,
        0xE1530001, 0xE0D230B2, 0x1AFFFFF9, 0xE92D4070,
        0xE24DD008, 0xE1A04000, 0xE1A05003, 0xE59F0080,
        0xE5900000, 0xE3500000, 0x0A00001A, 0xE590000C,
        0xE3500000, 0x0A000017, 0xE590001C, 0xE3500000,
        0x0A000014, 0xE5900000, 0xE3500000, 0x0A000011,
        0xE2800FB5, 0xE1A01005, 0xE1A0200D, 0xEBFDC067, // Find bag entry by item ID.
        0xE3500000, 0x0A00000B, 0xE1D010B0, 0xE1510005,
        0x1A000008, 0xE1D000B2, 0xE3500000, 0x0A000005,
        0xE1A00005, 0xEBF8F484, 0xE1A01000, 0xE1A00004, // Convert item to machine index.
        0xEBF8DC81, 0xEA000000, 0xE3A00000, 0xE28DD008, // Test the Pok?mon's machine compatibility.
        0xE8BD8070, 0x005F46FC,
        // Move / item: Cut, Fly, Surf, Strength, Waterfall, Rock Smash, Dive.
        0x01A4000F, 0x01A50013, 0x01A60039, 0x01A70046,
        0x01A8007F, 0x01A900F9, 0x02E10123, 0x00000000,
    };
    static final int CODE_END = FIELD_CHECK + FIELD_ROUTINE.length * Integer.BYTES;

    // The party menu gets a virtual Fly entry, then the four learned moves. Hide
    // learned Fly to avoid a duplicate. This routine is used for display and selection.
    private static final int[] MENU_ROUTINE = {
        0xE92D4070, 0xE1A04000, 0xE3510000, 0x1A000001,
        0xE3A05013, 0xEA000006, 0xE2411001, 0xEBFFBF00,
        0xE1A05000, 0xE3550013, 0x0A000008, 0xE3550000,
        0x0A000006, 0xE1A00004, 0xE1A01005, 0xE59FC014,
        0xE12FFF3C, 0xE3500000, 0x11A00005, 0xE8BD8070,
        0xE3A00000, 0xE8BD8070, 0x00100000 + FIELD_CHECK,
    };
    private static final int[] FIELD_CALLS = {0x2D2C18, 0x2D2C70, 0x2CE7EC};
    private static final int[] MENU_CALLS = {0x6868, 0x7668, 0x952C, 0xFB14, 0xFBD0};
    private static final int[] MENU_LIMITS = {0x68F0, 0x76A0, 0x95D8, 0xFB9C, 0xFC60};
    private static final int MENU_INCREMENT = 0xFC58;

    // Pokemon Y (PokemonYFieldHms.s). The field check goes into unreached code inside the
    // static text, so static.crs needs no change. Rock Smash is TM94 in Kalos; there is no Dive.
    private static final int Y_FIELD_CHECK = 0x3CB00;
    private static final int Y_FIELD_ORIGINAL = 0xE1A01004;
    private static final int Y_VANILLA_KNOWS_MOVE = 0x3A1AB0;
    private static final int Y_FIELD_MOVE_IMPORT = 0x11D5FC;
    private static final int Y_FIELD_MOVE_RELOCATION = 0x1157EC;
    private static final int Y_FIELD_MOVE_TAG = 0x29840;
    private static final int Y_PARTY_MENU = 0x106B0;
    private static final int Y_PARTY_GET_MOVE = 0x604;
    private static final int[] Y_FIELD_ROUTINE = {
        0xE28F20B0, 0xE0D230B2, 0xE3530000, 0x0A0D93E7, 0xE1530001, 0xE0D230B2, 0x1AFFFFF9, 0xE92D4070,
        0xE24DD008, 0xE1A04000, 0xE1A05003, 0xE59F0080, 0xE5900000, 0xE3500000, 0x0A00001A, 0xE590000C,
        0xE3500000, 0x0A000017, 0xE590001C, 0xE3500000, 0x0A000014, 0xE5900000, 0xE3500000, 0x0A000011,
        0xE2800FB5, 0xE1A01005, 0xE1A0200D, 0xEB0DCA8E, 0xE3500000, 0x0A00000B, 0xE1D010B0, 0xE1510005,
        0x1A000008, 0xE1D000B2, 0xE3500000, 0x0A000005, 0xE1A00005, 0xEB098A65, 0xE1A01000, 0xE1A00004,
        0xEB0971E0, 0xEA000000, 0xE3A00000, 0xE28DD008, 0xE8BD8070, 0x005AE748,
        0x01A4000F, 0x01A50013, 0x01A60039, 0x01A70046, 0x01A8007F, 0x026B00F9, 0x00000000,
    };
    private static final int[] Y_MENU_ROUTINE = {
        0xE92D4070, 0xE1A04000, 0xE3510000, 0x1A000001, 0xE3A05013, 0xEA000006, 0xE2411001, 0xEBFFBFCC,
        0xE1A05000, 0xE3550013, 0x0A000008, 0xE3550000, 0x0A000006, 0xE1A00004, 0xE1A01005, 0xE59FC014,
        0xE12FFF3C, 0xE3500000, 0x11A00005, 0xE8BD8070, 0xE3A00000, 0xE8BD8070, 0x00100000 + Y_FIELD_CHECK,
    };
    private static final int[] Y_FIELD_CALLS = {0x2B5B4C, 0x2B5BA4};
    private static final int[] Y_MENU_CALLS = {0x6728, 0x74E0, 0x9350, 0xF828, 0xF8CC};
    private static final int[] Y_MENU_LIMITS = {0x67A4, 0x7518, 0x93F0, 0xF8A4, 0xF950};
    private static final int Y_MENU_INCREMENT = 0xF948;

    private DiyPokemonFieldHms3ds() { }

    // vanillaImport: where the module finds the learned-move check, as Alpha Sapphire has it somewhat earlier.
    static void patch(byte[] code, byte[] field, byte[] party, byte[] crr, boolean sapphire) throws IOException {
        int vanillaImport = sapphire ? DiyPokemonAlphaSapphire.place(VANILLA_KNOWS_MOVE) : VANILLA_KNOWS_MOVE;
        DiyPokemonLevelCap3ds.requireBlank(code, FIELD_CHECK, CODE_END - FIELD_CHECK);
        patch(code, field, party, crr, FIELD_CHECK, FIELD_ROUTINE, FIELD_CALLS, VANILLA_KNOWS_MOVE, vanillaImport,
            FIELD_MOVE_IMPORT, FIELD_MOVE_RELOCATION, (0xB44 - 0x180) << 4, PARTY_MENU, MENU_ROUTINE,
            MENU_CALLS, PARTY_GET_MOVE, MENU_LIMITS, 0x76A0, MENU_INCREMENT);
    }

    static void patchKalos(byte[] code, byte[] field, byte[] party, byte[] crr) throws IOException {
        DiyPokemonLevelCap3ds.require(DiyPokemonLevelCap3ds.word(code, Y_FIELD_CHECK) == Y_FIELD_ORIGINAL,
            "Unexpected Pokemon Y field move code");
        patch(code, field, party, crr, Y_FIELD_CHECK, Y_FIELD_ROUTINE, Y_FIELD_CALLS, Y_VANILLA_KNOWS_MOVE, Y_VANILLA_KNOWS_MOVE,
            Y_FIELD_MOVE_IMPORT, Y_FIELD_MOVE_RELOCATION, Y_FIELD_MOVE_TAG, Y_PARTY_MENU, Y_MENU_ROUTINE,
            Y_MENU_CALLS, Y_PARTY_GET_MOVE, Y_MENU_LIMITS, 0x7518, Y_MENU_INCREMENT);
    }

    private static void patch(byte[] code, byte[] field, byte[] party, byte[] crr, int fieldCheck,
            int[] fieldRoutine, int[] fieldCalls, int vanilla, int vanillaImport, int moveImport, int moveRelocation, int moveTag,
            int partyMenu, int[] menuRoutine, int[] menuCalls, int getMove, int[] menuLimits, int r6Limit,
            int menuIncrement) throws IOException {
        DiyPokemonLevelCap3ds.require(party != null, "Missing party menu module");
        int segment = DiyPokemonLevelCap3ds.word(party, 0xC8);
        int start = DiyPokemonLevelCap3ds.word(party, segment);
        int usedEnd = start + DiyPokemonLevelCap3ds.word(party, segment + 4);
        int menuBytes = menuRoutine.length * Integer.BYTES;
        int codeLimit = DiyPokemonLevelCap3ds.word(party, 0xB0) + DiyPokemonLevelCap3ds.word(party, 0xB4);
        DiyPokemonLevelCap3ds.require(usedEnd <= partyMenu && partyMenu + menuBytes <= codeLimit,
            "Unexpected party menu code layout");
        DiyPokemonLevelCap3ds.requireBlank(party, partyMenu, menuBytes);
        checkCalls(code, fieldCalls, vanilla);
        DiyPokemonLevelCap3ds.require(
            DiyPokemonLevelCap3ds.word(field, moveImport) == vanillaImport << 4 &&
            DiyPokemonLevelCap3ds.word(field, moveImport + 4) == moveRelocation &&
            DiyPokemonLevelCap3ds.word(field, moveRelocation) == moveTag,
            "Unexpected field move import");
        checkCalls(party, menuCalls, getMove);
        for (int site : menuLimits) {
            int original = site == r6Limit ? 0xE3560004 : 0xE3540004;
            DiyPokemonLevelCap3ds.require(DiyPokemonLevelCap3ds.word(party, site) == original,
                "Unexpected field move menu loop");
        }
        DiyPokemonLevelCap3ds.require(DiyPokemonLevelCap3ds.word(party, menuIncrement) == 0xE2840001 &&
            DiyPokemonLevelCap3ds.word(party, menuIncrement + 4) == 0xE20040FF, "Unexpected field move menu buffer");

        byte[] oldField = DiyPokemonLevelCap3ds.digest(field, 0, 0x80);
        // Code segment zero. Keep the module's normal loader relocation for direct field checks.
        DiyPokemonLevelCap3ds.word(field, moveImport, fieldCheck << 4);
        DiyPokemonLevelCap3ds.rehashCro(field);
        DiyPokemonLevelCap3ds.replaceCrrEntry(crr, oldField, DiyPokemonLevelCap3ds.digest(field, 0, 0x80));

        byte[] oldModule = DiyPokemonLevelCap3ds.digest(party, 0, 0x80);
        writeRoutine(code, fieldCheck, fieldRoutine);
        redirectCalls(code, fieldCalls, fieldCheck);
        writeRoutine(party, partyMenu, menuRoutine);
        redirectCalls(party, menuCalls, partyMenu);
        for (int site : menuLimits)
            DiyPokemonLevelCap3ds.word(party, site, DiyPokemonLevelCap3ds.word(party, site) + 1);
        // Keep the original four-entry buffer even when all five candidates qualify.
        DiyPokemonLevelCap3ds.word(party, menuIncrement, 0xE2844001); // add r4, r4, #1
        DiyPokemonLevelCap3ds.word(party, menuIncrement + 4, 0xE3550004); // cmp r5, #4
        DiyPokemonLevelCap3ds.word(party, menuIncrement + 8, 0x13540005); // cmpne r4, #5
        DiyPokemonLevelCap3ds.word(party, segment + 4, partyMenu + menuBytes - start);
        DiyPokemonLevelCap3ds.rehashCro(party);
        DiyPokemonLevelCap3ds.replaceCrrEntry(crr, oldModule, DiyPokemonLevelCap3ds.digest(party, 0, 0x80));
    }

    // DllField reaches the field check through an anonymous import from |static|. The loader
    // rejects import targets past the text segment size that static.crs declares, so the
    // segment must cover the routine placed in the padding after the original code.
    static void extendStaticText(byte[] crs, boolean sapphire) throws IOException {
        int table = DiyPokemonLevelCap3ds.word(crs, 0xC8);
        DiyPokemonLevelCap3ds.require(DiyPokemonLevelCap3ds.word(crs, 0xCC) > 1 &&
            DiyPokemonLevelCap3ds.word(crs, table) == STATIC_TEXT &&
            DiyPokemonLevelCap3ds.word(crs, table + 4) == STATIC_TEXT_SIZE - (sapphire ? DiyPokemonAlphaSapphire.SHORTER : 0) &&
            DiyPokemonLevelCap3ds.word(crs, table + 8) == 0 &&
            STATIC_TEXT + CODE_END <= DiyPokemonLevelCap3ds.word(crs, table + 12),
            "Unexpected static module layout");
        DiyPokemonLevelCap3ds.word(crs, table + 4, CODE_END);
    }

    private static void writeRoutine(byte[] data, int start, int[] words) {
        for (int i = 0; i < words.length; i++)
            DiyPokemonLevelCap3ds.word(data, start + i * Integer.BYTES, words[i]);
    }

    private static void checkCalls(byte[] data, int[] sites, int originalTarget) throws IOException {
        for (int site : sites)
            DiyPokemonLevelCap3ds.require(DiyPokemonLevelCap3ds.word(data, site) ==
                DiyPokemonLevelCap3ds.target(0xEB000000, site, originalTarget), "Unexpected field move call");
    }

    private static void redirectCalls(byte[] data, int[] sites, int target) {
        for (int site : sites)
            DiyPokemonLevelCap3ds.word(data, site, DiyPokemonLevelCap3ds.target(0xEB000000, site, target));
    }
}
