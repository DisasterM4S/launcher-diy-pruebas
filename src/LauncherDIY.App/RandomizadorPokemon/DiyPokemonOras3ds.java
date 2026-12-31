import com.dabomstew.pkrandom.pokemon.ItemList;
import com.dabomstew.pkrandom.pokemon.MegaEvolution;
import com.dabomstew.pkrandom.pokemon.Trainer;
import com.dabomstew.pkrandom.pokemon.TrainerPokemon;
import com.dabomstew.pkrandom.romhandlers.RomHandler;

import java.io.IOException;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;

// Omega Ruby extras: Rare Candies in every Poke Mart, higher shiny odds, item bans for random pools and
// six-Pokemon teams for leaders and main characters.
final class DiyPokemonOras3ds {
    static final int RARE_CANDY = 50;
    static final int HEART_SCALE = 93;
    static final String ITEM_DATA = "a/1/9/7";
    private static final int ARM_BASE = 0x100000;

    private DiyPokemonOras3ds() { }

    // ---- Random item pools ----------------------------------------------------------------------------

    // Mega Stones, the Red and Blue Orbs, every evolution item (stones and trade items), useless items, X items
    // and legendary-only items never come out of a random pool (field, shops, gifts, wild held items): Mega
    // Stones are given on purpose and evolutions can be simplified instead.
    static Set<Integer> bannedItems(RomHandler rom) {
        Set<Integer> banned = new LinkedHashSet<>(rom.getEvolutionItems());
        for (MegaEvolution mega : rom.getMegaEvolutions())
            if (mega.method == 1 && mega.argument > 0) banned.add(mega.argument);
        banned.add(534); // Red Orb
        banned.add(535); // Blue Orb
        banned.add(DiyPokemonVials3ds.ITEM); // Casteliacone: the Vial with "Viales curativos"
        for (int item : USELESS) banned.add(item);
        for (int item : BATTLE_X) banned.add(item);
        for (int item : SIGNATURE) banned.add(item);
        return banned;
    }

    // Nothing to do with them in Omega Ruby: mails, Mulch, Odd Keystone, Genesect's Drives, Poke Doll,
    // Fluffy Tail, Present orb (Regalosfera), Discount Coupon and the contest scarves.
    private static final int[] USELESS = {
        137, 138, 139, 140, 141, 142, 143, 144, 145, 146, 147, 148, // Mails
        95, 96, 97, 98, 652, 653, 654, 655,                         // Mulch
        111, 116, 117, 118, 119,                                    // Odd Keystone, Drives
        63, 64, 575, 699,                                           // Poke Doll, Fluffy Tail, Regalosfera, Coupon
        260, 261, 262, 263, 264,                                    // Contest scarves
    };
    // Battle items: X Attack and the rest, Dire Hit, Guard Spec. and Barrita Plus.
    private static final int[] BATTLE_X = { 54, 55, 56, 57, 58, 59, 60, 61, 62 };
    // Items for one legendary: Adamant, Lustrous and Griseous Orbs and Soul Dew. Arceus' Plates and the
    // single-species boosters (Lucky Punch, Thick Club, Light Ball...) stay in the pools.
    private static final int[] SIGNATURE = { 135, 136, 112, 225 };

    // Items lying on the ground (visible and hidden): no flutes, and of the berries only the five most useful,
    // each as likely as any other item. Other berries keep coming from shops, gifts and wild Pokemon.
    static final int[] GROUND_BERRIES = { 158, 157, 154, 149, 155 }; // Sitrus, Lum, Leppa, Chesto, Oran
    private static final int[] FLUTES = { 65, 66, 67, 68, 69 };

    // Generation 3 numbers its items on its own.
    private static final int[] GROUND_BERRIES_3 = { 142, 141, 138, 134, 139 };

    private static boolean offGround(int generation, int item) {
        if (generation > 3) return offGround(item);
        if (item >= 39 && item <= 43) return true; // Flutes
        if (item < 133 || item > 175) return false;
        for (int kept : GROUND_BERRIES_3) if (item == kept) return false;
        return true;
    }

    static boolean offGround(int item) {
        for (int flute : FLUTES) if (item == flute) return true;
        boolean berry = (item >= 149 && item <= 212) || (item >= 686 && item <= 688);
        if (!berry) return false;
        for (int kept : GROUND_BERRIES) if (item == kept) return false;
        return true;
    }

