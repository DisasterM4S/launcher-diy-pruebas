import com.dabomstew.pkrandom.ctr.NCCH;

import java.io.IOException;
import java.util.Arrays;

import static java.lang.Integer.BYTES;

// Pokémon Omega Ruby (USA, Rev. 2) and Pokémon Y (USA). Addresses and ARM sources are in OmegaRubyPermadeath.s
// and PokemonYPermadeath.s.
final class DiyPokemonPermadeath3ds {
    static final String OMEGA_RUBY = "000400000011C400";
    static final String BOX = "DllBox.cro";
    static final String ITEMS = "a/1/9/7";
    private static final String BOX_HASH = "1835f713740253b3ed5f39aa847e67372fdfd73e149149e465259e16138a87f1";
    private static final String ALPHA_SAPPHIRE_BOX_HASH = "b757dc1ff653ef5d2c65843d0f59610260fb4bd0063d40094f2b4b4af78a2eb3";
    private static final String ITEMS_HASH = "07cab3d36afbc0498e7290c2c5cad3d3ef20bd9ea0e806fbe951760b01340f37";

    private static final int TRANSFER_AT = 0x479A00;
    private static final int BATTLE_RETURN_AT = 0x479C00;
    private static final int DEPOSIT_AT = 0x479D00;
    private static final int BOX_PATCH_AT = 0x1F7F0;
    private static final int BATTLE_HOOK = 0x2E8D7C;
    private static final int DEPOSIT_HOOK = 0x359D2C;
    private static final int[] REVIVAL_ITEMS = {28, 29, 37, 44};

    private static final byte[] TRANSFER = DiyPokemonLevelCap3ds.hex(
        "f05f2de90040a0e10150a0e10260a0e11870d4e5060057e34500008a0080a0e30090a0e300a0a0e3070058e10800002a" +
        "080194e70c0090e5cd65efeb000050e30100a0031098890101a08a02018088e2f4ffffea00005ae33500000a07005ae1" +
        "3100000a00b0a0e30080a0e30600a0e1001090e5b820d0e1021091e101b08b020a005be10500002ae80080e2018088e2" +
        "1e0058e3f5ffff3a0100e0e3f09fbde8ee0085e290108fe22220a0e31d1cf6eb3e04d5e5080050e30800a0333e04c535" +
        "0080a0e30100a0e3100819e10800000a001096e5b820d6e1021091e1e8608612faffff1a080194e70610a0e1aa63fdeb" +
        "e86086e2018088e2070058e1f0ffff3a017057e20600004a0100a0e3100719e1faffff0a0400a0e10710a0e1baf0f8eb" +
        "f6ffffea0a00a0e1f09fbde80000e0e3f09fbde80000a0e3f09fbde84d0075006500720074006f007300000000000000" +
        "0000000000000000000000000000");
    private static final byte[] BATTLE_RETURN = DiyPokemonLevelCap3ds.hex(
        "0f502de900300fe108102de968309fe5003093e5000053e31200000a1c3093e5000053e30f00000a140093e5000050e3" +
        "0c00000a003093e5000053e30900000a38109fe538209fe5011083e0022083e06affffeb020070e30200003a24109fe5" +
        "0120a0e30020c1e50810bde803f028e10f50bde8480084e540bcf9eac4f7620054350000ecb50300e1106300");
    private static final byte[] DEPOSIT = DiyPokemonLevelCap3ds.hex("070052e30000a0031eff2f01f8432de90680fbea");
    static final int CODE_END = DEPOSIT_AT + DEPOSIT.length;

