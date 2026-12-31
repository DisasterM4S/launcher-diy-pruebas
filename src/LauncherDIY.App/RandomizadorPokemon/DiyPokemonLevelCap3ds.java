import com.dabomstew.pkrandom.ctr.NCCH;

import java.io.IOException;
import java.io.RandomAccessFile;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.List;

final class DiyPokemonLevelCap3ds {
    static final String CRR = ".crr/static.crr";
    static final String DAY_CARE_FILE = "DllField.cro";
    private static final int ARM_BASE = 0x100000;
    private static final int EXHEADER = 0x200;
    private static final int COMPARE_LEVEL = 0;
    private static final int COMPARE_CANDY = 0x18;
    private static final int CLAMP_CANDY = 0x28;
    private static final int ARM_NOP = 0xE320F000;
    private static final int DAY_CARE_WRAPPER_SIZE = 16;
    private static final int DAY_CARE_BRIDGE_SIZE = 32;

    // ARM wrappers compare a current level in r0 or r9, or clamp r5 against the
    // old level in r0. The comparison wrappers restore registers but return NZCV.
    private static final String WRAPPERS =
        "0F502DE9100000EB00C0A0E10F00BDE80C0050E10090BDE8" +
        "0F502DE90A0000EB000059E10F90BDE8" +
        "0F502DE9060000EB00109DE5000051E10150A0210100002A000055E10050A0810F90BDE8";
    // Gen VI: follow the live save manager to the save buffer, then count badge bits.
    private static final String BADGE_LOOKUP =
        "44009FE5000090E5000050E31C009015000050E300009015000050E36400A0031EFF2F01" +
        "24109FE50110D0E70000A0E3012001E2020080E0A110B0E1FBFFFF1A0C208FE20000D2E71EFF2FE1" +
        "0000000000000000";
    // Gen VII: follow GameManager -> save holder -> save buffer. Scan EventWork
    // completion flags until the first unfinished trial or grand trial.
    private static final String TRIAL_LOOKUP =
        "54309FE5003093E5000053E324309315000053E304309315000053E36400A0031EFF2F01" +
        "34109FE5013083E030208FE2B000D2E1FF0C50E30300D2251EFF2F210010D3E70200D2E5" +
        "000011E104208212F6FFFF1A0300D2E51EFF2FE10000000000000000";
    private static final String BATTLE_BRIDGE = "00502DE904C09FE53CFF2FE10090BDE800000000";
    // Gen VI: Pokémon from another Trainer obey up to ten levels for each badge and a few more, which can be below the cap.
    // Right after the battle bridge, in the room before the healing routines: r4 is that level, or the cap when it is
    // higher (lsl r4, r0, #1; blx to the badge lookup; cmp r4, r0; movlo r4, r0; back to the check).
    private static final String OBEDIENCE = "8040A0E10CC09FE53CFF2FE1000054E10040A0310000000000000000";
    private static final int OBEDIENCE_LEVEL = 0xE1A04080; // lsl r4, r0, #1
    private static final byte[] KALOS_LEVELS = {12, 25, 32, 34, 37, 42, 48, 59, 100, 0, 0, 0};
    private static final byte[] HOENN_LEVELS = {14, 16, 21, 28, 30, 35, 45, 46, 100, 0, 0, 0};
    // Event flag IDs from the games' trial-completion scripts, followed by the
    // original level of the Totem Pokemon or the highest-level Kahuna Pokemon.
    private static final byte[] SUN_MOON_LEVELS = trials(
        0x83, 12, 0x8B, 15, 0x84, 20, 0x86, 22, 0x85, 24, 0x8C, 27,
        0x87, 29, 0x88, 33, 0x8D, 39, 0x8E, 48, 0x89, 45
    );
    private static final byte[] ULTRA_LEVELS = trials(
        0x83, 12, 0x8B, 16, 0x84, 20, 0x86, 22, 0x85, 24, 0x8C, 28,
        0x87, 33, 0x88, 35, 0x8D, 44, 0x89, 49, 0x9D, 55, 0x8E, 54
    );

