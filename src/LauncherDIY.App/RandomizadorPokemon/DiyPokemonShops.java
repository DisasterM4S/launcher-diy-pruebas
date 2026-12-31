import com.dabomstew.pkrandom.pokemon.ItemList;
import com.dabomstew.pkrandom.pokemon.Shop;
import com.dabomstew.pkrandom.romhandlers.RomHandler;

import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Random;
import java.util.Set;

// Random shops without berries (there are more than sixty of them and they filled the counters) or Master Balls.
final class DiyPokemonShops {
    private DiyPokemonShops() { }

    // Generation 3 numbers its items on its own; from generation 4 on every game shares the numbers.
    static boolean berry(int generation, int item) {
        if (generation == 3) return item >= 133 && item <= 175;
        return generation > 3 && ((item >= 149 && item <= 212) || (item >= 686 && item <= 688));
    }

    // The Master Ball is number 1 in every generation.
    static boolean unwanted(int generation, int item) {
        return item == 1 || berry(generation, item);
    }

    // The seals of generation 4 have their own numbers: seal 1 is not a Master Ball, nor seal 28 a Revive.
    static boolean seals(Shop shop) {
        return shop.name != null && shop.name.contains("Seals");
    }

    static Map<Integer, Shop> withoutUnwanted(RomHandler rom, Map<Integer, Shop> shops, long seed) {
        int generation = rom.generationOfPokemon();
        ItemList pool = rom.getAllowedItems().copy();
        for (int item = 0; item <= 1000; item++) if (unwanted(generation, item) && pool.isAllowed(item)) pool.banSingles(item);
        Set<Integer> sold = new HashSet<>();
        for (Shop shop : shops.values()) sold.addAll(shop.items);
        Random random = new Random(seed ^ 0x53484F50L);
        int replaced = 0;
        for (Integer key : new java.util.TreeSet<>(shops.keySet())) {
            if (seals(shops.get(key))) continue;
            List<Integer> items = shops.get(key).items;
            for (int i = 0; i < items.size(); i++) {
                if (!unwanted(generation, items.get(i))) continue;
                int item = pool.randomNonTM(random);
                // Something no other shop sells yet, while there is any left.
                for (int attempt = 0; attempt < 500 && sold.contains(item); attempt++) item = pool.randomNonTM(random);
                sold.add(item);
                items.set(i, item);
                replaced++;
            }
        }
        System.out.println("DIY shop berries and Master Balls replaced " + replaced);
        return shops;
    }
}
