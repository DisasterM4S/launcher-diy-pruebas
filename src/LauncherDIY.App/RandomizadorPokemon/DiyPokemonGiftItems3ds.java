import com.dabomstew.pkrandom.ctr.AMX;
import com.dabomstew.pkrandom.ctr.GARCArchive;
import com.dabomstew.pkrandom.pokemon.ItemList;
import com.dabomstew.pkrandom.pokemon.MegaEvolution;
import com.dabomstew.pkrandom.romhandlers.RomHandler;
import compressors.DSDecmp;

import java.io.ByteArrayOutputStream;
import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Random;
import java.util.Set;

// Omega Ruby: items that townspeople hand over (Quick Claw, Silk Scarf, Potions...) become random items.
// Zone scripts (a/0/1/3, LZ11) give an item by calling a local helper as give(item, quantity, 1). The
// helper is recognized by its body, so other three-argument calls (shops, messages) are untouched.
// TMs given by townspeople and Gym Leaders become other TMs, each one at most once. Kept as they are: key
// items, HMs, Flash (TM70) and Secret Power (TM94), every kind of Poké Ball, Berries, Mega Stones, fossils
// and the orbs, so the story and the catch tutorials work as usual.
final class DiyPokemonGiftItems3ds {
    static final String ZONES = "a/0/1/3";
    private static final int PUSH_C = 0xBC;
    private static final int CALL = 0x31;
    private static final int PROC = 0x2E;
    private static final int LINE = 0x87;
    static final String GIVE = "2e bc 100bc fffc00bf 100bc 400bc 31 * fffc00b1 100bc c00be 35 * fffc00be";
    private static final int[] FOSSILS = {99, 100, 101, 102, 103, 104, 105, 106, 107, 572, 573, 709, 710};
    private static final int[] ORBS = {534, 535};
    static final int[] KEPT_TMS = {397, 619}; // TM70 Flash, TM94 Secret Power
    private static final int[] OTHER_BALLS = {492, 493, 494, 495, 496, 497, 498, 499, 500, 576};

    private DiyPokemonGiftItems3ds() { }

    static int apply(GARCArchive zones, RomHandler rom, long seed) throws java.io.IOException {
        return apply(zones, rom, seed, java.util.Collections.<Integer>emptySet(), null);
    }

    // TMs the townspeople and Gym Leaders give in the unchanged scripts.
    static Set<Integer> givenTms(GARCArchive zones, RomHandler rom) throws java.io.IOException {
        Set<Integer> found = new HashSet<>();
        apply(zones, rom, 0, java.util.Collections.<Integer>emptySet(), found);
        return found;
    }

    static Set<Integer> keptTms() {
        Set<Integer> kept = new HashSet<>();
        for (int item : KEPT_TMS) kept.add(item);
        return kept;
    }

    // Given TMs avoid the ones in taken (on the ground or sold), so every TM is obtained at most once; with
    // none left a gift becomes an ordinary item. With found set, nothing changes: it collects the given TMs.
    static int apply(GARCArchive zones, RomHandler rom, long seed, Set<Integer> taken, Set<Integer> found)
            throws java.io.IOException {
        Random random = new Random(seed ^ 0x4749465449544D53L);
        Set<Integer> kept = keptItems(rom);
        ItemList allowed = rom.getAllowedItems();
        ItemList useful = rom.getNonBadItems(); // no Mail, treasures to sell or other junk
        List<Integer> single = new ArrayList<>();
        for (int item = 1; item < rom.getItemNames().length; item++)
            if (useful.isAllowed(item) && !useful.isTM(item) && !kept.contains(item)) single.add(item);
        List<Integer> stacked = new ArrayList<>();
        for (int item : rom.getRegularShopItems())
            if (!kept.contains(item) && useful.isAllowed(item) && !useful.isTM(item)) stacked.add(item);
        List<Integer> tms = new ArrayList<>();
        for (int item = 1; item < rom.getItemNames().length; item++)
            if (allowed.isTM(item) && !kept.contains(item) && !taken.contains(item)) tms.add(item);
        java.util.Collections.shuffle(tms, random);
        int changed = 0;
        for (int file = 0; file < zones.files.size(); file++) {
            byte[] raw = zones.getFile(file);
            if (raw == null || raw.length < 4 || (raw[0] & 255) != 0x11) continue;
            byte[] zone = DSDecmp.Decompress(raw);
            boolean zoneChanged = false;
            for (int n = 0; ; n++) {
                AMX amx;
                try {
                    amx = new AMX(zone, n);
                } catch (Exception | Error end) {
                    break;
                }
                if (amx.decData == null) break;
                int length = word(zone, amx.scriptOffset);
                byte[] data = amx.decData;
                int gifts = 0;
                for (int i = 0; i + 24 <= data.length; i += 4) {
                    int third = word(data, i), quantity = word(data, i + 4), item = word(data, i + 8);
                    if ((third & 0xFFFF) != PUSH_C || (quantity & 0xFFFF) != PUSH_C || (item & 0xFFFF) != PUSH_C ||
                        word(data, i + 12) != (12 << 16 | PUSH_C) || word(data, i + 16) != CALL) continue;
                    int target = i + 16 + word(data, i + 20);
                    if (third >>> 16 != 1 || target < 0 || target >= data.length || !GIVE.equals(body(data, target))) continue;
                    int id = item >>> 16, count = quantity >>> 16;
                    if (found != null) {
                        if (allowed.isTM(id) || kept.contains(id) && DiyPokemonOras3ds.isTm(id)) found.add(id);
                        continue;
                    }
                    if (kept.contains(id) || count < 1 || count > 99) continue;
                    int replacement;
                    if (allowed.isTM(id) && !tms.isEmpty()) {
                        replacement = tms.remove(tms.size() - 1);
                    } else if (allowed.isTM(id)) {
                        replacement = single.get(random.nextInt(single.size()));
                    } else {
                        if (!allowed.isAllowed(id)) continue;
                        List<Integer> pool = count > 1 && !stacked.isEmpty() ? stacked : single;
                        replacement = pool.get(random.nextInt(pool.size()));
                    }
                    writeWord(data, i + 8, replacement << 16 | PUSH_C);
                    gifts++;
                }
                if (gifts == 0) continue;
                byte[] packed = amx.getBytes();
                // The zone file keeps its layout: only a script of the same packed size is written back.
                if (packed.length != length) continue;
                System.arraycopy(packed, 0, zone, amx.scriptOffset, packed.length);
                zoneChanged = true;
                changed += gifts;
            }
            if (zoneChanged) zones.setFile(file, lz11(zone));
        }
        return changed;
    }

