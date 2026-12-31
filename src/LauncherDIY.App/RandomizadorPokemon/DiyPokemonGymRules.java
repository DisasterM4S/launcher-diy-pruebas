import com.dabomstew.pkrandom.constants.Abilities;
import com.dabomstew.pkrandom.pokemon.Evolution;
import com.dabomstew.pkrandom.pokemon.MegaEvolution;
import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.pokemon.Trainer;
import com.dabomstew.pkrandom.pokemon.TrainerPokemon;
import com.dabomstew.pkrandom.romhandlers.RomHandler;

import java.util.ArrayList;
import java.util.Arrays;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Random;
import java.util.Set;
import java.util.function.Predicate;

final class DiyPokemonGymRules {
    // Main badge battles. ZX also tags Wallace's postgame battle (943) as GYM8-LEADER.
    static final int[] LEADER_IDS = {561, 563, 567, 569, 570, 571, 552, 572};
    // Pokémon Y keeps the same rules with its own leaders (DiyPokemonKalos3ds).
    // Disjoint base-stat ranges in badge order. The last entry is the exclusive upper bound.
    private static final int[] POWER_LIMITS = {270, 370, 400, 430, 460, 490, 510, 530, 581};
    private static final List<String> ELITE_FOUR_TAGS = Arrays.asList("ELITE1", "ELITE2", "ELITE3", "ELITE4");
    private static final int ELITE_FOUR_MINIMUM = 500;
    private static final int LEAGUE_LEGENDARY_LIMIT = 2, LEADER_LEGENDARY_LIMIT = 1;
    private static final int STEVEN_PARTNER_ID = 680;
    // Leaders get a Mega Evolution once their strongest Pokemon is at least this level and the
    // Mega's base species could have evolved by then. Only from the fifth gym onwards.
    private static final int MEGA_FIRST_GYM = 5;
    private static final int MEGA_MINIMUM_LEVEL = 30;
    // Estimated level for evolutions that do not use a level (trade, stone, friendship).
    private static final int NON_LEVEL_EVOLUTION = 30;
    private static final int NON_LEVEL_EVOLUTION_GAP = 12;

    private DiyPokemonGymRules() { }

    static boolean supports(RomHandler rom) {
        return isHoenn3ds(rom) || DiyPokemonKalos3ds.is(rom);
    }

    // Omega Ruby and Alpha Sapphire.
    static boolean isHoenn3ds(RomHandler rom) {
        return DiyPokemonAlphaSapphire.is(rom) || rom.generationOfPokemon() == 6 && rom.getROMName().contains("Omega Ruby");
    }

