import com.dabomstew.pkrandom.pokemon.Encounter;
import com.dabomstew.pkrandom.pokemon.EncounterSet;
import com.dabomstew.pkrandom.pokemon.Evolution;
import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.romhandlers.RomHandler;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.HashSet;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Random;
import java.util.Set;

final class DiyPokemonWildRules {
    private final boolean evolutionLevels;
    private final boolean powerCurve;
    private final boolean variety;
    private final boolean similarStrength;
    private final boolean excludeLegendaries;
    private final boolean randomAbilities;
    private final boolean wild;
    private final Random random;
    private final long seed;

    // Evolution levels of the unrandomized game. Random evolutions can leave a fully evolved species
    // (Samurott, Herdier) with no pre-evolution; the rule still uses its natural stage.
    private static final Map<Pokemon, Integer> VANILLA_LEVELS = new java.util.IdentityHashMap<>();

    private static final Map<Pokemon, Pokemon> VANILLA_PREVIOUS = new java.util.IdentityHashMap<>();

    // In Alola, Exeggcute only evolves into another forme of Exeggutor: the usual one has no previous stage, but it is of the same line.
    private static final Map<Pokemon, Pokemon> VANILLA_FORME_PREVIOUS = new java.util.IdentityHashMap<>();

    static void rememberVanilla(RomHandler rom) {
        VANILLA_LEVELS.clear();
        VANILLA_PREVIOUS.clear();
        VANILLA_FORME_PREVIOUS.clear();
        // In Moon and Ultra Moon ZX leaves the evolution into Lunala in the list of Solgaleo.
        for (Pokemon pokemon : rom.getPokemon()) {
            if (pokemon == null) continue;
            for (Evolution evolution : new ArrayList<>(pokemon.evolutionsTo)) {
                if (evolution.to == pokemon || evolution.to == null) continue;
                pokemon.evolutionsTo.remove(evolution);
                if (!evolution.to.evolutionsTo.contains(evolution)) evolution.to.evolutionsTo.add(evolution);
            }
        }
        for (Pokemon pokemon : rom.getPokemon()) {
            if (pokemon == null) continue;
            VANILLA_LEVELS.put(pokemon, minimumLevel(pokemon));
            if (!pokemon.evolutionsTo.isEmpty()) VANILLA_PREVIOUS.put(pokemon, pokemon.evolutionsTo.get(0).from);
            for (Evolution evolution : pokemon.evolutionsFrom)
                if (evolution.to != null && evolution.to.baseForme != null && evolution.to.baseForme != pokemon)
                    VANILLA_FORME_PREVIOUS.putIfAbsent(evolution.to.baseForme, pokemon);
        }
        // Species per zone in the original game: X and Y already have zones above 16, which stay as allowed.
        VANILLA_ZONE_SPECIES.clear();
        if (namedZones) {
            try {
                for (EncounterSet area : rom.getEncounters(true))
                    for (Encounter encounter : area.encounters)
                        VANILLA_ZONE_SPECIES.computeIfAbsent(zoneKey(area), key -> new HashSet<>())
                            .add(encounter.pokemon.number + "/" + encounter.formeNumber);
            } catch (RuntimeException unreadable) {
                VANILLA_ZONE_SPECIES.clear();
            }
        }
    }

    private static final Map<Object, Set<String>> VANILLA_ZONE_SPECIES = new HashMap<>();

    private static int zoneLimit(Object zone) {
        Set<String> original = VANILLA_ZONE_SPECIES.get(zone);
        return Math.max(MAX_ZONE_SPECIES, original == null ? 0 : original.size());
    }

    static int vanillaLevel(Pokemon pokemon) {
        return pokemon == null ? 1 : VANILLA_LEVELS.getOrDefault(pokemon, 1);
    }

    static Pokemon vanillaPrevious(Pokemon pokemon) {
        return VANILLA_PREVIOUS.get(pokemon);
    }

    static Pokemon vanillaLinePrevious(Pokemon pokemon) {
        Pokemon previous = VANILLA_PREVIOUS.get(pokemon);
        return previous != null ? previous : VANILLA_FORME_PREVIOUS.get(pokemon);
    }

    static int requiredLevel(Pokemon pokemon) {
        return Math.max(minimumLevel(pokemon), VANILLA_LEVELS.getOrDefault(pokemon, 1));
    }

    DiyPokemonWildRules(Set<String> options, long seed) {
        evolutionLevels = options.contains("WildEvolutionLevels");
        powerCurve = options.contains("WildPowerCurve");
        variety = options.contains("WildVariety");
        similarStrength = options.contains("SimilarWild");
        excludeLegendaries = options.contains("NoWildLegendaries");
        randomAbilities = options.contains("Abilities");
        wild = options.contains("WildEncounters");
        this.seed = seed;
        random = new Random(seed);
    }

