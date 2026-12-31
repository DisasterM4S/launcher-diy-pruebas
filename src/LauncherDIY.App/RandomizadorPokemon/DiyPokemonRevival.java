import com.dabomstew.pkrandom.ctr.AMX;
import com.dabomstew.pkrandom.ctr.GARCArchive;
import com.dabomstew.pkrandom.newnds.NARCArchive;
import com.dabomstew.pkrandom.pokemon.ItemList;
import com.dabomstew.pkrandom.pokemon.PickupItem;
import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.pokemon.Shop;
import com.dabomstew.pkrandom.romhandlers.RomHandler;
import compressors.DSDecmp;

import java.io.IOException;
import java.lang.reflect.Field;
import java.lang.reflect.InvocationTargetException;
import java.lang.reflect.Method;
import java.util.ArrayList;
import java.util.List;
import java.util.Map;

// Nothing in a variant brings a fainted Pokémon back: Revive, Max Revive, Revival Herb and Sacred Ash are never drawn, and the
// places where the original game has them (ground, shops, Pickup, wild Pokémon, gifts and prizes) hold another medicine. The game
// is changed before it is randomized, so the options that move items around never see them.
final class DiyPokemonRevival {
    // By generation: the four items, or the two of the first one. Generations 1, 2 and 3 number their items on their own.
    private static final int[][] ITEMS = { null, { 53, 54 }, { 39, 40, 124, 156 }, { 24, 25, 33, 45 }, { 28, 29, 37, 44 } };
    // Hyper Potion, Max Potion, Energy Root and Max Potion.
    private static final int[][] INSTEAD = { null, { 18, 17 }, { 16, 15, 122, 15 }, { 21, 20, 31, 20 }, { 25, 24, 35, 24 } };
    // Shops already sell those: Lemonade, Moomoo Milk, Soda Pop, Fresh Water, and the potions if they had them all.
    private static final int[][] SOLD_INSTEAD = { null, { 62, 61, 60, 18, 17 }, { 48, 72, 47, 46, 16, 15 }, { 28, 29, 27, 26, 21, 20 },
        { 32, 33, 31, 30, 25, 24 } };

    private DiyPokemonRevival() { }

    private static int own(int generation) {
        return Math.min(generation, 4);
    }

    static boolean is(int generation, int item) {
        return instead(generation, item) != item;
    }

    // What lies where one of them was; any other item stays.
    static int instead(int generation, int item) {
        int[] items = ITEMS[own(generation)];
        for (int i = 0; i < items.length; i++) if (items[i] == item) return INSTEAD[own(generation)][i];
        return item;
    }

    static ItemList without(RomHandler rom, ItemList list) {
        ItemList copy = list.copy();
        copy.banSingles(ITEMS[own(rom.generationOfPokemon())]);
        return copy;
    }

    static List<Integer> without(RomHandler rom, List<Integer> list) {
        if (list == null) return null;
        List<Integer> kept = new ArrayList<>(list);
        kept.removeIf(item -> is(rom.generationOfPokemon(), item));
        return kept;
    }

    // How many it replaced: none in a game that has already been through here.
    static int apply(RomHandler rom) throws IOException {
        int generation = rom.generationOfPokemon();
        int ground = ground(rom, generation), pickup = generation > 2 ? pickup(rom, generation) : 0, held = held(rom, generation);
        int shops, gifts;
        if (generation == 1) {
            shops = marts((byte[])get(rom, "rom"));
            gifts = 0;
        } else if (generation == 2) {
            shops = martTable((byte[])get(rom, "rom"));
            gifts = giftsJohto((byte[])get(rom, "rom"));
        } else {
            shops = DiyPokemonBoundless.is(rom) ? boundlessShops(rom) : shops(rom, generation);
            if (generation == 4) shops += badgeShop((byte[])get(rom, "arm9"));
            gifts = generation == 3 ? giftsHoenn((byte[])get(rom, "rom")) : generation == 4 ? giftsSinnoh(rom, ((NARCArchive)get(rom, "scriptNarc")).files)
                : generation == 5 ? giftsUnova(((NARCArchive)get(rom, "scriptNarc")).files) : gifts3ds(rom, generation);
        }
        System.out.println("DIY revival items replaced: ground " + ground + ", shops " + shops + ", pickup " + pickup + ", held " + held +
            ", gifts " + gifts);
        return ground + pickup + held + shops + gifts;
    }