    static List<Integer> groundItems(RomHandler rom, List<Integer> field, long seed) {
        ItemList pool = rom.getAllowedItems().copy();
        int generation = rom.generationOfPokemon();
        for (int item = 0; item <= 720; item++) if (offGround(generation, item) && pool.isAllowed(item)) pool.banSingles(item);
        java.util.Random random = new java.util.Random(seed ^ 0x6265727279L);
        List<Integer> result = new java.util.ArrayList<>(field);
        for (int i = 0; i < result.size(); i++)
            if (offGround(generation, result.get(i))) result.set(i, pool.randomNonTM(random));
        return result;
    }

    // Every TM of the game: TM01-TM92, TM93-TM95 and TM96-TM100.
    static List<Integer> allTms() {
        List<Integer> machines = new java.util.ArrayList<>();
        for (int item = 328; item <= 419; item++) machines.add(item);
        for (int item = 618; item <= 620; item++) machines.add(item);
        for (int item = 690; item <= 694; item++) machines.add(item);
        return machines;
    }

    static boolean isTm(int item) {
        return (item >= 328 && item <= 419) || (item >= 618 && item <= 620) || (item >= 690 && item <= 694);
    }

    // A TM lies on the ground at most once, and never one that a townsperson always gives (Flash, Secret
    // Power): repeated ones become TMs found nowhere else.
    static List<Integer> uniqueGroundTms(List<Integer> field, Set<Integer> reserved, long seed) {
        Set<Integer> seen = new java.util.HashSet<>(reserved);
        List<Integer> unused = allTms();
        unused.removeAll(reserved);
        unused.removeAll(field);
        java.util.Collections.shuffle(unused, new java.util.Random(seed ^ 0x554E49544DL));
        List<Integer> result = new java.util.ArrayList<>(field);
        for (int i = 0; i < result.size(); i++) {
            int item = result.get(i);
            if (!isTm(item) || seen.add(item)) continue;
            int replacement = unused.isEmpty() ? 50 : unused.remove(unused.size() - 1); // Rare Candy if none is left
            if (isTm(replacement)) seen.add(replacement);
            result.set(i, replacement);
        }
        return result;
    }

    // Elite Four and Champion of the first League run (Sidney, Phoebe, Glacia, Drake, Steven).
    static final int[] LEAGUE_TRAINERS = { 553, 554, 555, 556, 557 };

    // Sidecar "<variant> - Liga.txt" for Launcher DIY:
    //   niveles <Sidney> <Phoebe> <Glacia> <Drake> <Steven>   (strongest Pokémon of each, in this variant)
    //   tienda <pointers> <sizes> <League list> <length> <8-badge list> <length>   (RAM addresses)
    static void writeLeagueSidecar(RomHandler rom, String destination, int[] trainers) throws IOException {
        Map<Integer, Integer> levels = new HashMap<>();
        for (Trainer trainer : rom.getTrainers()) {
            int level = 0;
            for (TrainerPokemon pokemon : trainer.pokemon) level = Math.max(level, pokemon.level);
            levels.put(trainer.index, level);
        }
        StringBuilder text = new StringBuilder("niveles");
        for (int index : trainers) {
            Integer level = levels.get(index);
            require(level != null && level > 0, "League trainer " + index + " not found");
            text.append(' ').append(level);
        }
        text.append("\ntienda");
        for (int value : leagueShop) text.append(' ').append(value);
        text.append('\n');
        java.io.File rom3ds = new java.io.File(destination);
        String name = rom3ds.getName();
        int dot = name.lastIndexOf('.');
        java.nio.file.Files.write(new java.io.File(rom3ds.getParentFile(), (dot > 0 ? name.substring(0, dot) : name) + " - Liga.txt").toPath(),
            text.toString().getBytes(java.nio.charset.StandardCharsets.US_ASCII));
    }

    static ItemList ban(ItemList list, Set<Integer> banned) {
        ItemList copy = list.copy();
        for (int item : banned) copy.banSingles(item);
        return copy;
    }

    // ---- Poke Mart Rare Candies -----------------------------------------------------------------------

    // Badge-tier lists of the main Poke Mart counter (0 to 8 badges) and the one-item list after them.
    // Tiers 5 to 8 are identical, so they share one array and the space saved fits a Rare Candy in every tier.
    private static final int[][] TIERS_START = { { 4, 17, 18 }, { 4, 3, 17, 26, 18, 22, 21, 19, 20, 79 } };
    private static final byte[] TIER_SIZES = { 3, 10, 14, 17, 18, 19, 19, 19, 19, 1 };

