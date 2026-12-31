import com.dabomstew.pkrandom.pokemon.EncounterSet;
import java.io.IOException;
import java.util.List;

final class DiyPokemonNuzlocke3ds {
    private static final int HOOK = 0x2E894C;
    static final int ROUTINE_AT = 0x479D20;
    private static final byte[] ROUTINE = DiyPokemonLevelCap3ds.hex(
        "0e502de9180094e50010d0e5000051e32900001a1c21d0e5000052e32600000a050052e32400008a" +
        "501090e5000051e32100000a1830d1e5000053e31e00000a00c0a0e3050052e31dc1d00503005ce1" +
        "1900002a0c1191e7000051e31600000a041091e5000051e31300000a54c09fe500e09ce501e08ee2" +
        "01004ee2070000e2000260e000028ce0100080e20620c0e5b224dbe1b420c0e13a30a0e3082080e2" +
        "04c091e404c082e4013053e2fbffff1a00e080e50cc09fe500e08ce5180094e50e50bde8d9baf9ea40e66a00");

    // Signature read by Launcher DIY before it writes the zone capture map into the BSS.
    static final int SIGNATURE_AT = 0x479DF0;
    static final int SIGNATURE = 0x4E5A4231;
    static final int CODE_END = SIGNATURE_AT + 4;
    static final int ORIGINAL_BSS_SIZE = 0x7EC2C;
    static final int BSS_SIZE = ORIGINAL_BSS_SIZE + 0xCE0;

    // DllField.cro: the zone banner appends the capture state kept at 0x6AF100 (one byte per zone)
    // for the destination zone, which a second hook stores at 0x6AF318. Zones without wild encounters
    // (bit clear in the table that follows the code) show no capture text.
    private static final int BANNER_HOOK = 0x1FD68;
    private static final int BANNER_NAME_LOADER = 0x12A8;
    private static final int ZONE_HOOK = 0x9BFA4;
    private static final int BANNER_RETURN = 0xAC;
    private static final int ZONE_STUB = 0x104;
    private static final int ZONE_RETURN = 0x110;
    static final int ZONES = 536;
    private static final int WILD_ZONES_SIZE = (ZONES + 31) / 32 * 4;
    private static final byte[] BANNER = DiyPokemonLevelCap3ds.hex(
        "7f402de90040a0e10150a0e1042194e50920d2e53b10a0e3003094e57c3093e533ff2fe1040095e5" +
        "ba10d5e1810080e078209fe5b020d2e1860f52e31900002ad0608fe2a261d6e707c002e2366ca0e1" +
        "010016e31300000a54309fe50230d3e7010053e34c208f021530a0030300000a020053e30b00001a" +
        "64208fe20f30a0e3013083e0b860d5e1060053e10500002ab230d2e0b230c0e0000053e301108112" +
        "faffff1aba10c5e17f40bde87943fcea18f36a0000f16a0020002d00200043006100700074007500" +
        "72006100200064006900730070006f006e00690062006c006500000020002d002000590061002000" +
        "630061007000740075007200610064006f00000008c09fe5b070cce1000050e3b3aefeea18f36a00");

    // Pokémon Y (PokemonYNuzlocke.s): the observer goes in the unreached code.bin function after the healing reset,
    // which jumps to it (DiyPokemonHealing3ds.patchKalos). Mailbox at 0x660940, past the original BSS end; no banner.
    static final int Y_ROUTINE_AT = 0x3CA20;
    private static final int Y_SIGNATURE_AT = 0x3CAF0;
    static final int Y_MAILBOX = 0x00660940;
    private static final byte[] Y_ROUTINE = DiyPokemonLevelCap3ds.hex(
        "0e502de9180094e50010d0e5000051e32900001a1c21d0e5000052e32600000a050052e32400008a501090e5000051e3" +
        "2100000a1830d1e5000053e31e00000a00c0a0e3050052e31dc1d00503005ce11900002a0c1191e7000051e31600000a" +
        "041091e5000051e31300000a54c09fe500e09ce501e08ee201004ee2070000e2000260e000028ce0100080e20620c0e5" +
        "b224dbe1b420c0e13a30a0e3082080e204c091e404c082e4013053e2fbffff1a00e080e50cc09fe500e08ce5180094e5" +
        "0e50bde8522a0aea40096600");