    boolean enabled() {
        return evolutionLevels || powerCurve || variety;
    }

    void apply(RomHandler rom, List<EncounterSet> areas, boolean groupByZone) {
        if (!wild && !enabled()) {
            return;
        }

        Set<Pokemon> banned = new HashSet<>(rom.bannedForWildEncounters());
        banned.addAll(rom.getBannedFormesForPlayerPokemon());
        if (!randomAbilities) {
            banned.addAll(rom.getAbilityDependentFormes());
        }

        Map<Object, List<EncounterSet>> groups = new LinkedHashMap<>();
        for (int i = 0; i < areas.size(); i++) {
            EncounterSet area = areas.get(i);
            groups.computeIfAbsent(groupByZone ? zoneKey(area) : (Object) i, key -> new ArrayList<>()).add(area);
        }
        // Without zones each place counts by itself: half the odds, as a route has several.
        if (wild && !excludeLegendaries) {
            int place = 0;
            for (List<EncounterSet> group : groups.values())
                DiyPokemonLegendaries.zone(rom, group, banned, similarStrength, seed, place++, groupByZone ? 1 : 2);
        }
        // The lines of the gifts, the trades and the eggs (DiyPokemonDistinct).
        Set<Pokemon> reserved = DiyPokemonDistinct.reserved(rom);
        if (!enabled() && reserved.isEmpty()) return;

        Map<Pokemon, Integer> levels = new HashMap<>();
        List<Pokemon> available = new ArrayList<>();
        for (Pokemon pokemon : rom.getPokemon()) {
            // The few legendaries left by DiyPokemonLegendaries stay (see repairGroup), but no rule adds another.
            if (pokemon != null && !pokemon.actuallyCosmetic && !banned.contains(pokemon) && !DiyPokemonLegendaries.is(pokemon)) {
                available.add(pokemon);
                if (evolutionLevels || powerCurve || variety) {
                    levels.put(pokemon, requiredLevel(pokemon));
                }
            }
        }

        List<Pokemon> everybody = new ArrayList<>(available);
        available.removeIf(pokemon -> reserved.contains(DiyPokemonDistinct.line(pokemon)));
        for (List<EncounterSet> group : groups.values()) {
            repairGroup(group, available, everybody, reserved, levels);
        }
        if (variety) {
            for (EncounterSet area : areas) {
                diversify(area, available, levels, groupByZone);
            }
        }
    }

    // A horde mixing species (four Magby and a Froakie) freezes Omega Ruby when the player walks into its
    // zone. The randomizer can leave one, so every horde takes the species and form most of its slots have.
    static int uniformHordes(List<EncounterSet> areas) {
        int changed = 0;
        for (EncounterSet area : areas) {
            if (area.displayName == null || !area.displayName.contains("Horde") || area.encounters.isEmpty()) continue;
            Map<String, Integer> count = new HashMap<>();
            Encounter most = null;
            int best = 0;
            for (Encounter encounter : area.encounters) {
                int n = count.merge(encounter.pokemon.number + "/" + encounter.formeNumber, 1, Integer::sum);
                if (n > best) { best = n; most = encounter; }
            }
            for (Encounter encounter : area.encounters) {
                if (encounter.pokemon == most.pokemon && encounter.formeNumber == most.formeNumber) continue;
                encounter.pokemon = most.pokemon;
                encounter.formeNumber = most.formeNumber;
                changed++;
            }
        }
        return changed;
    }

    // Omega Ruby freezes on entering a zone whose encounter table holds too many different species (its memory
    // for them runs out; the original game never has more than 16). Randomizing, variety and evolving by level
    // can reach 25: the species with the fewest slots gives them to another species of the same zone that can
    // naturally have their levels, until at most this many are left. A horde changes as a whole.
    static final int MAX_ZONE_SPECIES = 16;

    // Omega Ruby tells each zone by its data offset. ZX gives every X/Y set the offset 0, so there the zone is
    // the set's name without its method ("Route 7 Purple Flowers" -> "Route 7"). Set once per run.
    static boolean namedZones;
    private static final java.util.regex.Pattern METHOD = java.util.regex.Pattern.compile(
        " (?:(?:Common|Uncommon|Rare) Horde|Grass/Cave|Rough Terrain/Tall Grass|(?:Yellow|Red|Purple) Flowers|Surf|" +
        "Rock Smash|(?:Old|Good|Super) Rod|Ceiling Encounter #\\d+)$");