    static void martRareCandies(byte[] code) throws IOException {
        martLists(code, true, false, false);
    }

    static final int FULL_RESTORE = 23;
    static final int MAX_ELIXIR = 41;
    static final int QUICK_BALL = 15;
    static final int QUICK_BALL_BADGES = 3;
    // League shop (Launcher DIY): RAM addresses of the tier pointer table and sizes, of the League list and its
    // length, and of the 8-badge list and its length.
    static int[] leagueShop;

    // Main Poke Mart counter lists: with rareCandy every badge tier also sells Rare Candies; with league no tier
    // sells Full Restores or Max Elixirs and an extra list (the 8-badge one plus both) follows them, for Launcher DIY to
    // show at the Pokémon League (leagueShop); with quickBall every tier from the third badge on sells Quick Balls.
    static void martLists(byte[] code, boolean rareCandy, boolean league, boolean quickBall) throws IOException {
        int sizes = find(code, TIER_SIZES, 0);
        require(sizes >= 0, "Poke Mart tier sizes not found");
        byte[] head = new byte[(TIERS_START[0].length + TIERS_START[1].length) * 2];
        int at = 0;
        for (int[] tier : TIERS_START) for (int item : tier) { head[at] = (byte) item; head[at + 1] = (byte) (item >> 8); at += 2; }
        int arrays = find(code, head, 0);
        require(arrays >= 0, "Poke Mart lists not found");
        int pointers = find(code, le(ARM_BASE + arrays), 0);
        require(pointers >= 0, "Poke Mart pointer table not found");

        rewriteTiers(code, sizes, pointers, arrays, TIER_SIZES, rareCandy, league, quickBall);
    }

    // Pokémon Y: the Mart code loads the tier sizes and, right after, the tier pointer table from one literal
    // pool. Both are found from the sizes, so the lists can be rewritten even after the shop randomizer.
    static void martRareCandiesKalos(byte[] code) throws IOException {
        martListsKalos(code, true, false, false);
    }

    // Pokémon Y counterpart of martLists.
    static void martListsKalos(byte[] code, boolean rareCandy, boolean league, boolean quickBall) throws IOException {
        byte[] tierSizes = DiyPokemonKalos3ds.MART_TIER_SIZES;
        int sizes = find(code, tierSizes, 0);
        require(sizes >= 0 && find(code, tierSizes, sizes + 1) < 0, "Poke Mart tier sizes not found once");
        int literal = find(code, le(ARM_BASE + sizes), 0);
        require(literal >= 0 && literal % 4 == 0 && find(code, le(ARM_BASE + sizes), literal + 1) < 0,
            "Poke Mart tier sizes are not referenced once");
        int pointers = word(code, literal + 4) - ARM_BASE;
        require(pointers > 0 && pointers + tierSizes.length * 4 <= code.length, "Poke Mart pointer table not found");
        int arrays = word(code, pointers) - ARM_BASE;
        rewriteTiers(code, sizes, pointers, arrays, tierSizes, rareCandy, league, quickBall);
    }

    private static void rewriteTiers(byte[] code, int sizes, int pointers, int arrays, byte[] tierSizes,
            boolean rareCandy, boolean league, boolean quickBall) throws IOException {
        List<int[]> tiers = new ArrayList<>();
        int total = 0;
        for (int tier = 0; tier < tierSizes.length; tier++) {
            int pointer = word(code, pointers + tier * 4) - ARM_BASE;
            require(pointer == arrays + total * 2 && code[sizes + tier] == tierSizes[tier], "Unexpected Poke Mart layout");
            int[] items = new int[tierSizes[tier]];
            for (int i = 0; i < items.length; i++) items[i] = half(code, pointer + i * 2);
            tiers.add(items);
            total += items.length;
        }
        int capacity = total * 2;

        int write = arrays;
        Map<String, Integer> written = new HashMap<>();
        for (int tier = 0; tier < tiers.size(); tier++) {
            int[] items = tiers.get(tier);
            boolean main = tier < 9;
            int[] list = items;
            if (main && league) list = java.util.Arrays.stream(list).filter(item -> item != FULL_RESTORE && item != MAX_ELIXIR).toArray();
            if (main && quickBall && tier >= QUICK_BALL_BADGES && !contains(list, QUICK_BALL)) list = afterBalls(list, QUICK_BALL);
            if (main && rareCandy && !contains(list, RARE_CANDY)) {
                list = java.util.Arrays.copyOf(list, list.length + 1);
                list[list.length - 1] = RARE_CANDY;
            }
            String key = java.util.Arrays.toString(list);
            Integer shared = written.get(key);
            int location = shared != null ? shared : write;
            if (shared == null) {
                require(write + list.length * 2 <= arrays + capacity, "Poke Mart lists do not fit");
                for (int i = 0; i < list.length; i++) { code[write + i * 2] = (byte) list[i]; code[write + i * 2 + 1] = (byte) (list[i] >> 8); }
                written.put(key, write);
                write += list.length * 2;
            }
            putWord(code, pointers + tier * 4, ARM_BASE + location);
            code[sizes + tier] = (byte) list.length;
        }
        if (league) write = leagueList(code, pointers, sizes, arrays, capacity, write);
        for (int i = write; i < arrays + capacity; i++) code[i] = 0;
    }