    private DiyPokemonNuzlocke3ds() { }

    static void patch(byte[] code) throws IOException {
        DiyPokemonLevelCap3ds.require(DiyPokemonLevelCap3ds.word(code, HOOK) == 0xE5940018,
            "Unexpected Omega Ruby battle-result instruction");
        DiyPokemonLevelCap3ds.requireBlank(code, ROUTINE_AT, ROUTINE.length);
        DiyPokemonLevelCap3ds.requireBlank(code, SIGNATURE_AT, 4);
        System.arraycopy(ROUTINE, 0, code, ROUTINE_AT, ROUTINE.length);
        DiyPokemonLevelCap3ds.word(code, SIGNATURE_AT, SIGNATURE);
        DiyPokemonLevelCap3ds.word(code, HOOK, DiyPokemonLevelCap3ds.target(0xEA000000, HOOK, ROUTINE_AT));
    }

    static void patchBanner(byte[] field, byte[] crr, List<EncounterSet> encounters) throws IOException {
        int segment = DiyPokemonLevelCap3ds.word(field, 0xC8);
        int start = DiyPokemonLevelCap3ds.word(field, segment);
        int end = start + DiyPokemonLevelCap3ds.word(field, segment + 4);
        int at = (end + 15) & ~15;
        int length = BANNER.length + WILD_ZONES_SIZE;
        DiyPokemonLevelCap3ds.requireBlank(field, at, length);
        DiyPokemonLevelCap3ds.require(at + length <=
                DiyPokemonLevelCap3ds.word(field, 0xB0) + DiyPokemonLevelCap3ds.word(field, 0xB4),
            "Zone banner is outside the mapped executable segment");
        DiyPokemonLevelCap3ds.require(
            DiyPokemonLevelCap3ds.word(field, BANNER_HOOK) ==
                DiyPokemonLevelCap3ds.target(0xEB000000, BANNER_HOOK, BANNER_NAME_LOADER) &&
            DiyPokemonLevelCap3ds.word(field, ZONE_HOOK) == 0xE3500000,
            "Unexpected Omega Ruby zone banner code");

        byte[] oldModule = DiyPokemonLevelCap3ds.digest(field, 0, 0x80);
        System.arraycopy(BANNER, 0, field, at, BANNER.length);
        for (EncounterSet area : encounters) {
            if (area.offset >= 0 && area.offset < ZONES && !area.encounters.isEmpty()) {
                field[at + BANNER.length + area.offset / 8] |= (byte) (1 << (area.offset % 8));
            }
        }
        DiyPokemonLevelCap3ds.word(field, at + BANNER_RETURN,
            DiyPokemonLevelCap3ds.target(0xEA000000, at + BANNER_RETURN, BANNER_NAME_LOADER));
        DiyPokemonLevelCap3ds.word(field, at + ZONE_RETURN,
            DiyPokemonLevelCap3ds.target(0xEA000000, at + ZONE_RETURN, ZONE_HOOK + 4));
        DiyPokemonLevelCap3ds.word(field, BANNER_HOOK, DiyPokemonLevelCap3ds.target(0xEB000000, BANNER_HOOK, at));
        DiyPokemonLevelCap3ds.word(field, ZONE_HOOK, DiyPokemonLevelCap3ds.target(0xEA000000, ZONE_HOOK, at + ZONE_STUB));
        DiyPokemonLevelCap3ds.word(field, segment + 4, at + length - start);
        DiyPokemonLevelCap3ds.rehashCro(field);
        DiyPokemonLevelCap3ds.replaceCrrEntry(crr, oldModule, DiyPokemonLevelCap3ds.digest(field, 0, 0x80));
    }

    static void patchKalos(byte[] code) throws IOException {
        DiyPokemonLevelCap3ds.require(Y_ROUTINE_AT + Y_ROUTINE.length <= Y_SIGNATURE_AT &&
            Y_SIGNATURE_AT + 4 <= 0x3D014, "Pokémon Y Nuzlocke layout");
        System.arraycopy(Y_ROUTINE, 0, code, Y_ROUTINE_AT, Y_ROUTINE.length);
        DiyPokemonLevelCap3ds.word(code, Y_SIGNATURE_AT, SIGNATURE);
    }
}
