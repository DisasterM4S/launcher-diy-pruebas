import com.dabomstew.pkrandom.ctr.GARCArchive;
import com.dabomstew.pkrandom.romhandlers.RomHandler;

import java.io.IOException;
import java.util.Arrays;
import java.util.List;

import pptxt.N3DSTxtHandler;

// Pokémon X and Pokémon Y (USA): the places where the Omega Ruby extras live in these editions. Their code only differs in
// seventeen words, none of them near a patch, so what the comments say of Pokémon Y holds for both.
// Every offset was found by the same instruction pattern as in Omega Ruby and is checked before patching.
final class DiyPokemonKalos3ds {
    private static final List<String> TITLES = Arrays.asList("0004000000055D00", "0004000000055E00");

    // Gym leaders in badge order: Viola, Grant, Korrina, Ramos, Clemont, Valerie, Olympia, Wulfric.
    static final int[] LEADER_IDS = {6, 76, 21, 22, 23, 24, 25, 26};
    // Strongest Pokémon of each leader, then the cap after the eighth badge.
    static final int[] CAPS = {12, 25, 32, 34, 37, 42, 48, 59, 100};
    // "Progresión más rápida": Viola's 12 becomes 16, Wulfric's 59 becomes 78, the Elite Four's 65 become 85 and
    // Diantha's 68 becomes 90, as in Omega Ruby; the postgame reaches 100.
    static final int[][] CURVE = {
        {1, 1}, {5, 5}, {10, 12}, {12, 16}, {25, 33}, {37, 50}, {48, 65}, {59, 78}, {65, 85}, {68, 90},
        {75, 98}, {80, 100},
    };

    // Poké Mart badge tiers (0 to 8 badges) and the unused one after them.
    static final byte[] MART_TIER_SIZES = {2, 11, 14, 17, 18, 19, 19, 19, 19, 1};
    static final String ITEM_DATA = "a/2/2/0";
    // Elite Four and Champion of the first League run (Malva, Siebold, Wikstrom, Drasna, Diantha).
    static final int[] LEAGUE_TRAINERS = { 269, 271, 187, 270, 276 };
    static final String PERSONAL = "a/2/1/8";
    // Zone scripts (LZ11 + AMX), same give(item, quantity, 1) helper as Omega Ruby.
    static final String ZONES = "a/0/1/2";
    // Rare Candies cost 10 ₽ (stored as price / 10): the Mart's own quantity selector then allows 99 at a time.
    static final int CANDY_PRICE = 1;

    // The level cap and the starting bag (up to three items: Rare Candies, Heart Scales and Vials) end before
    // 0x43BFF0; the shiny routine takes the last 16 bytes of the text segment, mapped up to 0x43C000.
    static final int SHINY_AT = 0x43BFF0;
    static final int SHINY_END = SHINY_AT + 16;

    static final int BATTLE_STYLE_GETTER = 0x3AF4FC;
    static final int EGG_CYCLE_CHECK = 0x2EB98;
    static final int FORGET_SCREEN = 0x1904;
    static final int[] FORGET_BATTLE = {0x8F948};

    // Korrina's Lucario on the Tower of Mastery (static 21): it fights at the player's side with its Mega Stone and then joins.
    static final int LUCARIO = 21, LUCARIO_SPECIES = 448;
    private static final int LUCARIO_TEXT = 285;

    // Once randomized, its scene speaks of the Pokémon that is really there.
    static void renameLucario(GARCArchive story, String name, boolean spanish) throws IOException {
        List<String> lines = N3DSTxtHandler.readTexts(story.getFile(LUCARIO_TEXT), true, 0);
        DiyPokemonLevelCap3ds.require(lines.size() == 30, "Unexpected Pokemon Y Tower of Mastery text");
        String[][] changes = spanish ? new String[][] {
            {"5", "¿Eh? ¿" + name + "?... ¿Qué te pasa?"},
            {"9", "Increíble... " + name + " siente más afinidad\\nhacia ti que conmigo... No sé cómo tomármelo."},
            {"10", "Está claro que tienes algo especial.\\n¡Venga, combate junto a " + name + "!"},
            {"11", "¡Yo también lucharé con el mío!\\c\\n¡Sí, será un combate cara a cara!\\n¡Los dos llevan su Megapiedra!"},
            {"12", "¡Por favor! ¡Echemos un combate cara a cara!\\n¡Los dos llevan su Megapiedra!"},
            {"13", "Me pregunto qué motiva a " + name + "...\\n¿La emoción de ganar?\\c\\n¿O quizá sea que desprendes buenas vibraciones\\ny se siente a gusto contigo?"},
            {"14", "¡Adelante!"},
            {"16", "Un combate entre dos megaevoluciones...\\n¡Y lo hemos dado todo! ¡Ha sido épico!\\c\\nEl vínculo que tienes con tus Pokémon te permitirá\\ndominar la megaevolución sin problemas. ¡Ya verás!"},
            {"18", "¡Por favor! ¡Haz que " + name + "\\nmegaevolucione!"},
            {"19", "¿Por qué no te llevas a " + name + " en tu viaje?\\n¡Parecéis formar una combinación explosiva!"},
            {"22", name + " te mira fijamente.\\n¿Quieres llevarlo contigo?"},
            {"23", "¿Quieres ponerle un mote a " + name + "?"},
            {"24", "¡Hala, si no puedes llevar a más Pokémon contigo!\\c\\nSi quieres llevarte a " + name + " más adelante,\\nven a decírmelo, ¿vale?"},
            {"25", "¿No? Jo, pues mira que hacíais buena pareja,\\n" + name + " y tú..."},
            {"27", name + " se ha enviado a una de tus cajas del PC."},
        } : new String[][] {
            {"5", "Hmm? " + name + ", what’s wrong?"},
            {"7", name + ", are you sure?\\c\\nYou want to battle alongside\\nthat Trainer?"},
            {"10", "Haha! Well, you must be something special!\\c\\nSo, whaddya say, Trainer? Will you and\\n" + name + " battle against me?"},
            {"11", "It will be nothing short of riveting.\\c\\nThey both have their Mega Stones in hand!\\nHow about we get this show on the road?"},
            {"12", "Oh, come on! Both are at the ready\\nwith their Mega Stones! Let’s battle!"},
            {"13", "I can feel " + name + "’s passion.\\nPerhaps it just doesn’t want to lose, but it may\\nbe that it’s on the same wavelength as you..."},
            {"14", "Ready?"},
            {"16", "What an explosive battle! I could tell that both\\nMega Evolutions didn’t hold anything back!\\c\\nWith strong bonds like that, you shouldn’t have any\\ntrouble triggering your Pokémon’s Mega Evolution!"},
            {"18", "I really want you to give " + name + "\\na chance to see what Mega Evolution is like!"},
            {"19", "I think it would be best if you took\\n" + name + " along with you on your journey.\\c\\nIt’s quite apparent that you two make\\na truly incredible team!"},
            {"22", name + " is staring intently at [VAR TRNAME(0000)].\\nWill you take it with you?"},
            {"23", "Give a nickname to " + name + "?"},
            {"24", "Wow! You sure do have a lot of\\nPokémon friends along with you!\\c\\nIf you want to take " + name + " on your\\njourney, come back when you have some room!"},
            {"27", name + " has been transferred to the PC Box!"},
        };
        // Its cry was the one of a Lucario («¡Riooo!»).
        for (int cry : new int[] {6, 8, 20, 21}) lines.set(cry, spanish ? "¡Grrr!" : "Grrr!");
        for (String[] change : changes) lines.set(Integer.parseInt(change[0]), change[1]);
        story.setFile(LUCARIO_TEXT, N3DSTxtHandler.saveEntry(story.getFile(LUCARIO_TEXT), lines, 0));
    }