    // The list with one more item right after its last Poké Ball (items 1 to 16), or first when it sells none.
    private static int[] afterBalls(int[] list, int item) {
        int at = 0;
        for (int i = 0; i < list.length; i++) if (list[i] >= 1 && list[i] <= 16) at = i + 1;
        int[] longer = new int[list.length + 1];
        System.arraycopy(list, 0, longer, 0, at);
        longer[at] = item;
        System.arraycopy(list, at, longer, at + 1, list.length - at);
        return longer;
    }

    // The 8-badge list plus Full Restore (right after Max Potion, as in the original lists) and Max Elixir, written at write;
    // sets leagueShop and returns the new write position.
    private static int leagueList(byte[] code, int pointers, int sizes, int arrays, int capacity, int write) throws IOException {
        int[] eight = new int[code[sizes + 8]];
        int eightAt = word(code, pointers + 8 * 4) - ARM_BASE;
        for (int i = 0; i < eight.length; i++) eight[i] = half(code, eightAt + i * 2);
        List<Integer> list = new ArrayList<>();
        for (int item : eight) {
            list.add(item);
            if (item == 24) list.add(FULL_RESTORE);
        }
        if (!list.contains(FULL_RESTORE)) list.add(FULL_RESTORE);
        list.remove(Integer.valueOf(MAX_ELIXIR));
        list.add(list.indexOf(FULL_RESTORE) + 1, MAX_ELIXIR);
        require(write + list.size() * 2 <= arrays + capacity, "League list does not fit");
        for (int i = 0; i < list.size(); i++) { code[write + i * 2] = (byte) (int) list.get(i); code[write + i * 2 + 1] = (byte) (list.get(i) >> 8); }
        leagueShop = new int[] { ARM_BASE + pointers, ARM_BASE + sizes, ARM_BASE + write, list.size(), ARM_BASE + eightAt, eight.length };
        return write + list.size() * 2;
    }

    // Rare Candies cost nothing to buy (and are worth nothing when sold). items is the raw item data GARC,
    // edited in place like the permadeath patch does.
    static void freeRareCandies(byte[] items) throws IOException {
        rareCandyPrice(items, 0);
    }

    // Price in units of 10 ₽, as stored in the item data.
    static void rareCandyPrice(byte[] items, int price) throws IOException {
        itemPrice(items, RARE_CANDY, price);
    }

    // Start of the 36-byte record of an item in the item data GARC.
    static int itemRecord(byte[] items, int item) throws IOException {
        final int fatOffset = 0x1C, bytes = 4;
        int fileTable = fatOffset + word(items, fatOffset + bytes) + 12;
        int data = word(items, 16);
        int record = fileTable + word(items, fatOffset + 12 + bytes * item);
        require(word(items, record) == 1 && word(items, record + 12) == 36, "Unexpected item record " + item);
        return data + word(items, record + bytes);
    }

    static void itemPrice(byte[] items, int item, int price) throws IOException {
        int offset = itemRecord(items, item);
        items[offset] = (byte) price;
        items[offset + 1] = (byte) (price >> 8);
    }

    // ---- Shiny odds -----------------------------------------------------------------------------------