    static Object zoneKey(EncounterSet area) {
        if (!namedZones) return area.offset;
        String name = area.displayName == null ? "" : area.displayName;
        return METHOD.matcher(name).replaceFirst("");
    }

    static int limitZoneSpecies(List<EncounterSet> areas) {
        Map<Object, List<EncounterSet>> zones = new LinkedHashMap<>();
        for (EncounterSet area : areas) zones.computeIfAbsent(zoneKey(area), key -> new ArrayList<>()).add(area);
        int changed = 0;
        for (Map.Entry<Object, List<EncounterSet>> entry : zones.entrySet()) {
            List<EncounterSet> zone = entry.getValue();
            int limit = zoneLimit(entry.getKey());
            while (true) {
                Map<String, List<Encounter>> bySpecies = new LinkedHashMap<>();
                for (EncounterSet area : zone)
                    for (Encounter encounter : area.encounters)
                        bySpecies.computeIfAbsent(encounter.pokemon.number + "/" + encounter.formeNumber,
                            key -> new ArrayList<>()).add(encounter);
                if (bySpecies.size() <= limit) break;
                List<String> order = new ArrayList<>(bySpecies.keySet());
                order.sort((x, y) -> Integer.compare(bySpecies.get(x).size(), bySpecies.get(y).size()));
                boolean merged = false;
                for (String victim : order) {
                    List<Encounter> slots = bySpecies.get(victim);
                    String best = null;
                    for (String candidate : order) {
                        if (candidate.equals(victim)) continue;
                        Pokemon pokemon = bySpecies.get(candidate).get(0).pokemon;
                        boolean fits = true;
                        for (Encounter slot : slots) {
                            int level = Math.max(1, slot.level);
                            if (requiredLevel(pokemon) > level || DiyPokemonEvolutionLevels.pending(pokemon, level)) {
                                fits = false;
                                break;
                            }
                        }
                        if (fits && (best == null || bySpecies.get(candidate).size() > bySpecies.get(best).size())) best = candidate;
                    }
                    if (best == null) continue;
                    Encounter model = bySpecies.get(best).get(0);
                    for (Encounter slot : slots) {
                        slot.pokemon = model.pokemon;
                        slot.formeNumber = model.formeNumber;
                        changed++;
                    }
                    merged = true;
                    break;
                }
                if (!merged) break;
            }
        }
        return changed;
    }

    // Every slot has its own species; where a zone cannot hold that many, grass and caves get at least five, surfing and Rock Smash three, each rod two. Hordes and DexNav
    // lists keep theirs. The most repeated species gives up its rarest slot to a new eligible species.
    private void diversify(EncounterSet area, List<Pokemon> available, Map<Pokemon, Integer> levels, boolean limited) {
        String name = area.displayName == null ? "" : area.displayName;
        if (name.contains("Horde") || name.contains("DexNav")) return;
        int slots = area.encounters.size();
        int target = !limited ? slots : slots >= 10 ? 5 : slots >= 5 ? 3 : slots >= 3 ? 2 : 1;
        Set<Pokemon> banned = new HashSet<>(area.bannedPokemon);
        while (true) {
            Map<Pokemon, List<Encounter>> bySpecies = new LinkedHashMap<>();
            for (Encounter encounter : area.encounters)
                bySpecies.computeIfAbsent(encounter.pokemon, key -> new ArrayList<>()).add(encounter);
            if (bySpecies.size() >= target) return;
            List<Encounter> most = null;
            for (List<Encounter> list : bySpecies.values())
                if (most == null || list.size() > most.size()) most = list;
            if (most == null || most.size() < 2) return;
            Encounter slot = most.get(most.size() - 1);
            Pokemon current = slot.pokemon;
            List<Pokemon> candidates = new ArrayList<>();
            for (Pokemon pokemon : available)
                if (!bySpecies.containsKey(pokemon) &&
                        eligible(pokemon, slot.level, powerCurve ? slot.level : 0, levels, banned))
                    candidates.add(pokemon);
            if (candidates.isEmpty()) return;
            if (similarStrength) {
                int closest = candidates.stream().mapToInt(p -> Math.abs(p.bstForPowerLevels() - current.bstForPowerLevels()))
                    .min().getAsInt();
                candidates.removeIf(p -> Math.abs(p.bstForPowerLevels() - current.bstForPowerLevels()) > closest + 25);
            }
            slot.pokemon = candidates.get(random.nextInt(candidates.size()));
            slot.formeNumber = 0;
        }
    }