    private DiyPokemonKalos3ds() { }

    static boolean is(RomHandler rom) {
        return rom.generationOfPokemon() == 6 && Arrays.asList("Pokemon X", "Pokemon Y").contains(rom.getROMName().trim());
    }

    // SS Link only opens Pokémon Y.
    static boolean supportsSsLink(RomHandler rom) {
        return is(rom) && rom.getROMName().trim().equals("Pokemon Y");
    }

    static boolean isTitle(String title) {
        return TITLES.contains(title);
    }

    // TM shops (secondary clerks): Shalour, Lumiose South Boulevard, Kiloude and Anistar, five TMs each. ZX leaves
    // them out of its shops, like the Slateport TM shop in Omega Ruby. Code file offsets of each list (two pairs
    // of adjacent lists) and their original items, in TM order.
    static final int[] TM_SHOP_AT = {0x43C9F8, 0x43CA02, 0x43CA26, 0x43CA30};
    static final int[][] TM_SHOP_ITEMS = {
        {355, 411, 347, 334, 364}, // Shalour: TM28, TM84, TM20, TM07, TM37
        {405, 403, 402, 338, 345}, // Lumiose South: TM78, TM76, TM75, TM11, TM18
        {377, 618, 395, 360, 343}, // Kiloude: TM50, TM93, TM68, TM33, TM16
        {341, 352, 365, 379, 342}, // Anistar: TM14, TM25, TM38, TM52, TM15
    };

    // Each shop gets five TMs nobody else gives (ground, townspeople, other shops), when enough remain, never the
    // kept ones (Flash and Rock Smash, given as usual). Returns the TMs placed, shop by shop.
    static int[] tmShops(byte[] code, long seed, java.util.Set<Integer> taken) throws IOException {
        for (int shop = 0; shop < TM_SHOP_AT.length; shop++)
            for (int i = 0; i < TM_SHOP_ITEMS[shop].length; i++)
                require(half(code, TM_SHOP_AT[shop] + i * 2) == TM_SHOP_ITEMS[shop][i], "Unexpected Pokemon Y TM shop");
        java.util.List<Integer> machines = DiyPokemonOras3ds.allTms();
        machines.removeAll(DiyPokemonGiftItems3ds.keptTms());
        java.util.Collections.shuffle(machines, new java.util.Random(seed ^ 0x4B544D53L));
        java.util.List<Integer> fresh = new java.util.ArrayList<>(machines);
        fresh.removeAll(taken);
        int needed = TM_SHOP_AT.length * 5;
        if (fresh.size() >= needed) machines = fresh;
        int[] placed = new int[needed];
        for (int shop = 0; shop < TM_SHOP_AT.length; shop++) {
            int[] chosen = new int[5];
            for (int i = 0; i < 5; i++) chosen[i] = machines.get(shop * 5 + i);
            java.util.Arrays.sort(chosen);
            for (int i = 0; i < 5; i++) {
                code[TM_SHOP_AT[shop] + i * 2] = (byte) chosen[i];
                code[TM_SHOP_AT[shop] + i * 2 + 1] = (byte) (chosen[i] >> 8);
                placed[shop * 5 + i] = chosen[i];
            }
        }
        return placed;
    }

    private static int half(byte[] data, int at) {
        return (data[at] & 0xFF) | (data[at + 1] & 0xFF) << 8;
    }

    static void require(boolean condition, String message) throws IOException {
        if (!condition) throw new IOException(message);
    }
}