    // The PID generator rolls ldrb r0, [r4, #0x23] times (1, 3 with the Shiny Charm, more for the Masuda method
    // or chains). A branch to the cave makes that at least 4 rolls: about 1/1024, and boosts still add up.
    private static final byte[] REROLL_LOOP = { 0x01, 0x50, (byte) 0x85, (byte) 0xE2, 0x05, 0x00, 0x50, (byte) 0xE1,
        (byte) 0xDE, (byte) 0xFF, (byte) 0xFF, (byte) 0xCA };
    static final int SHINY_AT = 0x479F00;
    static final int SHINY_END = SHINY_AT + 16;

    static void shinyRate(byte[] code) throws IOException {
        shinyRate(code, SHINY_AT);
    }

    static void shinyRate(byte[] code, int cave) throws IOException {
        // The loop tail is common; the PID generator's is the one that reloads the count from [r4, #0x23].
        int load = -1;
        for (int loop = find(code, REROLL_LOOP, 4); loop > 0; loop = find(code, REROLL_LOOP, loop + 1)) {
            if (word(code, loop - 4) != 0xE5D40023) continue;
            require(load < 0, "Shiny reroll loop is ambiguous");
            load = loop - 4;
        }
        require(load > 0, "Shiny reroll loop not found");
        for (int i = 0; i < 16; i++) require(code[cave + i] == 0, "Shiny cave in use");
        putWord(code, cave, 0xE5D40023);      // ldrb r0, [r4, #0x23]
        putWord(code, cave + 4, 0xE3500004);  // cmp r0, #4
        putWord(code, cave + 8, 0x33A00004);  // movlo r0, #4
        putWord(code, cave + 12, 0xE12FFF1E); // bx lr
        putWord(code, load, 0xEB000000 | (((cave - (load + 8)) >> 2) & 0xFFFFFF)); // bl cave
    }

    // ---- Quantity of free items ---------------------------------------------------------------------------

    // The Poke Mart allows money / price units (then at most 99 and the bag room); a free item divides by
    // zero, which gives 0 and leaves the selector at 1. The three divisions after reading the money go
    // through a cave that answers 99 for a price of 0.
    static final int QUANTITY_AT = SHINY_END;
    static final int QUANTITY_END = QUANTITY_AT + 16;
    private static final byte[] MONEY_FUNCTION = { 0x10, 0x40, 0x2D, (byte) 0xE9, (byte) 0xA4, 0x02, (byte) 0xD0,
        (byte) 0xE5, 0x05, 0x00, 0x50, (byte) 0xE3 };

    static void freeItemQuantity(byte[] code) throws IOException {
        int money = find(code, MONEY_FUNCTION, 0);
        require(money > 0 && find(code, MONEY_FUNCTION, money + 4) < 0, "Poke Mart money function not found");
        int division = -1;
        List<Integer> sites = new ArrayList<>();
        for (int at = 0; at + 4 <= code.length; at += 4) {
            if (!isBl(code, at) || blTarget(code, at) != money) continue;
            for (int next = at + 4; next <= at + 12; next += 4) {
                if (!isBl(code, next)) continue;
                int target = blTarget(code, next);
                require(division < 0 || division == target, "Poke Mart divisions differ");
                division = target;
                sites.add(next);
                break;
            }
        }
        require(sites.size() == 3 && word(code, division) == 0xE1903001, "Poke Mart divisions not found (" + sites.size() + ")");
        for (int i = 0; i < 16; i++) require(code[QUANTITY_AT + i] == 0, "Quantity cave in use");
        putWord(code, QUANTITY_AT, 0xE3510000);      // cmp r1, #0
        putWord(code, QUANTITY_AT + 4, 0x03A00063);  // moveq r0, #99
        putWord(code, QUANTITY_AT + 8, 0x012FFF1E);  // bxeq lr
        putWord(code, QUANTITY_AT + 12, 0xEA000000 | (((division - (QUANTITY_AT + 20)) >> 2) & 0xFFFFFF)); // b division
        for (int site : sites) putWord(code, site, 0xEB000000 | (((QUANTITY_AT - (site + 8)) >> 2) & 0xFFFFFF));
    }

    private static boolean isBl(byte[] code, int at) {
        return (word(code, at) & 0xFF000000) == 0xEB000000;
    }

    private static int blTarget(byte[] code, int at) {
        int offset = word(code, at) << 8 >> 8;
        return at + 8 + offset * 4;
    }