    private static int ground(RomHandler rom, int generation) {
        List<Integer> items = new ArrayList<>(rom.getRegularFieldItems());
        int changed = 0;
        for (int i = 0; i < items.size(); i++) {
            if (!is(generation, items.get(i))) continue;
            items.set(i, instead(generation, items.get(i)));
            changed++;
        }
        if (changed > 0) rom.setRegularFieldItems(items);
        return changed;
    }

    private static int pickup(RomHandler rom, int generation) {
        List<PickupItem> items = rom.getPickupItems();
        int changed = 0;
        for (PickupItem one : items) {
            if (!is(generation, one.item)) continue;
            one.item = instead(generation, one.item);
            changed++;
        }
        if (changed > 0) rom.setPickupItems(items);
        return changed;
    }

    private static int held(RomHandler rom, int generation) {
        int changed = 0;
        for (Pokemon species : rom.getPokemonInclFormes()) {
            if (species == null) continue;
            int before = changed;
            if (is(generation, species.guaranteedHeldItem)) changed++;
            if (is(generation, species.commonHeldItem)) changed++;
            if (is(generation, species.rareHeldItem)) changed++;
            if (is(generation, species.darkGrassHeldItem)) changed++;
            if (changed == before) continue;
            species.guaranteedHeldItem = instead(generation, species.guaranteedHeldItem);
            species.commonHeldItem = instead(generation, species.commonHeldItem);
            species.rareHeldItem = instead(generation, species.rareHeldItem);
            species.darkGrassHeldItem = instead(generation, species.darkGrassHeldItem);
        }
        return changed;
    }

    // ---- Shops

    // Changes the items of one counter without selling the same twice.
    private static int counter(int generation, List<Integer> items) {
        int changed = 0;
        for (int i = 0; i < items.size(); i++) {
            if (!is(generation, items.get(i))) continue;
            int chosen = instead(generation, items.get(i));
            for (int option : SOLD_INSTEAD[own(generation)])
                if (!items.contains(option)) {
                    chosen = option;
                    break;
                }
            items.set(i, chosen);
            changed++;
        }
        return changed;
    }

    // The randomizer leaves out the Poké Marts of every town: for a moment it sees them too.
    @SuppressWarnings("unchecked")
    private static int shops(RomHandler rom, int generation) throws IOException {
        Map<String, int[]> lists = (Map<String, int[]>)get(get(rom, "romEntry"), "arrayEntries");
        String[] names = { "SkipShops", "TMShops", "RegularShops" };
        int[][] before = new int[names.length][];
        for (int i = 0; i < names.length; i++) before[i] = lists.containsKey(names[i]) ? lists.put(names[i], new int[0]) : null;
        try {
            Map<Integer, Shop> shops = rom.getShopItems();
            int changed = 0;
            for (Shop shop : shops.values()) if (!DiyPokemonShops.seals(shop)) changed += counter(generation, shop.items);
            if (changed > 0) rom.setShopItems(shops);
            return changed;
        } finally {
            for (int i = 0; i < names.length; i++) if (before[i] != null) lists.put(names[i], before[i]);
        }
    }

    // Boundless Black 2: every list ends with 0xFFFF or with its file.
    private static int boundlessShops(RomHandler rom) throws IOException {
        int changed = 0;
        for (byte[] data : ((NARCArchive)get(rom, "shopNarc")).files) {
            List<Integer> items = new ArrayList<>();
            for (int at = 0; at + 2 <= data.length && half(data, at) != 0xFFFF; at += 2) items.add(half(data, at));
            int now = counter(5, items);
            if (now == 0) continue;
            for (int i = 0; i < items.size(); i++) half(data, i * 2, items.get(i));
            changed += now;
        }
        // It writes the whole file.
        if (changed > 0) rom.setShopItems(rom.getShopItems());
        return changed;
    }

