import com.dabomstew.pkrandom.pokemon.Encounter;
import com.dabomstew.pkrandom.pokemon.EncounterSet;
import com.dabomstew.pkrandom.pokemon.Evolution;
import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.pokemon.Trainer;
import com.dabomstew.pkrandom.pokemon.TrainerPokemon;
import com.dabomstew.pkrandom.romhandlers.RomHandler;

import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Random;
import java.util.Set;

// Legendary and mythical Pokémon stay possible in the wild and in the teams of the trainers, but rare. Left to chance they are
// one species in eleven, and more at low levels, where the evolved ones cannot appear. Every decision comes from the seed and
// the place, not from a running random, so writing the same encounters or trainers again changes nothing.
final class DiyPokemonLegendaries {
    // One in this many: the legendaries a trainer keeps, and the zones that keep one, by level.
    private static final int EARLY = 25, MIDDLE = 40;
    private static final int[] TRAINER_ODDS = {60, 25, 10}, ZONE_ODDS = {20, 8, 4};
    // The Elite Four and the Champion, up to two each, when their strength is adjusted (DiyPokemonGymRules).
    private static final List<String> LEAGUE = java.util.Arrays.asList("ELITE1", "ELITE2", "ELITE3", "ELITE4", "CHAMPION");

    private DiyPokemonLegendaries() { }

    static boolean is(Pokemon pokemon) {
        return pokemon != null && (pokemon.isLegendary() || pokemon.isUltraBeast());
    }

    private static int odds(int[] odds, int level) {
        return odds[level < EARLY ? 0 : level < MIDDLE ? 1 : 2];
    }

    private static Random random(long seed, long place) {
        long mixed = (seed ^ 0x4C454759L) * 0x9E3779B97F4A7C15L + place * 0xC2B2AE3D27D4EB4FL;
        return new Random(mixed ^ (mixed >>> 31));
    }

    static int trainers(RomHandler rom, List<Trainer> trainers, Set<String> selected, long seed) {
        if (!selected.contains("Trainers") || selected.contains("NoTrainerLegendaries")) return 0;
        Set<Pokemon> starters = new HashSet<>();
        if (selected.contains("RivalStarter"))
            for (Pokemon starter : rom.getStarters()) line(starter, starters);
        Set<Pokemon> banned = new HashSet<>(rom.getBannedFormesForTrainerPokemon());
        banned.addAll(rom.getAbilityDependentFormes());
        int replaced = 0;
        for (Trainer trainer : trainers) {
            if (selected.contains("GymPowerCurve") && LEAGUE.contains(trainer.tag)) continue;
            int kept = 0;
            for (int slot = 0; slot < trainer.pokemon.size(); slot++) {
                TrainerPokemon member = trainer.pokemon.get(slot);
                if (!is(member.pokemon) || starters.contains(member.pokemon) || member.hasMegaStone && member.canMegaEvolve()) continue;
                Random random = random(seed, trainer.index * 8191L + slot);
                if (kept == 0 && random.nextInt(odds(TRAINER_ODDS, member.level)) == 0) { kept++; continue; }
                Pokemon other = ordinary(rom, member.pokemon, member.level, banned, selected.contains("SimilarTrainers"), random);
                if (other == null) continue;
                member.pokemon = other;
                member.forme = 0;
                member.formeSuffix = "";
                member.abilitySlot = 0;
                member.forcedGenderFlag = 0;
                member.resetMoves = true;
                if (member.hasMegaStone) {
                    member.heldItem = 0;
                    member.hasMegaStone = false;
                }
                replaced++;
            }
        }
        return replaced;
    }

    // One zone in a few keeps one legendary, in the last slot (the rarest) of one of its places and never in a horde.
    // The rest of the slots with legendaries take ordinary species, the same one for the same legendary.
    static int zone(RomHandler rom, List<EncounterSet> areas, Set<Pokemon> banned, boolean similar, long seed, long place, int share) {
        Random random = random(seed, place);
        List<EncounterSet> homes = new ArrayList<>();
        java.util.Map<Pokemon, Integer> levels = new java.util.LinkedHashMap<>();
        Set<Pokemon> away = new HashSet<>(banned);
        for (EncounterSet area : areas) {
            away.addAll(area.bannedPokemon);
            boolean horde = area.displayName != null && area.displayName.contains("Horde");
            boolean any = false;
            for (Encounter slot : area.encounters) {
                if (!is(slot.pokemon)) continue;
                levels.merge(slot.pokemon, slot.level, Math::min);
                any = true;
            }
            if (any && !horde && area.encounters.size() > 1) homes.add(area);
        }
        if (levels.isEmpty()) return 0;
        Encounter home = null;
        Pokemon resident = null;
        if (!homes.isEmpty()) {
            EncounterSet area = homes.get(random.nextInt(homes.size()));
            Encounter last = area.encounters.get(area.encounters.size() - 1);
            if (random.nextInt(odds(ZONE_ODDS, last.level) * share) == 0) {
                home = last;
                for (Encounter slot : area.encounters) if (is(slot.pokemon)) resident = slot.pokemon;
            }
        }
        int replaced = 0;
        for (java.util.Map.Entry<Pokemon, Integer> entry : levels.entrySet()) {
            Pokemon other = ordinary(rom, entry.getKey(), entry.getValue(), away, similar, random);
            if (other == null) continue;
            for (EncounterSet area : areas)
                for (Encounter slot : area.encounters)
                    if (slot != home && slot.pokemon == entry.getKey()) {
                        slot.pokemon = other;
                        slot.formeNumber = 0;
                        replaced++;
                    }
        }
        if (home != null) {
            home.pokemon = resident;
            home.formeNumber = 0;
        }
        return replaced;
    }

    // Any species that can naturally have this level; of similar strength when the player asked for it.
    private static Pokemon ordinary(RomHandler rom, Pokemon legendary, int level, Set<Pokemon> banned, boolean similar, Random random) {
        List<Pokemon> natural = new ArrayList<>(), young = new ArrayList<>();
        for (Pokemon pokemon : rom.getPokemon()) {
            if (pokemon == null || pokemon.number < 1 || pokemon.actuallyCosmetic || is(pokemon) || banned.contains(pokemon) ||
                DiyPokemonWildRules.requiredLevel(pokemon) > Math.max(1, level)) continue;
            young.add(pokemon);
            if (level < DiyPokemonWildRules.evolvesAt(pokemon)) natural.add(pokemon);
        }
        List<Pokemon> options = natural.isEmpty() ? young : natural;
        if (options.isEmpty()) return null;
        if (similar) {
            int power = legendary.bstForPowerLevels();
            int closest = options.stream().mapToInt(p -> Math.abs(p.bstForPowerLevels() - power)).min().getAsInt();
            options.removeIf(p -> Math.abs(p.bstForPowerLevels() - power) > closest + 25);
        }
        return options.get(random.nextInt(options.size()));
    }

    static void line(Pokemon pokemon, Set<Pokemon> out) {
        if (pokemon == null || !out.add(pokemon)) return;
        for (Evolution evolution : pokemon.evolutionsFrom) line(evolution.to, out);
    }
}