    // ---- Six Pokemon for leaders and main characters --------------------------------------------------

    private static final int STEVEN_PARTNER_ID = 680;
    private static final int EARLY_LEVEL = 14; // Roxanne's ace: battles up to the first gym.
    private static final int EARLY_TEAM = 4;
    private static final int SECOND_GYM_TEAM = 5;
    private static final int FULL_TEAM = 6;

    // ZX adds copies to every boss and important trainer (up to six, three in multi battles) before
    // randomizing. This trims each team to its target: four up to the first gym, six afterwards; partners
    // and multi battles keep what ZX allows.
    static void trimTeams(List<Trainer> trainers, Map<Integer, Integer> originalSize, Map<Integer, Integer> originalLevel) {
        trimTeams(trainers, originalSize, originalLevel, false);
    }

    // Pokémon Y: up to Viola's level (12) four Pokémon, then five until Grant's (25), six afterwards. Its
    // first rival battle already comes after the first gym, so it follows the same rule.
    private static final int KALOS_EARLY_LEVEL = 12;
    private static final int KALOS_SECOND_GYM_LEVEL = 25;

    static void trimTeams(List<Trainer> trainers, Map<Integer, Integer> originalSize, Map<Integer, Integer> originalLevel,
                          boolean kalos) {
        for (Trainer trainer : trainers) {
            Integer before = originalSize.get(trainer.index);
            if (before == null || !main(trainer)) continue;
            if (trainer.pokemon.size() <= before) continue;
            int target;
            int level = originalLevel.getOrDefault(trainer.index, 100);
            if (kalos) {
                if (trainer.tag.startsWith("GYM1-") || level <= KALOS_EARLY_LEVEL) target = Math.max(before, EARLY_TEAM);
                else if (trainer.tag.startsWith("GYM2-") || level < KALOS_SECOND_GYM_LEVEL) target = Math.max(before, SECOND_GYM_TEAM);
                else target = FULL_TEAM;
            }
            // The first rival battle (one Pokemon against your starter) and Steven as partner stay as they are.
            else if (trainer.index == STEVEN_PARTNER_ID || trainer.tag.startsWith("RIVAL1-")) target = before;
            else if (trainer.tag.startsWith("GYM2-")) target = SECOND_GYM_TEAM;
            else if (isEarly(trainer, level)) target = Math.max(before, EARLY_TEAM);
            else target = FULL_TEAM;
            while (trainer.pokemon.size() > target) removeCopy(trainer.pokemon);
        }
    }

    static boolean main(Trainer trainer) {
        return trainer.tag != null && (trainer.isBoss() || trainer.isImportant());
    }

    private static boolean isEarly(Trainer trainer, int level) {
        String tag = trainer.tag == null ? "" : trainer.tag;
        return tag.startsWith("GYM1-") || level <= EARLY_LEVEL;
    }

    // The copies are clones of the lowest-level Pokemon; drop the last one of those.
    static void removeCopy(List<TrainerPokemon> team) {
        int lowest = Integer.MAX_VALUE, index = team.size() - 1;
        for (TrainerPokemon pokemon : team) lowest = Math.min(lowest, pokemon.level);
        for (int i = team.size() - 1; i >= 0; i--)
            if (team.get(i).level == lowest) { index = i; break; }
        team.remove(index);
    }

    // ---- Helpers --------------------------------------------------------------------------------------

    private static boolean contains(int[] items, int item) {
        for (int value : items) if (value == item) return true;
        return false;
    }

    private static byte[] le(int value) {
        return new byte[] { (byte) value, (byte) (value >> 8), (byte) (value >> 16), (byte) (value >> 24) };
    }

    // The TM seller of the Slateport Market (TM01, TM73, TM76, TM100) is skipped by the shop randomizer like every
    // TM shop: it sells four random TMs instead, different from each other and in TM order.
    private static final int[] SLATEPORT_TMS = { 328, 400, 403, 694 };

    static int[] slateportTms(byte[] code, long seed) throws IOException {
        return slateportTms(code, seed, java.util.Collections.<Integer>emptySet());
    }