    // Generation 4: the counter that grows with the badges is a table of item and badges.
    private static int badgeShop(byte[] arm9) throws IOException {
        int found = -1, changed = 0;
        for (int at = 0; at + 16 <= arm9.length; at += 2) {
            if (!match(arm9, at, 23, 6) || !match(arm9, at + 6, 3, 18, 1, 22, 1)) continue;
            if (found >= 0) throw new IOException("More than one table of the Poké Mart");
            found = at;
        }
        if (found < 0) throw new IOException("Table of the Poké Mart not found");
        if (is(4, half(arm9, found + 4))) {
            half(arm9, found + 4, SOLD_INSTEAD[4][0]);
            changed++;
        }
        // Diamond, Pearl and Platinum: what is dug up in the Underground.
        for (int at = 0; at + 10 <= arm9.length; at += 2)
            if (match(arm9, at, 106, 28, 29, 72, 73)) {
                half(arm9, at + 2, INSTEAD[4][0]);
                half(arm9, at + 4, INSTEAD[4][1]);
                changed += 2;
            }
        return changed;
    }

    // Generation 1: 0xFE, how many, the items and 0xFF, all of them in the first bank.
    private static int marts(byte[] rom) {
        int changed = 0;
        for (int at = 0; at < 0x4000; at++) if ((rom[at] & 0xFF) == 0xFE) changed += list(rom, at + 1, 1);
        return changed;
    }

    // Generation 2: every shop one after another, from the one of Cherrygrove City.
    private static int martTable(byte[] rom) throws IOException {
        byte[] first = { 4, 18, 9, 13, 12, (byte)0xFF };
        int at = find(rom, first, 0), changed = 0;
        if (at < 0) throw new IOException("Shops not found");
        for (int count = rom[at] & 0xFF; count > 0 && count < 16 && rom[at + count + 1] == (byte)0xFF; count = rom[at] & 0xFF) {
            changed += list(rom, at, 2);
            at += count + 2;
        }
        return changed;
    }

    private static int list(byte[] rom, int at, int generation) {
        int count = rom[at] & 0xFF;
        if (count == 0 || count > 15 || at + count + 1 >= rom.length || (rom[at + count + 1] & 0xFF) != 0xFF) return 0;
        List<Integer> items = new ArrayList<>();
        for (int i = 1; i <= count; i++) {
            int item = rom[at + i] & 0xFF;
            if (item == 0 || generation == 1 && item > 83 || items.contains(item)) return 0;
            items.add(item);
        }
        int changed = counter(generation, items);
        for (int i = 1; i <= count; i++) rom[at + i] = (byte)(int)items.get(i - 1);
        return changed;
    }

    // ---- Gifts and prizes

    // Crystal: the present for the Eon Mail and the sale on the roof of the Goldenrod Dept. Store.
    private static int giftsJohto(byte[] rom) {
        int changed = 0;
        for (byte[] one : new byte[][] { { (byte)0x9E, 39, 1 }, { 39, (byte)0xB0, 4 } }) {
            int at = find(rom, one, 0);
            if (at < 0 || find(rom, one, at + 1) >= 0) continue;
            rom[at + (one[0] == 39 ? 0 : 1)] = (byte)INSTEAD[2][0];
            changed++;
        }
        return changed;
    }