    private static final String XY_BATTLE = "9c07a3342dfba4adfc3569271d65fe9fad88f1e271d5ba650179377e60d0a5a1";
    private static final String SM_BATTLE = "d1bbea341a2525e424ea7a1263f84af0a2695997e877284d59dda1d36f50cd8b";
    private static final String ULTRA_BATTLE = "334ab92012b8dd9179ba27e0faeeb6d1fd21113e13812ec065e68309dae8396c";

    private final String codeHash;
    private final String battleHash;
    private final String fieldHash;
    private final boolean alola;
    private final int codeEnd;
    private int cave; // Where the routines go: after the original code, unless the variant is for SS Link.
    private int originalEnd; // Size of the original code, where the edition differs from the layout being patched.
    private final int battleHook;
    private final int awardHook;
    private final int candyMenu;
    private final int candyUse;
    private final int candyClamp;
    private final int savePointer;
    private final int progressOffset;
    private final int dayCareHook;
    private final int dayCareExperienceLimit;
    private final int dayCareResume;
    private byte[] levels;

    // SS Link (cooperative play) writes its own code in the zeros that Pokémon Y leaves between the end of its text and
    // the end of the page, and finds the functions of the game by their instructions. In its variants nothing goes there,
    // the text keeps its size and addLevels (0x29D744), which SS Link calls to raise the bosses, is not touched. The
    // routines go over the end of the NEX client (the PSS over the Internet, whose servers closed in 2024), from
    // LINK_CAVE to LINK_CAVE_END, after the field moves. Only its update calls that code, and it is no longer called.
    static final int LINK_CAVE = 0x3CC00;
    static final int LINK_SHINY_AT = 0x3D000;
    private static final int LINK_CAVE_END = 0x3D014;
    private static final int NEX_UPDATE_CALL = 0x14740;

    void useSsLink() {
        cave = LINK_CAVE;
    }

    private boolean ssLink() {
        return cave != codeEnd;
    }

    void prepareSsLink(byte[] code) throws IOException {
        require(ssLink() && codeEnd == 0x43BEDC && word(code, NEX_UPDATE_CALL) == 0xE8BD4070 &&
                word(code, NEX_UPDATE_CALL + 4) == target(0xEA000000, NEX_UPDATE_CALL + 4, 0x3C0DC) &&
                word(code, LINK_CAVE_END) == 0xE1A02000,
            "Unexpected Pokemon Y online client");
        word(code, NEX_UPDATE_CALL, 0xE8BD8070); // pop {r4-r6, pc} instead of going on to the client.
        Arrays.fill(code, LINK_CAVE, LINK_CAVE_END, (byte) 0);
    }

    // Caps by badges for a variant whose levels were raised ("Progresión más rápida"); same length as before.
    void useLevels(int[] caps) {
        byte[] copy = levels.clone();
        for (int i = 0; i < caps.length && i < copy.length; i++) copy[i] = (byte) caps[i];
        levels = copy;
    }

    // Alola: the level after each flag, along the same curve as everything else.
    void raiseTrials() {
        byte[] copy = levels.clone();
        for (int i = 3; i < copy.length; i += 4) if (copy[i] < 100) copy[i] = (byte) DiyPokemonLevelCurve.scale(copy[i]);
        levels = copy;
    }

    private DiyPokemonLevelCap3ds(String codeHash, String battleHash, String fieldHash, int codeEnd, int battleHook,
                                  int awardHook, int candyMenu, int candyUse, int candyClamp, int savePointer,
                                  int progressOffset, byte[] levels, int dayCareHook, int dayCareExperienceLimit,
                                  int dayCareResume) {
        this.codeHash = codeHash;
        this.battleHash = battleHash;
        this.fieldHash = fieldHash;
        this.alola = fieldHash == null;
        this.codeEnd = codeEnd;
        this.cave = codeEnd;
        this.originalEnd = codeEnd;
        this.battleHook = battleHook;
        this.awardHook = awardHook;
        this.candyMenu = candyMenu;
        this.candyUse = candyUse;
        this.candyClamp = candyClamp;
        this.savePointer = savePointer;
        this.progressOffset = progressOffset;
        this.levels = levels;
        this.dayCareHook = dayCareHook;
        this.dayCareExperienceLimit = dayCareExperienceLimit;
        this.dayCareResume = dayCareResume;
    }

