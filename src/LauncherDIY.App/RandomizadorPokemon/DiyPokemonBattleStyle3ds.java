import java.io.IOException;

// Omega Ruby reads the "Battle Style" option through a small config getter (bit 3, 1 = Set).
// Making it always return Set removes the switch prompt after knocking out a trainer's Pokemon.
final class DiyPokemonBattleStyle3ds {
    private static final int GETTER = 0x3EA080; // VA 0x4EA080
    private static final int[] ORIGINAL = {0xE5900004, 0xE1A00E00, 0xE1A00FA0, 0xE12FFF1E};

    private DiyPokemonBattleStyle3ds() { }

    static void patch(byte[] code) throws IOException {
        patch(code, GETTER);
    }

    // Pokémon Y has the same getter (DiyPokemonKalos3ds.BATTLE_STYLE_GETTER).
    static void patch(byte[] code, int getter) throws IOException {
        for (int i = 0; i < ORIGINAL.length; i++) {
            DiyPokemonLevelCap3ds.require(DiyPokemonLevelCap3ds.word(code, getter + 4 * i) == ORIGINAL[i],
                "Unexpected battle style getter");
        }
        DiyPokemonLevelCap3ds.word(code, getter, 0xE3A00001);     // mov r0, #1
        DiyPokemonLevelCap3ds.word(code, getter + 4, 0xE12FFF1E); // bx lr
    }
}
