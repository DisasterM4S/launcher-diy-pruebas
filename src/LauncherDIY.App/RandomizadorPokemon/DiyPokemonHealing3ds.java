import java.io.IOException;

final class DiyPokemonHealing3ds {
    private static final int PATCH_AT = 0xD7660;
    private static final int RESULT_HOOK = 0x2E894C;
    private static final int RESET_AT = 0x479E00;
    static final int BSS_SIZE = DiyPokemonNuzlocke3ds.ORIGINAL_BSS_SIZE + 0xA90;

    // Assembled from OmegaRubyHealing.s. The routines also lock Poké Balls for the Nuzlocke assistant:
    // Launcher DIY sets the first byte of the credit table at the start of a wild battle whose catch
    // opportunity is spent. HEAL_ON is the word that keeps the medicine restriction. Opponent medicine gives a
    // credit of its level (1-5) that the player can spend on medicine of that level or lower.
    private static final int HEAL_ON = 0x14;
    private static final byte[] ROUTINES = DiyPokemonLevelCap3ds.hex(
        "040000ea0c0000ea310000ea3e0000ea4e0000ea010000000f502de90400a0e10510a0e10d0000eb000050e30f50bde8" +
        "1db6fc0ac80095e5ceb5fcea0f502de90500a0e10410a0e1040000eb000050e30f50bde864e2fc0a021080e016e2fcea" +
        "70402de90140a0e10050a0e1420000eb010070e31500000a0060a0e1bc20d4e5bd30d4e5060052e30620a083012052e2" +
        "0c00004a030052e1fbffff0a021184e0f41091e57fc001e202005ce3f6ffff1a8117a0e1210ba0e1500000eb000050e3" +
        "01604612f0ffffea0600b0e10000a0b37080bde8010018e30a00000a03402de90500a0e1450000eb000050e30400000a" +
        "a0119fe500e0d1e7ff005ee301e08e3200e0c1370340bde80766feea07402de90100a0e1390000eb000050e30900000a" +
        "74119fe5060050e30600002a0020d1e7000052e3012042120020c1170100001a010080e2f6ffffea0740bde8f5a4fcea" +
        "19c0d2e505005ce30600008a03402de90300a0e1040000eb000050e30340bde865ef8e021eff2f013260fdea110050e3" +
        "1500003a7b0f50e30300003a7d0f50e31100009a090d50e30f00000a04402de9160000eb000050e30000e0030480bd08" +
        "e8109fe5001081e0062060e20000a0e301e0d1e40e0080e0012052e2fbffff1aff0050e3ff00a0830480bde8000050e3" +
        "0400000ab8109fe50000d1e5000050e30000a0131eff2f110000e0e31eff2fe1f4111fe5000051e30000a0031eff2f01" +
        "0e402de924108fe22b20a0e3012052e20000a0430400004ab230d1e003eaa0e12e0a50e1f8ffff1a2306a0e10e80bde8" +
        "1110121013101410151016101e10221024102b108610951096109710981099109b109c101a201b201f20202021202620" +
        "2a2036209a209d209e20f8214f22c422c5221930233027302830184029401c40254017501d500000e0ed6a00e0ed6a00" +
        "e0ed6a00e0ed6a00");
    private static final byte[] RESET = DiyPokemonLevelCap3ds.hex(
        "0f002de900300fe120009fe50010a0e3b220a0e3041080e4012052e2fcffff1a03f028e10f00bde8180094e5c7baf9ea" +
        "e0ed6a00");
    private static final int RESET_RETURN = RESET_AT + RESET.length - 8;
    static final int CODE_END = RESET_AT + RESET.length;

    // CRO offset, routine entry offset, expected word, branch opcode.
    private static final int[][] HOOKS = {
        { 0x04DD4,  0, 0xE59500C8, 0xEA000000 },
        { 0x0FF18,  4, 0xE0801002, 0xEA000000 },
        { 0x2FA3C,  8, 0xEB010552, 0xEB000000 },
        { 0x2FD14, 12, 0xEBFF439B, 0xEB000000 },
        { 0x2FB08, 12, 0xEBFF441E, 0xEB000000 },
        { 0x2FB6C, 12, 0xEBFF4405, 0xEB000000 },
        { 0x6C384, 16, 0xEBFF0D47, 0xEB000000 }
    };