    private static DiyPokemonLevelCap3ds profile(String title) {
        if (title == null) return null;
        switch (title) {
            case "0004000000055D00":
                return kalos("0f6d3e1d66cbcd55d46fa453db4b6aa489e03c3537c6b24026f2a53af142797a",
                    "ed043eb6c5d4057d64ceefda99b59b0978412b982427551f6c99bf6084be6489");
            case "0004000000055E00":
                return kalos("62554ac3d494f6a333d92b156ad239017114ecf95367a97db57e251456692fe7",
                    "f4d77dd5fe18888a51513e13864f84af0fda2d0a3420334cd0e886bc9f080bd3");
            case "000400000011C400":
                return hoenn("d587c98ac5c4dedacf9be4baf2d6b7d10169e6a63f8bc35b132002cc27bc1a37",
                    "330170f6b71d9df5cad1245a30b95f9c0a9804811057960aab3ea62bfb638375",
                    "23248ab0d170c2cc2b20d2bd4e7a70aeb4f57485b69b7b3d1b542958546c1455", 0);
            case "000400000011C500":
                return hoenn("b7f9ce60361f3709ed0ce879658afe10a712f7db060640fa72bba826301b7c16",
                    "0c6e2889079c1db64977784585f6549764f0faf686f59fc7692bdbc259f62bf7",
                    "9ef39f553dfba33056f12f23051b8da1f667a5ba80c6f8f2af7a76db004bd925", DiyPokemonAlphaSapphire.SHORTER);
            case "0004000000164800":
                return sunMoon("cb563ba56ecaeed2a92f91037224ab459c9e1eda5ecfd5ca6cf3605175b597e3");
            case "0004000000175E00":
                return sunMoon("fbe0ce6da21542542f49645fff78ba1b7e5e7cc172ce4daceeb5c26ab54adba1");
            case "00040000001B5000":
                return ultra("b5388f7500d91be01499a99ca007c98212068608ed7c83c43952e1d5148e9e09", 0x4B99F0);
            case "00040000001B5100":
                return ultra("0aa12056d403a7d747d9c299e1dfbd3c0d5e4ce147675bc8300a8d61e999919b", 0x4B99F8);
            default:
                return null;
        }
    }

    private static DiyPokemonLevelCap3ds kalos(String code, String field) {
        return new DiyPokemonLevelCap3ds(code, XY_BATTLE, field, 0x43BEDC, 0x726B8, 0,
            0x33ECCC, 0x33DFB8, 0x29D758, 0x005E9E90, 0x3424, KALOS_LEVELS, 0x8479C, 0x3CA0, 0x847E4);
    }

    private static DiyPokemonLevelCap3ds hoenn(String code, String battle, String field, int shorter) {
        // Alpha Sapphire is patched in Omega Ruby's layout: only the size of its original code changes.
        DiyPokemonLevelCap3ds p = new DiyPokemonLevelCap3ds(code, battle, field, 0x479604, 0x7884C, 0,
            0x36DCDC, 0x36CF00, 0x2B541C, 0x0062F7C4, 0x342C, HOENN_LEVELS, // Live badge byte, not the file offset.
            0x8B900, 0x4630, 0x8B948);
        p.originalEnd -= shorter;
        return p;
    }

    private static DiyPokemonLevelCap3ds sunMoon(String code) {
        return new DiyPokemonLevelCap3ds(code, SM_BATTLE, null, 0x4957A0, 0x8FCB8, 0x154CC,
            0, 0, 0x21D8F4, 0x0067206C, 0x1590 + 0x7D4, SUN_MOON_LEVELS, 0, 0, 0);
    }