    private static int giftsHoenn(byte[] rom) {
        int changed = 0;
        for (int at = 0; at + 12 <= rom.length; at++) {
            // The lottery of Lilycove City: PP Up, Exp. Share, Max Revive and Master Ball.
            if (at % 2 == 0 && match(rom, at, 69, 182, 25, 1)) {
                half(rom, at + 4, INSTEAD[3][1]);
                changed++;
            }
            // Trainer Hill: the prize, Ether, Max Potion, Revive, Fluffy Tail and Great Ball.
            if (at % 2 == 0 && match(rom, at + 2, 34, 20, 24, 81, 3)) {
                half(rom, at + 6, INSTEAD[3][0]);
                changed++;
                if (is(3, half(rom, at))) {
                    half(rom, at, instead(3, half(rom, at)));
                    changed++;
                }
            }
            // Berry Powder: the name of the item, and the item in the variable 0x8008.
            if (half(rom, at) == 0x80 && half(rom, at + 2) == 33 && (rom[at + 4] & 0xFF) == 0x16 && half(rom, at + 5) == 0x8008 &&
                    half(rom, at + 7) == 33) {
                half(rom, at + 2, INSTEAD[3][2]);
                half(rom, at + 7, INSTEAD[3][2]);
                changed++;
            }
            // setvar 0x8000, item; setvar 0x8001, quantity (or copyvar: 0x1A does both).
            if ((rom[at] & 0xFF) == 0x1A && half(rom, at + 1) == 0x8000 && is(3, half(rom, at + 3)) && (rom[at + 5] & 0xFF) == 0x1A &&
                    half(rom, at + 6) == 0x8001) {
                half(rom, at + 3, instead(3, half(rom, at + 3)));
                changed++;
            }
        }
        return changed;
    }

    // The randomizer writes these scripts when it saves.
    private static int giftsSinnoh(RomHandler rom, List<byte[]> scripts) {
        // Setting a variable has another number in HeartGold (IPK) and SoulSilver (IPG).
        int set = rom.getROMCode().startsWith("IP") ? 0x29 : 0x28, changed = 0;
        for (byte[] script : scripts)
            for (int at = 0; at + 12 <= script.length; at++) {
                if (half(script, at) != set || !is(4, half(script, at + 4))) continue;
                int variable = half(script, at + 2);
                boolean gift = (variable == 0x8004 || variable == 0x8008) && half(script, at + 6) == set && half(script, at + 8) == variable + 1;
                // The lottery: the prize before the Master Ball.
                boolean lottery = variable == 0x8003 && at + 18 <= script.length && half(script, at + 6) == 0x16 && match(script, at + 12, set, 0x8003, 1);
                if (!gift && !lottery) continue;
                half(script, at + 4, instead(4, half(script, at + 4)));
                changed++;
            }
        return changed;
    }

    private static int giftsUnova(List<byte[]> scripts) {
        int changed = 0;
        for (byte[] script : scripts)
            for (int at = 0; at + 12 <= script.length; at++) {
                if (!match(script, at, 0x2A, 0x8000) || !is(5, half(script, at + 4)) || !match(script, at + 6, 0x2A, 0x8001)) continue;
                half(script, at + 4, instead(5, half(script, at + 4)));
                changed++;
            }
        return changed;
    }

    // Alola hands over its items with two helpers: give(item, quantity, 1), and the one of the people, (person, item, quantity).
    private static final String ALOLA_SCRIPTS = "a/0/9/2";
    private static final String ALOLA_GIVE = "2e 100bc 400bc 31 * bc 31 * 100bc c00be 35 *";
    private static final String ALOLA_PERSON = "2e bc 2000bc 1800be c00be 1000bc 31 * 100bc";
    private static final int PUSH = 0xBC, CALL = 0x31;

