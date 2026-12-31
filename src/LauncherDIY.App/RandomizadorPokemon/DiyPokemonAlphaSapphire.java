import com.dabomstew.pkrandom.romhandlers.RomHandler;

import java.io.IOException;

// Pokémon Alpha Sapphire (USA, Rev. 2). Its code is that of Omega Ruby except for two instructions less: everything after
// the first one sits 4 bytes earlier, and after the second one 8. The variant is patched in Omega Ruby's layout and
// only what the patches changed goes back to its place, so there is a single set of addresses and routines.
final class DiyPokemonAlphaSapphire {
    static final String TITLE = "000400000011C500";
    // File offsets in Omega Ruby's layout: from each one on, the code is one more instruction earlier.
    private static final int FIRST = 0x2D1A9C, SECOND = 0x2E9570;
    private static final int TEXT_END = 0x479604, TEXT_LIMIT = 0x47A000, ARM_BASE = 0x100000;
    static final int SHORTER = 8;

    private DiyPokemonAlphaSapphire() { }

    static boolean is(RomHandler rom) {
        return rom.generationOfPokemon() == 6 && rom.getROMName().contains("Alpha Sapphire");
    }

    // From Omega Ruby's place to Alpha Sapphire's. The free space after the code is at the same place.
    static int place(int omega) {
        return omega < FIRST || omega >= TEXT_END ? omega : omega < SECOND ? omega - 4 : omega - SHORTER;
    }

    private static int omegaPlace(int place) {
        return place < FIRST || place >= TEXT_END - SHORTER ? place : place < SECOND - 4 ? place + 4 : place + SHORTER;
    }

    static byte[] toOmega(byte[] code) {
        byte[] omega = code.clone();
        for (int at = 0; at < TEXT_END; at += 4) {
            int value = word(code, place(at));
            if (isBranch(value)) {
                int target = branchTarget(value, place(at));
                if (target >= 0 && target < TEXT_LIMIT) value = branch(value, at, omegaPlace(target));
            }
            word(omega, at, value);
        }
        return omega;
    }

    // original: the code as it was before toOmega.
    static byte[] fromOmega(byte[] patched, byte[] original) throws IOException {
        byte[] before = toOmega(original);
        byte[] code = original.clone();
        DiyPokemonLevelCap3ds.require(patched.length == code.length, "Unexpected Alpha Sapphire code size");
        for (int at = 0; at < TEXT_LIMIT; at += 4) {
            int value = word(patched, at);
            if (value == word(before, at)) continue;
            if (isBranch(value)) {
                int target = branchTarget(value, at);
                if (target >= 0 && target < TEXT_LIMIT) value = branch(value, place(at), place(target));
            } else if (value >= ARM_BASE + FIRST && value < ARM_BASE + TEXT_END) {
                value = ARM_BASE + place(value - ARM_BASE);
            }
            word(code, place(at), value);
        }
        System.arraycopy(patched, TEXT_LIMIT, code, TEXT_LIMIT, code.length - TEXT_LIMIT);
        return code;
    }

    private static boolean isBranch(int value) {
        return (value >>> 25 & 7) == 5 && value >>> 28 != 15;
    }

    private static int branchTarget(int value, int at) {
        return at + 8 + (value << 8 >> 6);
    }

    private static int branch(int value, int from, int to) {
        return DiyPokemonLevelCap3ds.target(value & 0xFF000000, from, to);
    }

    private static int word(byte[] data, int at) {
        return (data[at] & 0xFF) | (data[at + 1] & 0xFF) << 8 | (data[at + 2] & 0xFF) << 16 | (data[at + 3] & 0xFF) << 24;
    }

    private static void word(byte[] data, int at, int value) {
        for (int i = 0; i < 4; i++) data[at + i] = (byte) (value >>> 8 * i);
    }
}