    // The four TMs are chosen among those not found on the ground or given by townspeople, when enough remain.
    static int[] slateportTms(byte[] code, long seed, Set<Integer> taken) throws IOException {
        byte[] pattern = new byte[SLATEPORT_TMS.length * 2];
        for (int i = 0; i < SLATEPORT_TMS.length; i++) {
            pattern[i * 2] = (byte) SLATEPORT_TMS[i];
            pattern[i * 2 + 1] = (byte) (SLATEPORT_TMS[i] >> 8);
        }
        int at = find(code, pattern, 0);
        require(at >= 0 && find(code, pattern, at + 1) < 0, "Slateport TM shop not found once");
        List<Integer> machines = allTms();
        java.util.Collections.shuffle(machines, new java.util.Random(seed ^ 0x534C4154L));
        List<Integer> fresh = new ArrayList<>(machines);
        fresh.removeAll(taken);
        if (fresh.size() >= SLATEPORT_TMS.length) machines = fresh;
        int[] chosen = new int[SLATEPORT_TMS.length];
        for (int i = 0; i < chosen.length; i++) chosen[i] = machines.get(i);
        java.util.Arrays.sort(chosen); // Item numbers follow the TM order.
        for (int i = 0; i < chosen.length; i++) {
            code[at + i * 2] = (byte) chosen[i];
            code[at + i * 2 + 1] = (byte) (chosen[i] >> 8);
        }
        return chosen;
    }

    // The other TM shops, also skipped by the shop randomizer: Mauville (TM09, 40, 42, 47, 57, 78, 82, 98) and the two
    // TM clerks of the Lilycove Department Store (TM38, 25, 14, 52, 71, 15, 68 and TM17, 20, 33, 16). Code file
    // offsets of each list and their original items.
    static final int[] TM_SHOP_AT = { 0x47AB90, 0x47ABD6, 0x47ABE4 };
    static final int[][] TM_SHOP_ITEMS = {
        { 336, 367, 369, 374, 384, 405, 409, 692 },
        { 365, 352, 341, 379, 398, 342, 395 },
        { 344, 347, 360, 343 },
    };

    // Each shop keeps its size and gets TMs nobody else gives (ground, townspeople, Slateport), when enough remain,
    // never the kept ones (Flash and Secret Power, given as usual). Returns the TMs placed, shop by shop.
    static int[] tmShops(byte[] code, long seed, Set<Integer> taken) throws IOException {
        int needed = 0;
        for (int shop = 0; shop < TM_SHOP_AT.length; shop++) {
            for (int i = 0; i < TM_SHOP_ITEMS[shop].length; i++)
                require(half(code, TM_SHOP_AT[shop] + i * 2) == TM_SHOP_ITEMS[shop][i], "Unexpected Omega Ruby TM shop");
            needed += TM_SHOP_ITEMS[shop].length;
        }
        List<Integer> machines = allTms();
        machines.removeAll(DiyPokemonGiftItems3ds.keptTms());
        java.util.Collections.shuffle(machines, new java.util.Random(seed ^ 0x4F544D53L));
        List<Integer> fresh = new ArrayList<>(machines);
        fresh.removeAll(taken);
        if (fresh.size() >= needed) machines = fresh;
        int[] placed = new int[needed];
        int next = 0;
        for (int shop = 0; shop < TM_SHOP_AT.length; shop++) {
            int[] chosen = new int[TM_SHOP_ITEMS[shop].length];
            for (int i = 0; i < chosen.length; i++) chosen[i] = machines.get(next + i);
            java.util.Arrays.sort(chosen); // Item numbers follow the TM order.
            for (int i = 0; i < chosen.length; i++) {
                code[TM_SHOP_AT[shop] + i * 2] = (byte) chosen[i];
                code[TM_SHOP_AT[shop] + i * 2 + 1] = (byte) (chosen[i] >> 8);
                placed[next + i] = chosen[i];
            }
            next += chosen.length;
        }
        return placed;
    }

    // ---- Forgetting HMs -----------------------------------------------------------------------------------

    // The move-forget screen (TMs, level-ups outside battle, evolutions) and the two battle prompts ask whether
    // the chosen move is an HM and refuse it unless the Move Deleter opened them. Each refusal ("beq" to the
    // path of an ordinary move) becomes an unconditional branch to that same path.
    static final String MOVE_FORGET_FILE = "DllWazaOboe.cro";
    private static final int FORGET_SCREEN = 0x4104;
    private static final int[] FORGET_BATTLE = { 0x97C58, 0x9F69C };

    static void forgetHms(byte[] screen, byte[] battle, byte[] crr) throws IOException {
        forgetHms(screen, battle, crr, FORGET_SCREEN, FORGET_BATTLE);
    }

