import com.dabomstew.pkrandom.pokemon.Evolution;
import com.dabomstew.pkrandom.pokemon.EvolutionType;
import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.romhandlers.RomHandler;

import java.util.ArrayList;
import java.util.EnumSet;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;

// "Evolucionar solo por nivel": a species with one evolution evolves at a level and nothing else. No friendship, trade,
// item, place, time of day, move, companion or sex. One that can become several species keeps only what is needed to
// choose between them: a stone, the sex, the stats or, from generation 6, day or night.
// It runs before the randomizer, on the evolutions of the original game: random evolutions keep these methods.
final class DiyPokemonPlainEvolutions {
    private static final int FINAL_STAGE = 35, MIDDLE_STAGE = 28, WEAK_STAGE = 20;
    private static final int EEVEE = 133;

    // Enough by themselves to choose between several species.
    private static final Set<EvolutionType> CHOICES = EnumSet.of(EvolutionType.LEVEL, EvolutionType.STONE,
        EvolutionType.STONE_ULTRA, EvolutionType.STONE_MALE_ONLY, EvolutionType.STONE_FEMALE_ONLY,
        EvolutionType.LEVEL_ATTACK_HIGHER, EvolutionType.LEVEL_DEFENSE_HIGHER, EvolutionType.LEVEL_ATK_DEF_SAME,
        EvolutionType.LEVEL_LOW_PV, EvolutionType.LEVEL_HIGH_PV, EvolutionType.LEVEL_MALE_ONLY,
        EvolutionType.LEVEL_FEMALE_ONLY, EvolutionType.LEVEL_DAY, EvolutionType.LEVEL_NIGHT);

    // Left as they are: Nincada brings two at once, Espurr's sex chooses its form and Rockruff shares its entries.
    private static final Set<EvolutionType> UNTOUCHED = EnumSet.of(EvolutionType.LEVEL_CREATE_EXTRA,
        EvolutionType.LEVEL_IS_EXTRA, EvolutionType.LEVEL_FEMALE_ESPURR, EvolutionType.LEVEL_DUSK);

    private final int generation;
    private final Set<Pokemon> done = new HashSet<>();

    private DiyPokemonPlainEvolutions(int generation) {
        this.generation = generation;
    }

    static void apply(RomHandler rom) {
        DiyPokemonPlainEvolutions rules = new DiyPokemonPlainEvolutions(rom.generationOfPokemon());
        // Cosmetic forms too: each size of Pumpkaboo has its own evolution.
        for (Pokemon pokemon : rom.getPokemonInclFormes()) rules.simplify(pokemon);
        for (Pokemon pokemon : DiyPokemonBoundless.formsThatEvolve(rom)) rules.simplify(pokemon);
    }

    private void simplify(Pokemon pokemon) {
        if (pokemon == null || !done.add(pokemon) || pokemon.evolutionsFrom.isEmpty()) return;
        // The level of each stage depends on the one before.
        for (Evolution evolution : new ArrayList<>(pokemon.evolutionsTo)) simplify(evolution.from);
        if (pokemon.evolutionsFrom.stream().anyMatch(evolution -> UNTOUCHED.contains(evolution.type))) return;

        Map<String, List<Evolution>> targets = new LinkedHashMap<>();
        for (Evolution evolution : pokemon.evolutionsFrom)
            targets.computeIfAbsent(System.identityHashCode(evolution.to) + "/" + evolution.forme, key -> new ArrayList<>()).add(evolution);
        if (targets.size() == 1) {
            Evolution first = pokemon.evolutionsFrom.stream().filter(evolution -> evolution.type.usesLevel()).findFirst()
                .orElse(pokemon.evolutionsFrom.get(0));
            Evolution kept = keep(pokemon, pokemon.evolutionsFrom, first);
            level(kept, EvolutionType.LEVEL);
            return;
        }

        List<Evolution> pending = new ArrayList<>();
        for (List<Evolution> same : targets.values()) {
            Evolution choice = same.stream().filter(evolution -> CHOICES.contains(evolution.type)).findFirst().orElse(null);
            if (choice == null) pending.add(keep(pokemon, same, same.get(0)));
            else {
                // The other ways to the same species, except another choice (a stone and a level, for example).
                List<Evolution> others = new ArrayList<>(same);
                others.removeIf(evolution -> evolution != choice && CHOICES.contains(evolution.type));
                keep(pokemon, others, choice);
            }
        }
        for (Evolution evolution : pending) {
            if (generation >= 6 && evolution.type == EvolutionType.HAPPINESS_DAY && !has(pokemon, EvolutionType.LEVEL_DAY)) {
                level(evolution, EvolutionType.LEVEL_DAY);
            } else if (generation >= 6 && evolution.type == EvolutionType.HAPPINESS_NIGHT && !has(pokemon, EvolutionType.LEVEL_NIGHT)) {
                level(evolution, EvolutionType.LEVEL_NIGHT);
            } else if (pokemon.getBaseNumber() != EEVEE && pokemon.evolutionsFrom.stream().noneMatch(other -> other != evolution && other.type.usesLevel())) {
                level(evolution, EvolutionType.LEVEL);
            } else {
                int stone = stone(pokemon, evolution);
                if (stone == 0) continue;
                evolution.type = EvolutionType.STONE;
                evolution.extraInfo = stone;
            }
        }
    }