    private static final BoxHook[] BOX_HOOKS = {
        new BoxHook(0x15850, 0xe3a03001,
            "070051e342d8ff0a0130a0e314d8ffea"),
        new BoxHook(0xb010, 0xe3500013,
            "000050e30b00000a030050e30900000a080050e30700000a120050e30500002ab0c2d4e107005ce30200001a1ec0d4e51e005ce30100003a130050e3f4adffeaa3afffea"),
        new BoxHook(0x59e0, 0xe5d5001d,
            "1e0057e30200002ab002d5e1070050e3a598ff0a1d00d5e56098ffea"),
        new BoxHook(0x58c8, 0xe1d522f0,
            "f022d5e1070052e3a098ff0a1698ffea"),
        new BoxHook(0x5b50, 0xe5c5701e,
            "1e0057e30200002ab002d5e1070050e39a98ff0a1e70c5e5b198ffea"),
        new BoxHook(0xf738, 0xe35400ff,
            "1e0054e30300002a48c09de5f0c2dce107005ce3cdbfff0aff0054e3a3bfffea")
    };

    // Pokémon Y: the same routines with the addresses of Y (PokemonYPermadeath.s). The code.bin blocks reuse a
    // function nothing in Y reaches, so the text segment keeps its size.
    static final String Y_ITEMS = DiyPokemonKalos3ds.ITEM_DATA;
    private static final String Y_BOX_HASH = "515d24b77c7e57cdde654eae4d6653c5668e26e49d5b4c3a6ad85e4ecf9a5802";
    private static final int Y_TRANSFER_AT = 0x3C760; // code.bin offsets: address - 0x100000
    private static final int Y_BATTLE_RETURN_AT = 0x3C900;
    private static final int Y_DEPOSIT_AT = 0x3C9C0;
    private static final int Y_UNUSED_START = 0x3C75C;
    private static final int Y_UNUSED_END = 0x3D014;
    private static final int Y_UNUSED_FIRST_WORD = 0xE92D47F0;
    private static final int Y_BOX_PATCH_AT = 0x1F6D4;
    private static final int Y_BATTLE_HOOK = 0x2C79EC;
    private static final int Y_DEPOSIT_HOOK = 0x32D59C;
    private static final byte[] Y_TRANSFER = DiyPokemonLevelCap3ds.hex(
        "f05f2de90040a0e10150a0e10260a0e11870d4e5060057e34500008a0080a0e30090a0e300a0a0e3070058e10800002a" +
        "080194e70c0090e5c25900eb000050e30100a0031098890101a08a02018088e2f4ffffea00005ae33500000a07005ae1" +
        "3100000a00b0a0e30080a0e30600a0e1001090e5b820d0e1021091e101b08b020a005be10500002ae80080e2018088e2" +
        "1e0058e3f5ffff3a0100e0e3f09fbde8ee0085e290108fe22220a0e3b91107eb3e04d5e5080050e30800a0333e04c535" +
        "0080a0e30100a0e3100819e10800000a001096e5b820d6e1021091e1e8608612faffff1a080194e70610a0e15e920deb" +
        "e86086e2018088e2070058e1f0ffff3a017057e20600004a0100a0e3100719e1faffff0a0400a0e10710a0e1508609eb" +
        "f6ffffea0a00a0e1f09fbde80000e0e3f09fbde80000a0e3f09fbde84d0075006500720074006f007300000000000000" +
        "0000000000000000000000000000");
    private static final byte[] Y_BATTLE_RETURN = DiyPokemonLevelCap3ds.hex(
        "0f502de900300fe108102de9020050e3040050131600001a68309fe5003093e5000053e31200000a1c3093e5000053e3" +
        "0f00000a140093e5000050e30c00000a003093e5000053e30900000a38109fe538209fe5011083e0022083e07fffffeb" +
        "020070e30200003a24109fe50120a0e30020c1e50810bde803f028e10f50bde83c0084e5192c0aea909e5e005c350000" +
        "8cad020081b55e00");
    private static final byte[] Y_DEPOSIT = DiyPokemonLevelCap3ds.hex("070052e30000a0031eff2f01f8432de9f2c20bea");
    private static final BoxHook[] Y_BOX_HOOKS = {
        new BoxHook(0x15750, 0xe3a03001,
            "070051e349d8ff0a0130a0e31bd8ffea"),
        new BoxHook(0xae40, 0xe3500013,
            "000050e30b00000a030050e30900000a080050e30700000a120050e30500002ab0c2d4e107005ce30200001a1ec0d4e5" +
            "1e005ce30100003a130050e3c7adffea76afffea"),
        new BoxHook(0x5864, 0xe5d5001d,
            "1e0057e30200002ab002d5e1070050e38d98ff0a1d00d5e54898ffea"),
        new BoxHook(0x574c, 0xe1d522f0,
            "f022d5e1070052e38898ff0afe97ffea"),
        new BoxHook(0x59d4, 0xe5c5701e,
            "1e0057e30200002ab002d5e1070050e38298ff0a1e70c5e59998ffea"),
        new BoxHook(0xf51c, 0xe35400ff,
            "1e0054e30300002a48c09de5f0c2dce107005ce38dbfff0aff0054e363bfffea")
    };