    // Pokémon Y (PokemonYHealing.s): the routines go after the level cap bridge in DllBattle.cro, the reset in the
    // unreached code.bin function that also holds the permadeath routines, and the credit table past the BSS end.
    private static final int Y_PATCH_AT = 0xCD3B0;
    private static final int Y_TEXT_LIMIT = 0xCE000;
    private static final int Y_RESULT_HOOK = 0x2C7430;
    private static final int Y_RESET_AT = 0x3C9E0;
    private static final int Y_RESET_ORIGINAL = 0x00551A04;
    static final int Y_ORIGINAL_BSS_SIZE = 0x76858;
    static final int Y_BSS_SIZE = Y_ORIGINAL_BSS_SIZE + 0xA90;
    private static final byte[] Y_ROUTINES = DiyPokemonLevelCap3ds.hex(
        "040000ea0c0000ea310000ea3e0000ea4e0000ea010000000f502de90400a0e10510a0e10d0000eb000050e30f50bde8" +
        "27defc0ac80095e5cfddfcea0f502de90500a0e10410a0e1040000eb000050e30f50bde8c909fd0a021080e07209fdea" +
        "70402de90140a0e10050a0e1420000eb010070e31500000a0060a0e1bc20d4e5bd30d4e5060052e30620a083012052e2" +
        "0c00004a030052e1fbffff0a021184e0f41091e57fc001e202005ce3f6ffff1a8117a0e1210ba0e1500000eb000050e3" +
        "01604612f0ffffea0600b0e10000a0b37080bde8010018e30a00000a03402de90500a0e1450000eb000050e30400000a" +
        "a0119fe500e0d1e7ff005ee301e08e3200e0c1370340bde84878feea07402de90100a0e1390000eb000050e30900000a" +
        "74119fe5060050e30600002a0020d1e7000052e3012042120020c1170100001a010080e2f6ffffea0740bde8accbfcea" +
        "19c0d2e505005ce30600008a03402de90300a0e1040000eb000050e30340bde865ef8e021eff2f013b84fdea110050e3" +
        "1500003a7b0f50e30300003a7d0f50e31100009a090d50e30f00000a04402de9160000eb000050e30000e0030480bd08" +
        "e8109fe5001081e0062060e20000a0e301e0d1e40e0080e0012052e2fbffff1aff0050e3ff00a0830480bde8000050e3" +
        "0400000ab8109fe50000d1e5000050e30000a0131eff2f110000e0e31eff2fe1f4111fe5000051e30000a0031eff2f01" +
        "0e402de924108fe22b20a0e3012052e20000a0430400004ab230d1e003eaa0e12e0a50e1f8ffff1a2306a0e10e80bde8" +
        "1110121013101410151016101e10221024102b108610951096109710981099109b109c101a201b201f20202021202620" +
        "2a2036209a209d209e20f8214f22c422c5221930233027302830184029401c40254017501d500000e0106600e0106600" +
        "e0106600e0106600");
    private static final byte[] Y_RESET = DiyPokemonLevelCap3ds.hex(
        "0f002de900300fe120009fe50010a0e3b220a0e3041080e4012052e2fcffff1a03f028e10f00bde8180094e5882a0aea" +
        "e0106600");
    private static final int[][] Y_HOOKS = {
        { 0x04B28,  0, 0xE59500C8, 0xEA000000 },
        { 0x0F9D8,  4, 0xE0801002, 0xEA000000 },
        { 0x2E7AC,  8, 0xEB00F38B, 0xEB000000 },
        { 0x2E85C, 12, 0xEBFF46D4, 0xEB000000 },
        { 0x2E8A0, 12, 0xEBFF46C3, 0xEB000000 },
        { 0x2EA24, 12, 0xEBFF4662, 0xEB000000 },
        { 0x669E0, 16, 0xEBFF1F0D, 0xEB000000 }
    };

    private DiyPokemonHealing3ds() { }