    // originalLevel: the highest level of each trainer in the original game.
    static void apply(RomHandler rom, List<Trainer> trainers, Map<Integer, Integer> originalLevel, Set<String> options, long seed) {
        Set<Pokemon> banned = new HashSet<>(rom.getBannedFormesForTrainerPokemon());
        if (!options.contains("Abilities")) banned.addAll(rom.getAbilityDependentFormes());
        boolean excludeLegendaries = options.contains("NoTrainerLegendaries");
        boolean similarStrength = options.contains("SimilarTrainers");
        Set<Integer> usedMegas = new HashSet<>();
        if (DiyPokemonBoundless.is(rom)) {
            leaders(rom, trainers, DiyPokemonBoundless.LEADER_IDS, banned, excludeLegendaries, similarStrength, seed, usedMegas);
            // The teams of Challenge Mode, which only repeat Megas with those of the other modes.
            leaders(rom, trainers, DiyPokemonBoundless.CHALLENGE_LEADER_IDS, banned, excludeLegendaries, similarStrength, seed,
                new HashSet<>());
        } else if (!isHoenn3ds(rom) && !DiyPokemonKalos3ds.is(rom) && !DiyPokemonPlatinum.is(rom)) {
            others(rom, trainers, originalLevel, banned, options, seed, usedMegas);
            return;
        } else {
            leaders(rom, trainers, isHoenn3ds(rom) ? LEADER_IDS
                : rom.generationOfPokemon() == 4 ? DiyPokemonPlatinum.LEADER_IDS : DiyPokemonKalos3ds.LEADER_IDS,
                banned, excludeLegendaries, similarStrength, seed, usedMegas);
        }

        // The first League battles and their rematches have the same Elite Four and Champion tags.
        Predicate<Pokemon> leaguePower = pokemon -> pokemon.hp + pokemon.attack + pokemon.defense +
            pokemon.spatk + pokemon.spdef + pokemon.speed >= ELITE_FOUR_MINIMUM;
        for (Trainer trainer : trainers) {
            // Steven's partner in the Mossdeep multi battle is also tagged CHAMPION, but it is not a League battle.
            boolean league = ELITE_FOUR_TAGS.contains(trainer.tag) ||
                ("CHAMPION".equals(trainer.tag) && trainer.index != STEVEN_PARTNER_ID);
            if (league) {
                adjustTeam(rom, trainer, banned, excludeLegendaries, similarStrength, seed, leaguePower, leaguePower,
                    LEAGUE_LEGENDARY_LIMIT, false);
                removeUnusableMegaStones(rom, trainer);
                // Every Elite Four member and the Champion Mega Evolve their strongest Pokémon.
                giveMegaEvolution(rom, trainer, banned, ELITE_FOUR_MINIMUM, Integer.MAX_VALUE, 0, seed, usedMegas);
            }
        }
    }

    // The battles of the other games, told apart by the tags that ZX gives them.
    private static final int REMATCH_GAP = 6, LEAGUE_LEVEL = 52;
    private static final int[] BAND_LEVELS = {16, 21, 26, 31, 36, 41, 46};
    private static final java.util.regex.Pattern GYM = java.util.regex.Pattern.compile("GYM(\\d+)(?:-LEADER)?");

    private static void others(RomHandler rom, List<Trainer> trainers, Map<Integer, Integer> originalLevel, Set<Pokemon> banned,
                               Set<String> options, long seed, Set<Integer> usedMegas) {
        boolean excludeLegendaries = options.contains("NoTrainerLegendaries"), similarStrength = options.contains("SimilarTrainers");
        int generation = rom.generationOfPokemon();
        boolean megas = rom.hasMegaEvolutions();
        Set<Pokemon> starters = new HashSet<>();
        if (options.contains("RivalStarter")) for (Pokemon starter : rom.getStarters()) DiyPokemonLegendaries.line(starter, starters);
        // Generations 1 and 2 tag every trainer of a gym alike: the leader has the highest level. From then on, the first battle
        // with each leader, whatever its difficulty; the rematches stay as the randomizer leaves them.
        Map<String, Integer> first = new HashMap<>();
        for (Trainer trainer : trainers) {
            if (trainer.tag == null || !GYM.matcher(trainer.tag).matches()) continue;
            int level = originalLevel.getOrDefault(trainer.index, 100);
            first.merge(trainer.tag, level, trainer.tag.endsWith("-LEADER") ? Math::min : Math::max);
        }
        for (Trainer trainer : trainers) {
            String tag = trainer.tag;
            if (tag == null || trainer.pokemon.isEmpty()) continue;
            int level = originalLevel.getOrDefault(trainer.index, 100), band = -1;
            java.util.regex.Matcher gym = GYM.matcher(tag);
            if (gym.matches()) {
                if (tag.endsWith("-LEADER") ? level > first.get(tag) + REMATCH_GAP : level < first.get(tag)) continue;
                int number = Integer.parseInt(gym.group(1));
                // Kanto in Johto, and the three first leaders of Black and White.
                band = number <= 8 ? number - 1 : level < 20 ? 0 : 7;
            } else if (generation == 7 && tag.startsWith("ELITE") && level < LEAGUE_LEVEL) {
                // The kahunas of Alola, that are also members of its League later on.
                band = 0;
                while (band < BAND_LEVELS.length && level > BAND_LEVELS[band]) band++;
            } else if (!league(rom, tag)) continue;

            int gymBand = band;
            Predicate<Pokemon> rule = band < 0 ? pokemon -> power(rom, pokemon) >= ELITE_FOUR_MINIMUM : pokemon -> {
                int power = power(rom, pokemon);
                return power >= POWER_LIMITS[gymBand] && power < POWER_LIMITS[gymBand + 1] && (gymBand > 1 ||
                    pokemon.ability1 != Abilities.wonderGuard && pokemon.ability2 != Abilities.wonderGuard && pokemon.ability3 != Abilities.wonderGuard);
            };
            // Kanto's Champion is the rival, whose starter stays.
            Predicate<Pokemon> keep = tag.startsWith("RIVAL") ? pokemon -> starters.contains(pokemon) || rule.test(pokemon) : rule;
            boolean mega = megas && (band < 0 || band + 1 >= MEGA_FIRST_GYM);
            adjustTeam(rom, trainer, banned, excludeLegendaries, similarStrength, seed, keep, rule,
                band < 0 ? LEAGUE_LEGENDARY_LIMIT : LEADER_LEGENDARY_LIMIT, mega && band >= 0);
            if (!mega) continue;
            if (band < 0) removeUnusableMegaStones(rom, trainer);
            giveMegaEvolution(rom, trainer, banned, band < 0 ? ELITE_FOUR_MINIMUM : 0, band < 0 ? Integer.MAX_VALUE : POWER_LIMITS[band + 1],
                band < 0 ? 0 : MEGA_MINIMUM_LEVEL, seed, usedMegas);
        }
    }

