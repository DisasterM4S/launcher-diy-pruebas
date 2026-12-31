import com.dabomstew.pkrandom.newnds.NARCArchive;

import java.io.IOException;
import java.nio.ByteBuffer;
import java.util.Arrays;

// "El Mineral Evolutivo evita evolucionar": a Pokémon that holds an Eviolite does not evolve by level or by trade, like one
// with an Everstone. A stone used on it does what it does with an Everstone: it works on DS and not on 3DS. Each game asks
// about the Everstone in one place, and the new question fits there: nothing is added to the program, so it goes with every
// other option. On 3DS, a Kadabra that is traded evolves all the same, as with an Everstone.
final class DiyPokemonEviolite {
    static final String OPTION = "EvioliteNoEvolution";
    private static final int EVIOLITE = 538, HOLD_EFFECT = 2, HAS_ITS_OWN = 147, STOPS_EVOLUTION = 64;

    // Generation 5: "species != Kadabra && effect == 64 && mode != item" and the return of 0 that follows. There is another
    // return just before, RETURN bytes back, so there is room for: mode != item && (effect == 64 && species != Kadabra ||
    // item == 538). Kadabra does evolve with an Everstone, but not with an Eviolite.
    private static final byte[] UNOVA = DiyPokemonDsBinary.hex("0006010E0A98402806D0402904D1032D02D013B0301CF0BD");
    private static final byte[] UNOVA_RETURN = DiyPokemonDsBinary.hex("13B0301CF0BD");
    private static final byte[] UNOVA_NEW = DiyPokemonDsBinary.hex(
        "032D09D0" +         // cmp r5, #3; beq end
        "402802D1" +         // cmp r0, #64; bne item
        "0A984028CBD1" +     // ldr r0, [sp, #40]; cmp r0, #64; bne return
        "0998FF38FF381C38" + // item: ldr r0, [sp, #36]; subs r0, #255; subs r0, #255; subs r0, #28
        "C6D0");             // beq return; end:
    private static final int RETURN = 0x5A;

    // Nintendo 3DS: a function of its own, "item == 229". Its end is the same as that of many others: the first one after it
    // takes its place.
    private static final byte[] EVERSTONE = DiyPokemonDsBinary.hex("E50051E30100A0030000A0131EFF2FE1");
    private static final byte[] END = Arrays.copyOfRange(EVERSTONE, 4, 16); // moveq r0, #1; movne r0, #0; bx lr

    private DiyPokemonEviolite() { }

    static void unova(DiyPokemonBoundlessRom rom) throws IOException {
        byte[] arm9 = rom.arm9();
        int at = only(arm9, UNOVA, 2);
        if (!matches(arm9, UNOVA_RETURN, at - RETURN)) throw new IOException("Unexpected evolution check");
        System.arraycopy(UNOVA_NEW, 0, arm9, at, UNOVA_NEW.length);
        rom.arm9(arm9);
        if (!rom.game.patched()) return;
        // The patch has two more checks, for the regional forms, that only look at the effect. Its number for the Eviolite
        // is shared by nine items that the battle tells apart by the item, so it is free to change.
        NARCArchive items = rom.readNARC(DiyPokemonBoundless.ITEM_DATA);
        byte[] eviolite = items.files.get(EVIOLITE);
        if ((eviolite[HOLD_EFFECT] & 0xFF) != HAS_ITS_OWN) throw new IOException("Unexpected Eviolite");
        eviolite[HOLD_EFFECT] = STOPS_EVOLUTION;
        rom.writeNARC(DiyPokemonBoundless.ITEM_DATA, items);
    }

    // After every other change of the program, so that the end it borrows is one that stays.
    static void patch3ds(byte[] code) throws IOException {
        int at = only(code, EVERSTONE, 4), end = find(code, END, at + EVERSTONE.length, 4);
        if (end < 0) throw new IOException("Unexpected Everstone check");
        ByteBuffer data = DiyPokemonDsBinary.buffer(code);
        data.putInt(at + 4, 0x12411C02);  // subne r1, r1, #0x200
        data.putInt(at + 8, 0x1351001A);  // cmpne r1, #0x1A
        data.putInt(at + 12, DiyPokemonLevelCap3ds.target(0xEA000000, at + 12, end));
    }

    private static int only(byte[] data, byte[] value, int step) throws IOException {
        int at = find(data, value, 0, step);
        if (at < 0 || find(data, value, at + step, step) >= 0) throw new IOException("Unexpected Everstone check");
        return at;
    }

    private static int find(byte[] data, byte[] value, int from, int step) {
        for (int at = from; at + value.length <= data.length; at += step) if (matches(data, value, at)) return at;
        return -1;
    }

    private static boolean matches(byte[] data, byte[] value, int at) {
        if (at < 0 || at + value.length > data.length) return false;
        for (int i = 0; i < value.length; i++) if (data[at + i] != value[i]) return false;
        return true;
    }
}