    private static DiyPokemonLevelCap3ds ultra(String code, int codeEnd) {
        return new DiyPokemonLevelCap3ds(code, ULTRA_BATTLE, null, codeEnd, 0x91F1C, 0x15AD4,
            0, 0, 0x225ACC, 0x006A3984, 0x15D8 + 0x7D4, ULTRA_LEVELS, 0, 0, 0);
    }

    private static byte[] trials(int... flagAndLevel) {
        ByteBuffer table = ByteBuffer.allocate(flagAndLevel.length * 2 + 4).order(ByteOrder.LITTLE_ENDIAN);
        for (int pair = 0; pair < flagAndLevel.length; pair += 2) {
            int flag = flagAndLevel[pair];
            table.putShort((short)(flag >>> 3));
            table.put((byte)(1 << (flag & 7)));
            table.put((byte)flagAndLevel[pair + 1]);
        }
        table.putShort((short)0xFF00).put((byte)0).put((byte)100);
        return table.array();
    }

    static DiyPokemonLevelCap3ds inspect(String source, String title) throws IOException {
        DiyPokemonLevelCap3ds p = profile(title);
        if (p == null) return null;
        NCCH rom = new NCCH(source, "", title);
        try {
            byte[] header = readHeader(rom.getBaseRom(), NCCH.getCXIOffsetInFile(source));
            byte[] code = rom.getCode();
            byte[] battle = rom.getFile(p.battleFile());
            byte[] crr = rom.getFile(CRR);
            if (!Arrays.equals(digest(code, 0, code.length), hex(p.codeHash)) ||
                !Arrays.equals(digest(battle, 0, battle.length), hex(p.battleHash)) ||
                !p.matchesHeader(header) || findCrrEntry(crr, digest(battle, 0, 0x80)) < 0) {
                return null;
            }
            if (p.hasDayCare()) {
                byte[] field = rom.getFile(DAY_CARE_FILE);
                if (!Arrays.equals(digest(field, 0, field.length), hex(p.fieldHash)) ||
                    findCrrEntry(crr, digest(field, 0, 0x80)) < 0) {
                    return null;
                }
            }
            return p;
        } finally {
            rom.closeROM();
        }
    }

    String battleFile() {
        return alola ? "Battle.cro" : "DllBattle.cro";
    }

    // Where DllBattle.cro works out up to which level a Pokémon from another Trainer obeys.
    private int obedienceHook() {
        return codeEnd == 0x43BEDC ? 0x1CC90 : 0x1D808;
    }

    boolean hasDayCare() {
        return fieldHash != null;
    }