    // The first generation has five stats instead of six.
    private static int power(RomHandler rom, Pokemon pokemon) {
        int power = pokemon.bstForPowerLevels();
        return rom.generationOfPokemon() == 1 ? power * 6 / 5 : power;
    }

    private static boolean league(RomHandler rom, String tag) {
        if (tag.startsWith("ELITE") || tag.startsWith("CHAMPION")) return true;
        return tag.startsWith("RIVAL8") && (rom.generationOfPokemon() == 1 || rom.getROMName().contains("Fire Red") || rom.getROMName().contains("Leaf Green"));
    }

    private static void leaders(RomHandler rom, List<Trainer> trainers, int[] leaderIds, Set<Pokemon> banned,
                                boolean excludeLegendaries, boolean similarStrength, long seed, Set<Integer> usedMegas) {
        for (int i = 0; i < leaderIds.length; i++) {
            int trainerId = leaderIds[i];
            Trainer trainer = trainers.stream().filter(t -> t.index == trainerId).findFirst()
                .orElseThrow(() -> new IllegalStateException("Missing gym leader " + trainerId));
            int minimum = POWER_LIMITS[i];
            int maximum = POWER_LIMITS[i + 1];
            boolean blockWonderGuard = i < 2;
            Predicate<Pokemon> powerRule = pokemon -> {
                int power = pokemon.bstForPowerLevels();
                return power >= minimum && power < maximum && (!blockWonderGuard ||
                    (pokemon.ability1 != Abilities.wonderGuard && pokemon.ability2 != Abilities.wonderGuard &&
                     pokemon.ability3 != Abilities.wonderGuard));
            };
            adjustTeam(rom, trainer, banned, excludeLegendaries, similarStrength, seed, powerRule, powerRule,
                LEADER_LEGENDARY_LIMIT, i + 1 >= MEGA_FIRST_GYM);
            if (i + 1 >= MEGA_FIRST_GYM)
                giveMegaEvolution(rom, trainer, banned, 0, maximum, MEGA_MINIMUM_LEVEL, seed, usedMegas);
        }
    }