    static void forgetHms(byte[] screen, byte[] battle, byte[] crr, int screenSite, int[] battleSites) throws IOException {
        alwaysForget(screen, crr, 0x0A000002, screenSite);
        alwaysForget(battle, crr, 0x0A00000E, battleSites);
    }

    private static void alwaysForget(byte[] cro, byte[] crr, int expected, int... sites) throws IOException {
        for (int at : sites) require(word(cro, at) == expected, "Unexpected HM forget check");
        byte[] oldModule = DiyPokemonLevelCap3ds.digest(cro, 0, 0x80);
        for (int at : sites) putWord(cro, at, (expected & 0x00FFFFFF) | 0xEA000000);
        DiyPokemonLevelCap3ds.rehashCro(cro);
        DiyPokemonLevelCap3ds.replaceCrrEntry(crr, oldModule, DiyPokemonLevelCap3ds.digest(cro, 0, 0x80));
    }

    // ---- Fast eggs ----------------------------------------------------------------------------------------

    // Every Egg hatches in 100 steps (50 with Flame Body or Magma Armor in the party, as in the game). Each step
    // DllField adds 0x100 to the egg step counter and only takes a cycle off every Egg once it passes 0x10000
    // (257 steps); comparing with 0xFF takes one cycle per step, and every species starts its Egg at 100 cycles.
    static final String PERSONAL = "a/1/9/5";
    static final int EGG_STEPS = 100;
    private static final int EGG_CYCLE_CHECK = 0x22D7C;
    private static final int PERSONAL_SIZE = 0x50;
    private static final int HATCH_CYCLES = 0x13;

    static void fastEggs(byte[] field, byte[] crr, com.dabomstew.pkrandom.ctr.GARCArchive personal) throws IOException {
        fastEggs(field, crr, personal, EGG_CYCLE_CHECK);
    }

    static void fastEggs(byte[] field, byte[] crr, com.dabomstew.pkrandom.ctr.GARCArchive personal, int check) throws IOException {
        require(word(field, check) == 0xE3510801, "Unexpected egg cycle check"); // cmp r1, #0x10000
        byte[] oldModule = DiyPokemonLevelCap3ds.digest(field, 0, 0x80);
        putWord(field, check, 0xE35100FF); // cmp r1, #0xFF
        DiyPokemonLevelCap3ds.rehashCro(field);
        DiyPokemonLevelCap3ds.replaceCrrEntry(crr, oldModule, DiyPokemonLevelCap3ds.digest(field, 0, 0x80));

        // One file per species and form, then every entry together.
        int combined = personal.files.size() - 1;
        byte[] all = personal.getFile(combined).clone();
        // 0x50 bytes per entry in Omega Ruby, 0x40 in X and Y.
        int size = all.length / combined;
        require((size == PERSONAL_SIZE || size == 0x40) && all.length == combined * size, "Unexpected personal table");
        for (int i = 0; i < combined; i++) {
            byte[] entry = personal.getFile(i).clone();
            require(entry.length == size, "Unexpected personal entry");
            entry[HATCH_CYCLES] = (byte) EGG_STEPS;
            all[i * size + HATCH_CYCLES] = (byte) EGG_STEPS;
            personal.setFile(i, entry);
        }
        personal.setFile(combined, all);
    }

    static int find(byte[] data, byte[] pattern, int from) {
        outer:
        for (int i = Math.max(0, from); i <= data.length - pattern.length; i++) {
            for (int j = 0; j < pattern.length; j++) if (data[i + j] != pattern[j]) continue outer;
            return i;
        }
        return -1;
    }

    private static int half(byte[] data, int at) {
        return (data[at] & 0xFF) | (data[at + 1] & 0xFF) << 8;
    }

    private static int word(byte[] data, int at) {
        return (data[at] & 0xFF) | (data[at + 1] & 0xFF) << 8 | (data[at + 2] & 0xFF) << 16 | (data[at + 3] & 0xFF) << 24;
    }

    private static void putWord(byte[] data, int at, int value) {
        data[at] = (byte) value;
        data[at + 1] = (byte) (value >> 8);
        data[at + 2] = (byte) (value >> 16);
        data[at + 3] = (byte) (value >> 24);
    }

    private static void require(boolean condition, String message) throws IOException {
        if (!condition) throw new IOException(message);
    }
}