    private DiyPokemonPermadeath3ds() { }

    static boolean isHoenn(String title) {
        return OMEGA_RUBY.equals(title) || DiyPokemonAlphaSapphire.TITLE.equals(title);
    }

    private static boolean hoennBox(byte[] box) {
        return matches(box, BOX_HASH) || matches(box, ALPHA_SAPPHIRE_BOX_HASH);
    }

    static boolean supports(String source, String title) throws IOException {
        boolean kalos = DiyPokemonKalos3ds.isTitle(title);
        if (!isHoenn(title) && !kalos) return false;
        NCCH rom = new NCCH(source, "", title);
        try {
            byte[] box = rom.getFile(BOX);
            byte[] items = rom.getFile(items(kalos));
            return (kalos ? matches(box, Y_BOX_HASH) && items != null
                          : hoennBox(box) && matches(items, ITEMS_HASH)) &&
                DiyPokemonLevelCap3ds.findCrrEntry(rom.getFile(DiyPokemonLevelCap3ds.CRR),
                    DiyPokemonLevelCap3ds.digest(box, 0, 0x80)) >= 0;
        } finally {
            rom.closeROM();
        }
    }

    static String items(boolean kalos) {
        return kalos ? Y_ITEMS : ITEMS;
    }

    static void patchKalos(byte[] code, byte[] box, byte[] items, byte[] crr) throws IOException {
        DiyPokemonLevelCap3ds.require(matches(box, Y_BOX_HASH), "Unexpected Pokémon Y PC data");
        DiyPokemonLevelCap3ds.require(word(code, Y_BATTLE_HOOK) == 0xE584003C &&
            word(code, Y_DEPOSIT_HOOK) == 0xE92D43F8 && word(code, Y_UNUSED_START) == Y_UNUSED_FIRST_WORD,
            "Unexpected Pokémon Y permadeath hook");
        DiyPokemonLevelCap3ds.require(Y_DEPOSIT_AT + Y_DEPOSIT.length <= Y_UNUSED_END &&
            Y_TRANSFER_AT + Y_TRANSFER.length <= Y_BATTLE_RETURN_AT &&
            Y_BATTLE_RETURN_AT + Y_BATTLE_RETURN.length <= Y_DEPOSIT_AT, "Pokémon Y permadeath layout");

        patchBox(box, crr, Y_BOX_PATCH_AT, Y_BOX_HOOKS);
        disableRevivalItems(items);
        System.arraycopy(Y_TRANSFER, 0, code, Y_TRANSFER_AT, Y_TRANSFER.length);
        System.arraycopy(Y_BATTLE_RETURN, 0, code, Y_BATTLE_RETURN_AT, Y_BATTLE_RETURN.length);
        System.arraycopy(Y_DEPOSIT, 0, code, Y_DEPOSIT_AT, Y_DEPOSIT.length);
        jump(code, Y_BATTLE_HOOK, Y_BATTLE_RETURN_AT);
        jump(code, Y_DEPOSIT_HOOK, Y_DEPOSIT_AT);
    }