    private void repairGroup(List<EncounterSet> areas, List<Pokemon> available, List<Pokemon> everybody, Set<Pokemon> reserved, Map<Pokemon, Integer> levels) {
        Map<Pokemon, List<Encounter>> bySpecies = new LinkedHashMap<>();
        Set<Pokemon> banned = new HashSet<>();
        for (EncounterSet area : areas) {
            banned.addAll(area.bannedPokemon);
            for (Encounter encounter : area.encounters) {
                bySpecies.computeIfAbsent(encounter.pokemon, key -> new ArrayList<>()).add(encounter);
            }
        }
        for (Map.Entry<Pokemon, List<Encounter>> entry : bySpecies.entrySet()) {
            Pokemon original = entry.getKey();
            int level = entry.getValue().stream().mapToInt(slot -> slot.level).min().getAsInt();
            boolean own = reserved.contains(DiyPokemonDistinct.line(original));
            if (!enabled() && !own) continue;
            // A legendary stays, unless it is one that evolves (Lunala) and its level is too low.
            if (!own && !excludeLegendaries && DiyPokemonLegendaries.is(original) && !banned.contains(original) &&
                (!evolutionLevels || requiredLevel(original) <= level)) continue;
            // With the power curve a species must be at a level it can naturally have: not before it
            // evolves into it and not once it would already have evolved (at 30 a Pignite, not an Emboar
            // nor a Tepig). The highest level of its slots must stay below its own evolution level.
            int highest = powerCurve ? entry.getValue().stream().mapToInt(slot -> slot.level).max().getAsInt() : 0;
            int currentPower = original.bstForPowerLevels();
            if (available.contains(original) && eligible(original, level, highest, levels, banned)) {
                continue;
            }

            List<Pokemon> replacements = new ArrayList<>();
            for (Pokemon pokemon : available) {
                if (eligible(pokemon, level, highest, levels, banned)) {
                    replacements.add(pokemon);
                }
            }
            if (replacements.isEmpty()) {
                // In a narrow pool, allow species that would already have evolved, never ones too evolved.
                for (Pokemon pokemon : available) {
                    if (eligible(pokemon, level, 0, levels, banned)) {
                        replacements.add(pokemon);
                    }
                }
            }
            if (replacements.isEmpty()) {
                // Better a repeated line than none.
                for (Pokemon pokemon : everybody) if (eligible(pokemon, level, 0, levels, banned)) replacements.add(pokemon);
            }
            if (replacements.isEmpty()) {
                throw new IllegalStateException("No valid wild Pokemon at level " + level + " in " +
                    areas.get(0).displayName);
            }
            if (similarStrength) {
                int closest = replacements.stream().mapToInt(p -> Math.abs(p.bstForPowerLevels() - currentPower))
                    .min().getAsInt();
                replacements.removeIf(p -> Math.abs(p.bstForPowerLevels() - currentPower) > closest + 25);
            }
            Pokemon replacement = replacements.get(random.nextInt(replacements.size()));
            for (Encounter encounter : entry.getValue()) {
                encounter.pokemon = replacement;
                encounter.formeNumber = 0;
            }
        }
    }

    private static boolean eligible(Pokemon pokemon, int level, int highest,
                                    Map<Pokemon, Integer> levels, Set<Pokemon> banned) {
        return !banned.contains(pokemon) && levels.getOrDefault(pokemon, 1) <= Math.max(1, level) &&
            highest < evolvesAt(pokemon);
    }

    // Lowest level at which this species evolves by level; species that evolve otherwise (or not at all)
    // have no upper limit.
    static int evolvesAt(Pokemon pokemon) {
        int lowest = Integer.MAX_VALUE;
        for (Evolution evolution : pokemon.evolutionsFrom)
            if (evolution.type.usesLevel() && evolution.extraInfo > 0) lowest = Math.min(lowest, evolution.extraInfo);
        return lowest;
    }

    static int minimumLevel(Pokemon pokemon) {
        return minimumLevel(pokemon, new HashSet<>());
    }

    private static int minimumLevel(Pokemon pokemon, Set<Pokemon> path) {
        if (!path.add(pokemon)) {
            return 101;
        }
        int minimum = pokemon.evolutionsTo.isEmpty() ? 1 : 101;
        for (Evolution evolution : pokemon.evolutionsTo) {
            int ancestor = minimumLevel(evolution.from, path);
            // Stone, friendship, trade and other non-level methods have no fixed level.
            int threshold = evolution.type.usesLevel() ? evolution.extraInfo : Math.max(20, ancestor + 1);
            minimum = Math.min(minimum, Math.max(ancestor, threshold));
        }
        path.remove(pokemon);
        return minimum;
    }
}