    private static int gifts3ds(RomHandler rom, int generation) throws IOException {
        boolean alola = generation == 7;
        String path = alola ? ALOLA_SCRIPTS : DiyPokemonKalos3ds.is(rom) ? DiyPokemonKalos3ds.ZONES : DiyPokemonGiftItems3ds.ZONES;
        GARCArchive scripts = (GARCArchive)call(rom, "readGARC", path, true);
        int changed = 0;
        for (int file = 0; file < scripts.files.size(); file++) {
            byte[] raw = scripts.getFile(file);
            if (raw == null || raw.length < 4 || !alola && (raw[0] & 0xFF) != 0x11) continue;
            byte[] zone = alola ? raw : DSDecmp.Decompress(raw);
            int inFile = 0;
            for (int number = 0; ; number++) {
                AMX amx;
                try {
                    amx = new AMX(zone, number);
                } catch (Exception | Error end) {
                    break;
                }
                if (amx.decData == null) break;
                int now = gifts(amx.decData, alola);
                if (now > 0) {
                    byte[] packed = amx.getBytes();
                    if (packed.length != DiyPokemonGiftItems3ds.word(zone, amx.scriptOffset))
                        throw new IOException("The script " + file + " changes its size");
                    System.arraycopy(packed, 0, zone, amx.scriptOffset, packed.length);
                    inFile += now;
                }
                if (alola) break;
            }
            if (inFile > 0) scripts.setFile(file, alola ? zone : DiyPokemonGiftItems3ds.lz11(zone));
            changed += inFile;
        }
        if (changed > 0) call(rom, "writeGARC", path, scripts);
        return changed;
    }

    private static int gifts(byte[] data, boolean alola) {
        int changed = 0;
        for (int at = 16; at + 8 <= data.length; at += 4) {
            if (DiyPokemonGiftItems3ds.word(data, at) != CALL) continue;
            int target = at + DiyPokemonGiftItems3ds.word(data, at + 4);
            if (target < 0 || target >= data.length) continue;
            int item = -1;
            for (int place : new int[] { at - 8, at - 12 })
                if (half(data, place) == PUSH && is(6, half(data, place + 2))) {
                    String body = DiyPokemonGiftItems3ds.body(data, target);
                    if (place == at - 8 ? alola ? body.startsWith(ALOLA_GIVE) : body.equals(DiyPokemonGiftItems3ds.GIVE)
                            : alola && body.startsWith(ALOLA_PERSON)) item = place + 2;
                }
            if (item < 0) continue;
            half(data, item, instead(6, half(data, item)));
            changed++;
        }
        return changed;
    }

    // ---- Bytes and what the randomizer keeps for itself

    static int half(byte[] data, int at) {
        return (data[at] & 0xFF) | (data[at + 1] & 0xFF) << 8;
    }

    private static void half(byte[] data, int at, int value) {
        data[at] = (byte)value;
        data[at + 1] = (byte)(value >> 8);
    }

    private static boolean match(byte[] data, int at, int... values) {
        if (at + values.length * 2 > data.length) return false;
        for (int i = 0; i < values.length; i++) if (half(data, at + i * 2) != values[i]) return false;
        return true;
    }

    private static int find(byte[] data, byte[] wanted, int from) {
        for (int at = from; at + wanted.length <= data.length; at++) {
            int i = 0;
            while (i < wanted.length && data[at + i] == wanted[i]) i++;
            if (i == wanted.length) return at;
        }
        return -1;
    }

    private static Object get(Object owner, String name) throws IOException {
        for (Class<?> type = owner.getClass(); type != null; type = type.getSuperclass())
            try {
                Field field = type.getDeclaredField(name);
                field.setAccessible(true);
                return field.get(owner);
            } catch (NoSuchFieldException next) {
                // In the class it extends.
            } catch (IllegalAccessException error) {
                throw new IOException("Unavailable: " + name, error);
            }
        throw new IOException("Missing: " + name);
    }

    private static Object call(Object owner, String name, Object... values) throws IOException {
        for (Class<?> type = owner.getClass(); type != null; type = type.getSuperclass())
            for (Method method : type.getDeclaredMethods()) {
                if (!method.getName().equals(name) || method.getParameterCount() != values.length ||
                    values.length > 1 && values[1] instanceof Boolean != (method.getParameterTypes()[1] == boolean.class)) continue;
                try {
                    method.setAccessible(true);
                    return method.invoke(owner, values);
                } catch (InvocationTargetException error) {
                    throw new IOException("Failed: " + name, error.getCause());
                } catch (IllegalAccessException error) {
                    throw new IOException("Unavailable: " + name, error);
                }
            }
        throw new IOException("Missing: " + name);
    }
}