    private static boolean has(Pokemon pokemon, EvolutionType type) {
        return pokemon.evolutionsFrom.stream().anyMatch(evolution -> evolution.type == type);
    }

    // Of several ways to the same species, only one stays; the lowest level among them stays with it.
    private static Evolution keep(Pokemon pokemon, List<Evolution> same, Evolution kept) {
        int lowest = same.stream().filter(evolution -> evolution.type.usesLevel() && evolution.extraInfo > 0)
            .mapToInt(evolution -> evolution.extraInfo).min().orElse(0);
        for (Evolution other : new ArrayList<>(same)) {
            if (other == kept) continue;
            pokemon.evolutionsFrom.removeIf(evolution -> evolution == other);
            other.to.evolutionsTo.removeIf(evolution -> evolution == other);
        }
        if (lowest > 0 && !CHOICES.contains(kept.type)) {
            kept.type = EvolutionType.LEVEL;
            kept.extraInfo = lowest;
        }
        return kept;
    }

    private static void level(Evolution evolution, EvolutionType type) {
        if (!evolution.type.usesLevel() || evolution.extraInfo <= 0) evolution.extraInfo = levelFor(evolution);
        evolution.type = type;
    }

    // By the strength of what it becomes, after its own stage and, for a baby, before the next one.
    private static int levelFor(Evolution evolution) {
        int power = evolution.to.bstForPowerLevels();
        int level = power <= 420 ? WEAK_STAGE : power <= 480 ? MIDDLE_STAGE : FINAL_STAGE;
        for (Evolution next : evolution.to.evolutionsFrom)
            if (next.type.usesLevel() && next.extraInfo > 0) level = Math.min(level, Math.max(5, next.extraInfo - 5));
        int reached = evolution.from.evolutionsTo.stream().filter(previous -> previous.type.usesLevel())
            .mapToInt(previous -> previous.extraInfo).min().orElse(0);
        return reached > 0 ? Math.max(level, reached + 3) : level;
    }

    // The stone that suits the method, or the first that this species does not use yet. The item numbers are of each generation.
    private int stone(Pokemon pokemon, Evolution evolution) {
        int sun, moon, water, leaf;
        if (generation == 2) { sun = 169; moon = 8; water = 24; leaf = 34; }
        else if (generation == 3) { sun = 93; moon = 94; water = 97; leaf = 98; }
        else if (generation >= 4) { sun = 80; moon = 81; water = 84; leaf = 85; }
        else return 0;
        int shiny = generation >= 4 ? 107 : 0, dawn = generation >= 4 ? 109 : 0, ice = generation >= 7 ? 849 : dawn;
        int suited = 0;
        switch (evolution.type) {
            case HAPPINESS_DAY: suited = sun; break;
            case HAPPINESS_NIGHT: suited = moon; break;
            case LEVEL_MOSS_ROCK: suited = leaf; break;
            case LEVEL_ICY_ROCK: suited = ice; break;
            case FAIRY_AFFECTION: suited = shiny; break;
            default: break;
        }
        for (int stone : new int[] { suited, water, sun, moon, leaf, shiny, dawn }) {
            final int wanted = stone;
            if (stone > 0 && pokemon.evolutionsFrom.stream().noneMatch(other -> other != evolution && other.extraInfo == wanted &&
                    (other.type == EvolutionType.STONE || other.type == EvolutionType.STONE_MALE_ONLY || other.type == EvolutionType.STONE_FEMALE_ONLY)))
                return stone;
        }
        return 0;
    }
}