    void patch(byte[] code, byte[] battle, byte[] crr) throws IOException {
        byte[] routines = hex(WRAPPERS + (alola ? TRIAL_LOOKUP : BADGE_LOOKUP));
        int literal = routines.length - 8;
        word(routines, literal, savePointer);
        word(routines, literal + 4, progressOffset);

        int segment = word(battle, 0xC8);
        int textStart = word(battle, segment);
        int textEnd = textStart + word(battle, segment + 4);
        int bridgeAt = (textEnd + 15) & ~15;
        byte[] bridge = hex(alola ? BATTLE_BRIDGE : BATTLE_BRIDGE + OBEDIENCE);
        byte[] oldModule = digest(battle, 0, 0x80);

        requireBlank(code, cave, patchedCodeEnd() - cave);
        requireBlank(battle, bridgeAt, bridge.length);
        require(bridgeAt + bridge.length <= word(battle, 0xB0) + word(battle, 0xB4),
            "Battle bridge is outside the mapped executable segment");
        require(word(battle, battleHook) == 0xE3500064 &&
                word(code, candyClamp) == 0xE3550064 && word(code, candyClamp + 4) == 0x83A05064,
            "Unexpected 3DS level cap hook");
        if (alola) {
            require(word(battle, awardHook) == 0xE3500064, "Unexpected battle experience award hook");
        } else {
            require(word(code, candyMenu) == 0xE3500064 && word(code, candyUse) == 0xE3590064,
                "Unexpected Rare Candy eligibility hook");
            require(word(battle, obedienceHook()) == OBEDIENCE_LEVEL, "Unexpected obedience check");
        }

        System.arraycopy(routines, 0, code, cave, routines.length);
        System.arraycopy(levels, 0, code, cave + routines.length, levels.length);
        if (hasDayCare()) {
            int wrapper = patchedCodeEnd() - DAY_CARE_WRAPPER_SIZE;
            word(code, wrapper, 0xE92D400E); // push {r1-r3, lr}
            word(code, wrapper + 4, branch(wrapper + 4, cave + WRAPPERS.length() / 2));
            word(code, wrapper + 8, 0xE1570000); // cmp r7, r0
            word(code, wrapper + 12, 0xE8BD800E); // pop {r1-r3, pc}
        }
        // In Kalos a Rare Candy adds one level and has already been checked: SS Link can do without the clamp.
        if (!ssLink()) {
            word(code, candyClamp, branch(candyClamp, cave + CLAMP_CANDY));
            word(code, candyClamp + 4, ARM_NOP);
        }
        if (!alola) {
            word(code, candyMenu, branch(candyMenu, cave + COMPARE_LEVEL));
            word(code, candyUse, branch(candyUse, cave + COMPARE_CANDY));
        }

        word(bridge, 16, ARM_BASE + cave + COMPARE_LEVEL);
        if (!alola) {
            int obedience = BATTLE_BRIDGE.length() / 2;
            word(bridge, bridge.length - 8, target(0xEA000000, bridgeAt + bridge.length - 8, obedienceHook() + 4));
            word(bridge, bridge.length - 4, ARM_BASE + cave + WRAPPERS.length() / 2);
            word(battle, obedienceHook(), target(0xEA000000, obedienceHook(), bridgeAt + obedience));
        }
        System.arraycopy(bridge, 0, battle, bridgeAt, bridge.length);
        word(battle, battleHook, branch(battleHook, bridgeAt));
        if (alola) word(battle, awardHook, branch(awardHook, bridgeAt));
        word(battle, segment + 4, bridgeAt + bridge.length - textStart);
        rehashCro(battle);
        replaceCrrEntry(crr, oldModule, digest(battle, 0, 0x80));
    }

    void patchDayCare(byte[] field, byte[] crr) throws IOException {
        int segment = word(field, 0xC8);
        int start = word(field, segment);
        int end = start + word(field, segment + 4);
        int bridge = (end + 15) & ~15;
        requireBlank(field, bridge, DAY_CARE_BRIDGE_SIZE);
        require(bridge + DAY_CARE_BRIDGE_SIZE <= word(field, 0xB0) + word(field, 0xB4),
            "Day Care bridge is outside the mapped executable segment");
        require(word(field, dayCareHook) == 0xE3A00064 &&
                word(field, dayCareHook + 4) == branch(dayCareHook + 4, dayCareExperienceLimit),
            "Unexpected Day Care experience hook");

        byte[] oldModule = digest(field, 0, 0x80);
        // Below the cap, calculate the experience threshold for the selected level and resume the
        // original clamp. At and above the cap, skip the experience write and keep the original total.
        word(field, bridge, 0xE92D5000); // push {r12, lr}
        word(field, bridge + 4, 0xE59FC010); // ldr r12, [pc, #16]
        word(field, bridge + 8, 0xE12FFF3C); // blx r12
        word(field, bridge + 12, 0xE8BD5000); // pop {r12, lr}
        word(field, bridge + 16, 0x328EE004); // addlo lr, lr, #4
        word(field, bridge + 20, target(0x3A000000, bridge + 20, dayCareExperienceLimit));
        word(field, bridge + 24, 0xE12FFF1E); // bx lr
        word(field, bridge + 28, ARM_BASE + patchedCodeEnd() - DAY_CARE_WRAPPER_SIZE);
        word(field, dayCareHook, branch(dayCareHook, bridge));
        word(field, dayCareHook + 4, target(0xEA000000, dayCareHook + 4, dayCareResume));
        word(field, segment + 4, bridge + DAY_CARE_BRIDGE_SIZE - start);
        rehashCro(field);
        replaceCrrEntry(crr, oldModule, digest(field, 0, 0x80));
    }