    // A Mega Stone only stays on the species that can use it; ZX keeps the original items after replacing species.
    private static void removeUnusableMegaStones(RomHandler rom, Trainer trainer) {
        Set<Integer> stones = new HashSet<>();
        for (MegaEvolution mega : DiyPokemonBoundless.megas(rom)) {
            if (mega.method == 1 && mega.argument > 0) stones.add(mega.argument);
        }
        for (TrainerPokemon slot : trainer.pokemon) {
            if (!stones.contains(slot.heldItem)) continue;
            boolean usable = false;
            for (MegaEvolution mega : slot.pokemon.megaEvolutionsFrom) {
                usable |= slot.forme == 0 && mega.method == 1 && mega.argument == slot.heldItem;
            }
            if (!usable) {
                slot.heldItem = 0;
                slot.hasMegaStone = false;
            }
        }
    }

    // Puts a Mega Evolution on the trainer's strongest Pokemon, keeping it unique in the team.
    private static void giveMegaEvolution(RomHandler rom, Trainer trainer, Set<Pokemon> banned, int minimumPower,
                                          int maximumPower, int minimumLevel, long seed, Set<Integer> usedMegas) {
        TrainerPokemon ace = null;
        for (TrainerPokemon slot : trainer.pokemon) {
            if (ace == null || slot.level >= ace.level) ace = slot;
        }
        if (ace == null || ace.level < minimumLevel) return;
        int aceLevel = ace.level;

        List<MegaEvolution> options = new ArrayList<>();
        for (MegaEvolution mega : DiyPokemonBoundless.megas(rom)) {
            Pokemon from = mega.from;
            if (mega.method != 1 || mega.argument <= 0 || from == null || from.actuallyCosmetic ||
                banned.contains(from) || from.isLegendary() || obtainLevel(from, 0) > aceLevel) {
                continue;
            }
            boolean duplicate = false;
            for (TrainerPokemon slot : trainer.pokemon) {
                duplicate |= slot != ace && slot.pokemon.number == from.number;
            }
            if (!duplicate) options.add(mega);
        }
        if (options.isEmpty()) return;
        // Prefer Megas whose base form stays inside this trainer's power range; otherwise use the weakest ones.
        List<MegaEvolution> withinPower = new ArrayList<>();
        for (MegaEvolution mega : options) {
            int power = mega.from.bstForPowerLevels();
            if (power >= minimumPower && power < maximumPower) withinPower.add(mega);
        }
        if (withinPower.isEmpty() && minimumPower > 0) withinPower.addAll(options);
        if (withinPower.isEmpty()) {
            int weakest = options.stream().mapToInt(m -> m.from.bstForPowerLevels()).min().getAsInt();
            for (MegaEvolution mega : options) {
                if (mega.from.bstForPowerLevels() == weakest) withinPower.add(mega);
            }
        }
        // Avoid giving two leaders the same Mega when there is an alternative.
        List<MegaEvolution> unused = new ArrayList<>(withinPower);
        unused.removeIf(mega -> usedMegas.contains(mega.from.number));
        if (!unused.isEmpty()) withinPower = unused;

        for (TrainerPokemon slot : trainer.pokemon) {
            if (slot != ace && slot.hasMegaStone) {
                slot.heldItem = 0;
                slot.hasMegaStone = false;
            }
        }
        trainer.setPokemonHaveItems(true);
        for (MegaEvolution mega : withinPower) {
            if (ace.hasMegaStone && ace.pokemon == mega.from && ace.forme == 0 && ace.heldItem == mega.argument) {
                usedMegas.add(mega.from.number);
                return;
            }
        }
        // Mix the seed: java.util.Random gives correlated first values for nearby seeds.
        long mixed = (seed ^ 0x4D454741L) * 0x9E3779B97F4A7C15L + trainer.index * 0xC2B2AE3D27D4EB4FL;
        MegaEvolution mega = withinPower.get(new Random(mixed ^ (mixed >>> 31)).nextInt(withinPower.size()));
        usedMegas.add(mega.from.number);
        ace.pokemon = mega.from;
        ace.forme = 0;
        ace.formeSuffix = "";
        ace.abilitySlot = 0;
        ace.forcedGenderFlag = 0;
        ace.resetMoves = true;
        ace.heldItem = mega.argument;
        ace.hasMegaStone = true;
    }

