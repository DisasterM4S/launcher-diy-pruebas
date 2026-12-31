import com.dabomstew.pkrandom.ctr.GARCArchive;
import pptxt.N3DSTxtHandler;

import java.io.File;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.List;

// "Viales curativos" (Omega Ruby): the Casteliacone, which nobody can get in Hoenn, becomes the Vial. The player
// starts with two in the Medicine pocket. Used from the bag on a Pokémon that needs it, the game itself restores its
// HP, status and PP (as a Full Restore plus a Max Elixir) and spends one; Launcher DIY sees the count drop and heals
// the rest of the party in RAM, and refills the Vials whenever the "healed at a Pokémon Center" record grows.
final class DiyPokemonVials3ds {
    static final int ITEM = 591;
    static final int CHARGES = 2;

    // Casteliacone in Omega Ruby (a/1/9/7) and the Vial: price 0, no battle use, every status (0x10), full HP
    // (0x15 bit 4, 0x1D = 0xFF) and full PP of every move (0x15 bit 2, 0x1E = 0x7F). The whole-party flag (0x11 = 2,
    // as in the Sacred Ash) is not used: that path only accepts the item when someone has a status or has fainted.
    private static final byte[] ORIGINAL = DiyPokemonLevelCap3ds.hex(
        "0a00000000001e009f4001020100001e3f00000000000000000000000000000000000000");
    private static final byte[] VIAL = DiyPokemonLevelCap3ds.hex(
        "0000000000001e009f0001000100001e3f000000000600000000000000ff7f0000000000");

    // Pokémon Y (a/2/2/0): the same record except byte 0x0F, which the Vial keeps.
    private static final byte[] Y_ORIGINAL = DiyPokemonLevelCap3ds.hex(
        "0a00000000001e009f4001020100001c3f00000000000000000000000000000000000000");
    private static final byte[] Y_VIAL = DiyPokemonLevelCap3ds.hex(
        "0000000000001e009f0001000100001c3f000000000600000000000000ff7f0000000000");

    // Item names (with number branch, singular, plural, with article) and descriptions; in Pokémon Y, files 95-99.
    private static final int NAME_BRANCH = 113, NAME = 114, NAME_PLURAL = 115, NAME_ARTICLE = 116, DESCRIPTION = 117;
    private static final int KALOS_NAMES = 95 - NAME_BRANCH;
    private static final int ORAS = 1, XY = 0;

    private DiyPokemonVials3ds() { }

    static void patchItem(byte[] items) throws IOException {
        patchItem(items, false);
    }

    static void patchItem(byte[] items, boolean kalos) throws IOException {
        byte[] original = kalos ? Y_ORIGINAL : ORIGINAL, vial = kalos ? Y_VIAL : VIAL;
        int offset = DiyPokemonOras3ds.itemRecord(items, ITEM);
        for (int i = 0; i < original.length; i++)
            if (items[offset + i] != original[i]) throw new IOException("Unexpected Casteliacone record");
        System.arraycopy(vial, 0, items, offset, vial.length);
    }

    static void patchText(GARCArchive spanish, GARCArchive english) throws IOException {
        patchText(spanish, english, false);
    }

    static void patchText(GARCArchive spanish, GARCArchive english, boolean kalos) throws IOException {
        set(kalos, spanish, NAME_BRANCH, ITEM, "Porcehelado[VAR NUMBRNCH(00FE,0100)]s", "Vial[VAR NUMBRNCH(00FE,0200)]es");
        set(kalos, spanish, NAME, ITEM, "Porcehelado", "Vial");
        set(kalos, spanish, NAME_PLURAL, ITEM, "Porcehelados", "Viales");
        set(kalos, spanish, NAME_ARTICLE, ITEM, "Porcehelado", "Vial");
        set(kalos, spanish, DESCRIPTION, ITEM, null,
            "Cura PS, estado y PP de todo el equipo.\\nÚsalo en un Pokémon que lo necesite. Sus\\n2 cargas se recargan en un Centro Pokémon.");
        set(kalos, english, NAME_BRANCH, ITEM, "Casteliacone[VAR NUMBRNCH(00FE,0100)]s", "Vial[VAR NUMBRNCH(00FE,0100)]s");
        set(kalos, english, NAME, ITEM, "Casteliacone", "Vial");
        set(kalos, english, NAME_PLURAL, ITEM, "Casteliacones", "Vials");
        set(kalos, english, NAME_ARTICLE, ITEM, "Casteliacone", "Vial");
        set(kalos, english, DESCRIPTION, ITEM, null,
            "Restores HP, status and PP of your whole\\nteam. Use it on a Pokémon that needs it.\\nIts 2 charges refill at a Pokémon Center.");
    }

    private static void set(boolean kalos, GARCArchive archive, int file, int line, String expected, String text)
        throws IOException {
        int language = kalos ? XY : ORAS;
        file += kalos ? KALOS_NAMES : 0;
        List<String> lines = N3DSTxtHandler.readTexts(archive.getFile(file), true, language);
        if (line >= lines.size() || (expected != null && !lines.get(line).equals(expected)))
            throw new IOException("Unexpected text " + file + "/" + line + ": " + (line < lines.size() ? lines.get(line) : "-"));
        lines.set(line, text);
        archive.setFile(file, N3DSTxtHandler.saveEntry(archive.getFile(file), lines, language));
    }

    static String sidecarPath(String destination) {
        File rom = new File(destination);
        String name = rom.getName();
        int dot = name.lastIndexOf('.');
        return new File(rom.getParentFile(), (dot > 0 ? name.substring(0, dot) : name) + " - Viales.txt").getPath();
    }

    static void writeSidecar(String destination) throws IOException {
        Files.write(new File(sidecarPath(destination)).toPath(),
            ("viales " + ITEM + " " + CHARGES + "\n").getBytes(StandardCharsets.US_ASCII));
    }
}