    private int patchedCodeEnd() {
        int lookupLength = (alola ? TRIAL_LOOKUP : BADGE_LOOKUP).length() / 2;
        return cave + WRAPPERS.length() / 2 + lookupLength + levels.length +
            (hasDayCare() ? DAY_CARE_WRAPPER_SIZE : 0);
    }

    static int startingItemsSize(boolean candies, boolean heartScales) {
        return startingItemsSize(candies, heartScales, false);
    }

    static int startingItemsSize(boolean candies, boolean heartScales, boolean vials) {
        int count = (candies ? 1 : 0) + (heartScales ? 1 : 0) + (vials ? 1 : 0);
        return count == 0 ? 0 : 16 + 20 * count;
    }

    // Starting bag: 999 Rare Candies (medicine pocket) and/or 999 Heart Scales (items pocket).
    void patchStartingItems(byte[] code, boolean withLevelCap, boolean candies, boolean heartScales) throws IOException {
        patchStartingItems(code, withLevelCap, candies, heartScales, false);
    }

    void patchStartingItems(byte[] code, boolean withLevelCap, boolean candies, boolean heartScales, boolean vials)
        throws IOException {
        int initializer;
        int medicinePocket;
        switch (codeEnd) {
            case 0x43BEDC: initializer = 0x334AE8; medicinePocket = 0x968; break;
            case 0x479604: initializer = 0x363774; medicinePocket = 0x970; break;
            case 0x4957A0: initializer = 0x342730; medicinePocket = 0xB48; break;
            case 0x4B99F0: initializer = 0x358698; medicinePocket = 0xB74; break;
            case 0x4B99F8: initializer = 0x35869C; medicinePocket = 0xB74; break;
            default: throw new IOException("Unknown inventory initializer");
        }
        require(!heartScales || !alola, "Heart Scales need the Gen 6 bag layout");

        int hook = initializer + 8;
        int original = word(code, hook);
        require(word(code, initializer + 4) == 0xE2800004 && (original >>> 24) == 0xEA,
            "Unexpected inventory initializer");
        int clearTarget = hook + 8 + ((original << 8) >> 6);
        int entry = withLevelCap ? patchedCodeEnd() : cave;
        java.util.List<int[]> slots = new java.util.ArrayList<>();
        if (candies) slots.add(new int[] { medicinePocket, (999 << (alola ? 10 : 16)) | 50 });
        if (heartScales) slots.add(new int[] { 0, (999 << 16) | 93 }); // First slot of the items pocket.
        // Viales curativos (Omega Ruby): two Vials after the Rare Candies in the Medicine pocket.
        if (vials) slots.add(new int[] { medicinePocket + (candies ? 4 : 0),
            (DiyPokemonVials3ds.CHARGES << 16) | DiyPokemonVials3ds.ITEM });
        requireBlank(code, entry, startingItemsSize(candies, heartScales, vials));
        // The native callback has already selected the inventory block and passed its size.
        // Clear it normally, then write the first slot of each pocket in the edition's native format.
        word(code, entry, 0xE92D4010); // push {r4, lr}
        word(code, entry + 4, 0xE1A04000); // mov r4, r0
        word(code, entry + 8, target(0xEB000000, entry + 8, clearTarget));
        int literals = entry + 12 + 12 * slots.size() + 4;
        for (int i = 0; i < slots.size(); i++) {
            int at = entry + 12 + 12 * i;
            int pocket = literals + 8 * i;
            word(code, at, 0xE59F1000 | (pocket - (at + 8))); // ldr r1, pocket
            word(code, at + 4, 0xE59F2000 | (pocket + 4 - (at + 12))); // ldr r2, item
            word(code, at + 8, 0xE7842001); // str r2, [r4, r1]
            word(code, pocket, slots.get(i)[0]);
            word(code, pocket + 4, slots.get(i)[1]);
        }
        word(code, literals - 4, 0xE8BD8010); // pop {r4, pc}
        word(code, hook, target(0xEA000000, hook, entry));
    }