    static void patch(byte[] code, byte[] battle, byte[] crr, boolean nuzlocke, boolean healing) throws IOException {
        int segment = DiyPokemonLevelCap3ds.word(battle, 0xC8);
        int start = DiyPokemonLevelCap3ds.word(battle, segment);
        int end = PATCH_AT + ROUTINES.length;
        DiyPokemonLevelCap3ds.require(start == 0x180 &&
            start + DiyPokemonLevelCap3ds.word(battle, segment + 4) <= PATCH_AT &&
            end <= 0xD8000, "Unexpected Omega Ruby battle text layout");
        DiyPokemonLevelCap3ds.requireBlank(battle, PATCH_AT, ROUTINES.length);
        DiyPokemonLevelCap3ds.requireBlank(code, RESET_AT, RESET.length);
        for (int[] hook : HOOKS) {
            DiyPokemonLevelCap3ds.require(DiyPokemonLevelCap3ds.word(battle, hook[0]) == hook[2],
                "Unexpected Omega Ruby battle medicine hook");
        }

        int originalResult = DiyPokemonLevelCap3ds.word(code, RESULT_HOOK);
        int resultObserver = DiyPokemonLevelCap3ds.target(0xEA000000, RESULT_HOOK, DiyPokemonNuzlocke3ds.ROUTINE_AT);
        DiyPokemonLevelCap3ds.require(originalResult == (nuzlocke ? resultObserver : 0xE5940018),
            "Unexpected Omega Ruby battle result hook");

        byte[] oldModule = DiyPokemonLevelCap3ds.digest(battle, 0, 0x80);
        System.arraycopy(ROUTINES, 0, battle, PATCH_AT, ROUTINES.length);
        DiyPokemonLevelCap3ds.word(battle, PATCH_AT + HEAL_ON, healing ? 1 : 0);
        for (int[] hook : HOOKS) {
            DiyPokemonLevelCap3ds.word(battle, hook[0],
                DiyPokemonLevelCap3ds.target(hook[3], hook[0], PATCH_AT + hook[1]));
        }
        DiyPokemonLevelCap3ds.word(battle, segment + 4, end - start);
        DiyPokemonLevelCap3ds.rehashCro(battle);
        DiyPokemonLevelCap3ds.replaceCrrEntry(crr, oldModule, DiyPokemonLevelCap3ds.digest(battle, 0, 0x80));

        System.arraycopy(RESET, 0, code, RESET_AT, RESET.length);
        if (nuzlocke) {
            DiyPokemonLevelCap3ds.word(code, RESET_RETURN,
                DiyPokemonLevelCap3ds.target(0xEA000000, RESET_RETURN, DiyPokemonNuzlocke3ds.ROUTINE_AT));
        }
        DiyPokemonLevelCap3ds.word(code, RESULT_HOOK,
            DiyPokemonLevelCap3ds.target(0xEA000000, RESULT_HOOK, RESET_AT));
    }

    // Healing, the Nuzlocke ball lock or both. With the Nuzlocke assistant the reset goes on to the observer
    // (DiyPokemonNuzlocke3ds.patchKalos must have placed it) instead of back to the battle result.
    static void patchKalos(byte[] code, byte[] battle, byte[] crr, boolean nuzlocke, boolean healing) throws IOException {
        int segment = DiyPokemonLevelCap3ds.word(battle, 0xC8);
        int start = DiyPokemonLevelCap3ds.word(battle, segment);
        int end = Y_PATCH_AT + Y_ROUTINES.length;
        DiyPokemonLevelCap3ds.require(start == 0x180 &&
            start + DiyPokemonLevelCap3ds.word(battle, segment + 4) <= Y_PATCH_AT &&
            end <= Y_TEXT_LIMIT, "Unexpected Pokémon Y battle text layout");
        DiyPokemonLevelCap3ds.requireBlank(battle, Y_PATCH_AT, Y_ROUTINES.length);
        for (int[] hook : Y_HOOKS) {
            DiyPokemonLevelCap3ds.require(DiyPokemonLevelCap3ds.word(battle, hook[0]) == hook[2],
                "Unexpected Pokémon Y battle medicine hook");
        }
        DiyPokemonLevelCap3ds.require(DiyPokemonLevelCap3ds.word(code, Y_RESULT_HOOK) == 0xE5940018 &&
            DiyPokemonLevelCap3ds.word(code, Y_RESET_AT) == Y_RESET_ORIGINAL, "Unexpected Pokémon Y battle result hook");

        byte[] oldModule = DiyPokemonLevelCap3ds.digest(battle, 0, 0x80);
        System.arraycopy(Y_ROUTINES, 0, battle, Y_PATCH_AT, Y_ROUTINES.length);
        DiyPokemonLevelCap3ds.word(battle, Y_PATCH_AT + HEAL_ON, healing ? 1 : 0);
        for (int[] hook : Y_HOOKS) {
            DiyPokemonLevelCap3ds.word(battle, hook[0],
                DiyPokemonLevelCap3ds.target(hook[3], hook[0], Y_PATCH_AT + hook[1]));
        }
        DiyPokemonLevelCap3ds.word(battle, segment + 4, end - start);
        DiyPokemonLevelCap3ds.rehashCro(battle);
        DiyPokemonLevelCap3ds.replaceCrrEntry(crr, oldModule, DiyPokemonLevelCap3ds.digest(battle, 0, 0x80));

        System.arraycopy(Y_RESET, 0, code, Y_RESET_AT, Y_RESET.length);
        if (nuzlocke) {
            int resetReturn = Y_RESET_AT + Y_RESET.length - 8;
            DiyPokemonLevelCap3ds.word(code, resetReturn,
                DiyPokemonLevelCap3ds.target(0xEA000000, resetReturn, DiyPokemonNuzlocke3ds.Y_ROUTINE_AT));
        }
        DiyPokemonLevelCap3ds.word(code, Y_RESULT_HOOK,
            DiyPokemonLevelCap3ds.target(0xEA000000, Y_RESULT_HOOK, Y_RESET_AT));
    }
}