    private static Set<Integer> keptItems(RomHandler rom) {
        Set<Integer> kept = new HashSet<>();
        for (int ball = 1; ball <= 16; ball++) kept.add(ball);
        for (int item : OTHER_BALLS) kept.add(item);
        for (int berry = 149; berry <= 212; berry++) kept.add(berry);
        for (int berry = 686; berry <= 688; berry++) kept.add(berry);
        for (int item : FOSSILS) kept.add(item);
        for (int item : ORBS) kept.add(item);
        for (int item : KEPT_TMS) kept.add(item);
        for (MegaEvolution mega : rom.getMegaEvolutions())
            if (mega.method == 1 && mega.argument > 0) kept.add(mega.argument);
        return kept;
    }

    // Function body with source-line markers dropped and jump/call targets hidden, first twelve instructions.
    static String body(byte[] data, int start) {
        StringBuilder text = new StringBuilder();
        int count = 0;
        for (int k = start; k + 4 <= data.length && count < 12; k += 4) {
            int value = word(data, k);
            if (k > start && value == PROC) break;
            if (value == LINE) { k += 8; continue; }
            if (value == CALL || value == 0x33 || value == 0x35 || value == 0x36) {
                text.append(Integer.toHexString(value)).append(" * ");
                k += 4;
            } else {
                text.append(Integer.toHexString(value)).append(' ');
            }
            count++;
        }
        return text.toString().trim();
    }

    // LZ11 compression (greedy, 4 KiB window). The zone files must stay about as small as the game's own:
    // a literal-only stream made Mt. Chimney's 19.6 KB instead of 8.5 KB and the game froze when loading it.
    static byte[] lz11(byte[] data) {
        ByteArrayOutputStream out = new ByteArrayOutputStream(data.length / 2 + 16);
        out.write(0x11);
        out.write(data.length & 255);
        out.write((data.length >> 8) & 255);
        out.write((data.length >> 16) & 255);
        int[] head = new int[1 << 16], previous = new int[data.length];
        java.util.Arrays.fill(head, -1);
        int position = 0;
        while (position < data.length) {
            int flagAt = out.size(), flags = 0;
            out.write(0);
            for (int block = 0; block < 8 && position < data.length; block++) {
                int bestLength = 0, bestDistance = 0;
                if (position + 3 <= data.length) {
                    int limit = Math.min(0x10110, data.length - position);
                    for (int candidate = head[hash(data, position)], tries = 0;
                         candidate >= 0 && position - candidate <= 0x1000 && tries < 256;
                         candidate = previous[candidate], tries++) {
                        int length = 0;
                        while (length < limit && data[candidate + length] == data[position + length]) length++;
                        if (length > bestLength) { bestLength = length; bestDistance = position - candidate; }
                        if (length == limit) break;
                    }
                }
                int step;
                if (bestLength >= 3) {
                    flags |= 0x80 >> block;
                    int d = bestDistance - 1;
                    if (bestLength <= 0x10) {
                        out.write((bestLength - 1) << 4 | d >> 8);
                        out.write(d & 255);
                    } else if (bestLength <= 0x110) {
                        int l = bestLength - 0x11;
                        out.write(l >> 4);
                        out.write((l & 15) << 4 | d >> 8);
                        out.write(d & 255);
                    } else {
                        int l = bestLength - 0x111;
                        out.write(0x10 | l >> 12);
                        out.write((l >> 4) & 255);
                        out.write((l & 15) << 4 | d >> 8);
                        out.write(d & 255);
                    }
                    step = bestLength;
                } else {
                    out.write(data[position]);
                    step = 1;
                }
                for (int k = 0; k < step; k++, position++) {
                    if (position + 3 <= data.length) {
                        int h = hash(data, position);
                        previous[position] = head[h];
                        head[h] = position;
                    }
                }
            }
            byte[] bytes = out.toByteArray();
            bytes[flagAt] = (byte) flags;
            out.reset();
            out.write(bytes, 0, bytes.length);
        }
        return out.toByteArray();
    }

    private static int hash(byte[] data, int at) {
        return ((data[at] & 255) << 8 ^ (data[at + 1] & 255) << 4 ^ (data[at + 2] & 255)) & 0xFFFF;
    }

    static int word(byte[] data, int at) {
        return (data[at] & 255) | (data[at + 1] & 255) << 8 | (data[at + 2] & 255) << 16 | (data[at + 3] & 255) << 24;
    }

    private static void writeWord(byte[] data, int at, int value) {
        data[at] = (byte) value;
        data[at + 1] = (byte) (value >> 8);
        data[at + 2] = (byte) (value >> 16);
        data[at + 3] = (byte) (value >> 24);
    }
}