    // Lowest level at which a trainer could reasonably have this species fully evolved.
    private static int obtainLevel(Pokemon pokemon, int depth) {
        if (depth > 4 || pokemon.evolutionsTo.isEmpty()) return 0;
        int lowest = Integer.MAX_VALUE;
        for (Evolution evolution : pokemon.evolutionsTo) {
            int previous = obtainLevel(evolution.from, depth + 1);
            int step = evolution.type.usesLevel() ? evolution.extraInfo :
                Math.max(NON_LEVEL_EVOLUTION, previous + NON_LEVEL_EVOLUTION_GAP);
            lowest = Math.min(lowest, Math.max(previous, step));
        }
        return lowest;
    }

    private static void adjustTeam(RomHandler rom, Trainer trainer, Set<Pokemon> banned, boolean excludeLegendaries,
                                   boolean similarStrength, long seed, Predicate<Pokemon> keepRule,
                                   Predicate<Pokemon> replacementRule, int legendaryLimit, boolean keepMegaAce) {
        Random random = new Random(seed ^ trainer.index);
        Set<Integer> teamSpecies = new HashSet<>();
        int legendaries = 0;
        for (TrainerPokemon slot : trainer.pokemon) {
            Pokemon current = rom.getAltFormeOfPokemon(slot.pokemon, slot.forme);
            boolean legendaryAllowed = !current.isLegendary() || legendaries < legendaryLimit;
            // A leader's Mega Evolution from a previous pass keeps its slot.
            Predicate<Pokemon> rule = keepMegaAce && slot.canMegaEvolve() ? pokemon -> true : keepRule;
            if (legendaryAllowed && eligible(current, banned, excludeLegendaries, rule) &&
                teamSpecies.add(slot.pokemon.number)) {
                if (current.isLegendary()) legendaries++;
                continue;
            }

            boolean blockLegendaries = excludeLegendaries || legendaries >= legendaryLimit;
            List<Pokemon> candidates = new ArrayList<>();
            for (Pokemon pokemon : rom.getPokemon()) {
                if (eligible(pokemon, banned, blockLegendaries, replacementRule) &&
                    !teamSpecies.contains(pokemon.number)) {
                    candidates.add(pokemon);
                }
            }
            if (candidates.isEmpty()) {
                // Few species in generation 1: what the randomizer chose stays.
                if (rom.generationOfPokemon() > 2) throw new IllegalStateException("No eligible Pokemon for " + trainer.tag);
                continue;
            }
            if (similarStrength) {
                int power = current.bstForPowerLevels();
                int closest = candidates.stream().mapToInt(p -> Math.abs(p.bstForPowerLevels() - power))
                    .min().getAsInt();
                candidates.removeIf(p -> Math.abs(p.bstForPowerLevels() - power) > closest + 25);
            }

            Pokemon replacement = candidates.get(random.nextInt(candidates.size()));
            teamSpecies.add(replacement.number);
            if (replacement.isLegendary()) legendaries++;
            slot.pokemon = replacement;
            slot.forme = 0;
            slot.formeSuffix = "";
            slot.abilitySlot = 0;
            slot.forcedGenderFlag = 0;
            slot.resetMoves = true;
            if (slot.hasMegaStone) {
                slot.heldItem = 0;
                slot.hasMegaStone = false;
            }
        }
    }

    private static boolean eligible(Pokemon pokemon, Set<Pokemon> banned, boolean excludeLegendaries,
                                    Predicate<Pokemon> meetsPowerRule) {
        return pokemon != null && !pokemon.actuallyCosmetic && !banned.contains(pokemon) &&
            (!excludeLegendaries || !pokemon.isLegendary()) && meetsPowerRule.test(pokemon);
    }
}