    void finish(String destination, boolean levelCap, boolean startingCandies, boolean heartScales,
                boolean permadeath, boolean nuzlocke, boolean healing, boolean shiny, boolean freeMart,
                boolean fieldHms) throws IOException {
        finish(destination, levelCap, startingCandies, heartScales, permadeath, nuzlocke, healing, shiny, freeMart,
            fieldHms, false);
    }

    void finish(String destination, boolean levelCap, boolean startingCandies, boolean heartScales,
                boolean permadeath, boolean nuzlocke, boolean healing, boolean shiny, boolean freeMart,
                boolean fieldHms, boolean vials) throws IOException {
        try (RandomAccessFile file = new RandomAccessFile(destination, "rw")) {
            byte[] header = readHeader(file, 0);
            require(matchesHeader(header), "Unexpected CXI ExHeader layout");
            int end = (levelCap ? patchedCodeEnd() : codeEnd) + startingItemsSize(startingCandies, heartScales, vials);
            boolean kalos = codeEnd == 0x43BEDC; // X and Y: the Kalos extras need no quantity cave.
            if (shiny) end = Math.max(end, kalos ? DiyPokemonKalos3ds.SHINY_END : DiyPokemonOras3ds.SHINY_END);
            if (freeMart && !kalos) end = Math.max(end, DiyPokemonOras3ds.QUANTITY_END);
            if (fieldHms && !kalos) end = Math.max(end, DiyPokemonFieldHms3ds.CODE_END);
            // In Y the permadeath routines replace unreached code inside the original text segment.
            if (permadeath && !kalos) end = Math.max(end, DiyPokemonPermadeath3ds.CODE_END);
            if (nuzlocke && !kalos) end = Math.max(end, DiyPokemonNuzlocke3ds.CODE_END);
            if (healing && !kalos) end = Math.max(end, DiyPokemonHealing3ds.CODE_END);
            if ((healing || nuzlocke) && kalos) {
                // Pokémon Y: the routines sit in unreached code; only the BSS grows (mailbox and credit table).
                require(word(header, EXHEADER + 0x3C) == DiyPokemonHealing3ds.Y_ORIGINAL_BSS_SIZE,
                    "Unexpected Pokémon Y BSS layout");
                word(header, EXHEADER + 0x3C, DiyPokemonHealing3ds.Y_BSS_SIZE);
            } else if (nuzlocke || healing) {
                require(word(header, EXHEADER + 0x3C) == DiyPokemonNuzlocke3ds.ORIGINAL_BSS_SIZE,
                    "Unexpected Omega Ruby BSS layout");
                word(header, EXHEADER + 0x3C, nuzlocke ? DiyPokemonNuzlocke3ds.BSS_SIZE : DiyPokemonHealing3ds.BSS_SIZE);
            }
            if (ssLink()) end = codeEnd;
            require(end <= word(header, EXHEADER + 0x14) * 0x1000, "Patched code exceeds the mapped text");
            word(header, EXHEADER + 0x18, end);
            byte[] updatedHash = digest(header, EXHEADER, 0x400);
            file.seek(0x160);
            file.write(updatedHash);
            file.seek(EXHEADER + 0x18);
            file.write(header, EXHEADER + 0x18, Integer.BYTES);
            if (nuzlocke || healing) {
                file.seek(EXHEADER + 0x3C);
                file.write(header, EXHEADER + 0x3C, Integer.BYTES);
            }
        }
    }

    private boolean matchesHeader(byte[] header) {
        return word(header, 0x100) == 0x4843434E && word(header, 0x180) == 0x400 &&
            word(header, EXHEADER + 0x10) == ARM_BASE && word(header, EXHEADER + 0x18) == originalEnd &&
            word(header, EXHEADER + 0x14) * 0x1000 - codeEnd >= 256;
    }