    static void patch(byte[] code, byte[] box, byte[] items, byte[] crr) throws IOException {
        DiyPokemonLevelCap3ds.require(hoennBox(box) && matches(items, ITEMS_HASH),
            "Unexpected Omega Ruby PC or item data");
        DiyPokemonLevelCap3ds.require(word(code, BATTLE_HOOK) == 0xE5840048 &&
            word(code, DEPOSIT_HOOK) == 0xE92D43F8, "Unexpected Omega Ruby permadeath hook");
        DiyPokemonLevelCap3ds.requireBlank(code, TRANSFER_AT, CODE_END - TRANSFER_AT);

        patchBox(box, crr, BOX_PATCH_AT, BOX_HOOKS);
        disableRevivalItems(items);
        System.arraycopy(TRANSFER, 0, code, TRANSFER_AT, TRANSFER.length);
        System.arraycopy(BATTLE_RETURN, 0, code, BATTLE_RETURN_AT, BATTLE_RETURN.length);
        System.arraycopy(DEPOSIT, 0, code, DEPOSIT_AT, DEPOSIT.length);
        jump(code, BATTLE_HOOK, BATTLE_RETURN_AT);
        jump(code, DEPOSIT_HOOK, DEPOSIT_AT);
    }

    private static void patchBox(byte[] box, byte[] crr, int patchAt, BoxHook[] hooks) throws IOException {
        byte[] oldModule = DiyPokemonLevelCap3ds.digest(box, 0, 0x80);
        int segment = word(box, 0xC8);
        int start = word(box, segment);
        int end = patchAt;
        for (BoxHook hook : hooks) end += hook.routine.length;
        DiyPokemonLevelCap3ds.require(start + word(box, segment + 4) == patchAt &&
            end <= word(box, 0xB0) + word(box, 0xB4), "Unexpected PC text segment");
        DiyPokemonLevelCap3ds.requireBlank(box, patchAt, end - patchAt);

        int entry = patchAt;
        for (BoxHook hook : hooks) {
            DiyPokemonLevelCap3ds.require(word(box, hook.offset) == hook.expected, "Unexpected PC hook");
            System.arraycopy(hook.routine, 0, box, entry, hook.routine.length);
            jump(box, hook.offset, entry);
            entry += hook.routine.length;
        }
        DiyPokemonLevelCap3ds.word(box, segment + 4, end - start);
        DiyPokemonLevelCap3ds.rehashCro(box);
        DiyPokemonLevelCap3ds.replaceCrrEntry(crr, oldModule, DiyPokemonLevelCap3ds.digest(box, 0, 0x80));
    }

    private static void disableRevivalItems(byte[] items) throws IOException {
        int fatOffset = 0x1C;
        int fileTable = fatOffset + word(items, fatOffset + BYTES) + 12;
        int data = word(items, 16);
        for (int item : REVIVAL_ITEMS) {
            int record = fileTable + word(items, fatOffset + 12 + BYTES * item);
            DiyPokemonLevelCap3ds.require(word(items, record) == 1 && word(items, record + 12) == 36,
                "Unexpected revival item record");
            int offset = data + word(items, record + BYTES);
            DiyPokemonLevelCap3ds.require((items[offset + 0x11] & 3) != 0, "Missing revival flags");
            items[offset + 9] &= 7;
            items[offset + 10] = 0;
            items[offset + 11] = 0;
            items[offset + 0x11] &= ~3;
        }
    }

    private static boolean matches(byte[] bytes, String hash) {
        return Arrays.equals(DiyPokemonLevelCap3ds.digest(bytes, 0, bytes.length), DiyPokemonLevelCap3ds.hex(hash));
    }

    private static int word(byte[] bytes, int offset) {
        return DiyPokemonLevelCap3ds.word(bytes, offset);
    }

    private static void jump(byte[] bytes, int from, int to) {
        DiyPokemonLevelCap3ds.word(bytes, from, DiyPokemonLevelCap3ds.target(0xEA000000, from, to));
    }

    private static final class BoxHook {
        final int offset;
        final int expected;
        final byte[] routine;

        BoxHook(int offset, int expected, String routine) {
            this.offset = offset;
            this.expected = expected;
            this.routine = DiyPokemonLevelCap3ds.hex(routine);
        }
    }
}