    private static byte[] readHeader(RandomAccessFile file, long start) throws IOException {
        byte[] header = new byte[EXHEADER + 0x400];
        file.seek(start);
        file.readFully(header);
        return header;
    }

    static void rehashCro(byte[] cro) {
        int data = word(cro, 0xB8);
        int readOnly = word(cro, 0xC0);
        putHash(cro, 0, 0x80, 0x100);
        putHash(cro, 0x20, word(cro, 0xB0), word(cro, 0xB4));
        putHash(cro, 0x40, readOnly, data - readOnly);
        putHash(cro, 0x60, data, word(cro, 0xBC));
    }

    private static void putHash(byte[] blob, int to, int start, int count) {
        System.arraycopy(digest(blob, start, count), 0, blob, to, 32);
    }

    static int findCrrEntry(byte[] crr, byte[] value) {
        if (crr.length < 0x358) return -1;
        int start = word(crr, 0x350);
        int count = word(crr, 0x354);
        if (start < 0x358 || count < 1 || start + 32L * count > crr.length) return -1;
        int match = -1;
        for (int i = 0; i < count; i++) {
            int at = start + i * 32;
            if (Arrays.equals(value, Arrays.copyOfRange(crr, at, at + 32))) {
                if (match >= 0) return -1;
                match = at;
            }
        }
        return match;
    }

    static void replaceCrrEntry(byte[] crr, byte[] from, byte[] to) throws IOException {
        int pos = findCrrEntry(crr, from);
        require(pos >= 0, "CRO is not uniquely listed in the CRR");
        System.arraycopy(to, 0, crr, pos, 32);

        int start = word(crr, 0x350);
        int count = word(crr, 0x354);
        List<byte[]> entries = new ArrayList<>(count);
        for (int i = 0; i < count; i++) {
            int at = start + i * 32;
            entries.add(Arrays.copyOfRange(crr, at, at + 32));
        }
        entries.sort((a, b) -> {
            for (int i = 0; i < a.length; i++) {
                int diff = Byte.toUnsignedInt(a[i]) - Byte.toUnsignedInt(b[i]);
                if (diff != 0) return diff;
            }
            return 0;
        });
        for (int i = 0; i < count; i++) {
            System.arraycopy(entries.get(i), 0, crr, start + i * 32, 32);
        }
    }

    static byte[] digest(byte[] data, int start, int count) {
        try {
            MessageDigest sha = MessageDigest.getInstance("SHA-256");
            sha.update(data, start, count);
            return sha.digest();
        } catch (NoSuchAlgorithmException impossible) {
            throw new IllegalStateException(impossible);
        }
    }

    static void requireBlank(byte[] data, int start, int length) throws IOException {
        require(start >= 0 && start + length <= data.length, "3DS patch space is outside the file");
        for (int offset = start; offset < start + length; offset++) {
            require(data[offset] == 0, "3DS patch space is already used");
        }
    }

    static void require(boolean valid, String message) throws IOException {
        if (!valid) throw new IOException(message);
    }

    private static int branch(int from, int to) {
        return target(0xEB000000, from, to);
    }

    static int target(int opcode, int from, int to) {
        return opcode | ((to - from - 8) >> 2 & 0xFFFFFF);
    }

    static int word(byte[] bytes, int offset) {
        return ByteBuffer.wrap(bytes, offset, Integer.BYTES).order(ByteOrder.LITTLE_ENDIAN).getInt();
    }

    static void word(byte[] bytes, int offset, int value) {
        ByteBuffer.wrap(bytes, offset, Integer.BYTES).order(ByteOrder.LITTLE_ENDIAN).putInt(value);
    }

    static byte[] hex(String value) {
        byte[] bytes = new byte[value.length() / 2];
        for (int i = 0; i < bytes.length; i++) {
            bytes[i] = (byte)Integer.parseInt(value.substring(i * 2, i * 2 + 2), 16);
        }
        return bytes;
    }
}
