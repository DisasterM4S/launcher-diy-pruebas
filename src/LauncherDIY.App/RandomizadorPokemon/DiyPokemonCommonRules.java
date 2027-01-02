import com.dabomstew.pkrandom.pokemon.EncounterSet;
import com.dabomstew.pkrandom.pokemon.IngameTrade;
import com.dabomstew.pkrandom.pokemon.MoveLearnt;
import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.pokemon.Shop;
import com.dabomstew.pkrandom.pokemon.StaticEncounter;
import com.dabomstew.pkrandom.pokemon.TotemPokemon;
import com.dabomstew.pkrandom.pokemon.Trainer;
import com.dabomstew.pkrandom.pokemon.TrainerPokemon;
import com.dabomstew.pkrandom.romhandlers.RomHandler;

import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;

// What every game gets whatever its generation, each part with the option that randomizes it. The games of generation 6 have
// more of their own and only use the first half; the rest go through here for everything that is not code of the game.
final class DiyPokemonCommonRules {
    // Teams of leaders, rivals and commanders with BossTeams: up to the level of the first leader, and of the second.
    private static final int EARLY_TEAM = 4, SECOND_GYM_TEAM = 5, FULL_TEAM = 6;

    private final Set<String> selected;
    private final long seed;
    private final DiyPokemonWildRules wildRules;
    private final DiyPokemonDifficulty difficulty;
    private final DiyPokemonEvolutionLevels evolutions;
    private final boolean evolutionLevels, faster, noStaticLegendaries;
    private final Map<Integer, Integer> originalSize = new HashMap<>(), originalLevel = new HashMap<>();
    private boolean done, trainersRaised, wildRaised, staticsRaised, staticsWritten, learnsetsWritten;

    DiyPokemonCommonRules(Set<String> selected, long seed, DiyPokemonWildRules wildRules) {
        this.selected = selected;
        this.seed = seed;
        this.wildRules = wildRules;
        difficulty = DiyPokemonDifficulty.of(selected, seed);
        evolutions = new DiyPokemonEvolutionLevels(seed);
        evolutionLevels = selected.contains("WildEvolutionLevels");
        faster = selected.contains("FasterLevels");
        noStaticLegendaries = selected.contains("NoStaticLegendaries");
    }

    // What goes before the rules of each game: final levels and only a few legendaries.
    void before(RomHandler rom, List<Trainer> trainers) {
        if (difficulty != null) difficulty.levels(trainers);
        DiyPokemonLegendaries.trainers(rom, trainers, selected, seed);
        if (selected.contains("Trainers")) {
            DiyPokemonTrainerTeams.megas(rom, trainers, selected.contains("RivalStarter"), selected.contains("SimilarTrainers"), seed);
            DiyPokemonTrainerTeams.repeated(rom, trainers, seed);
        }
        done = true;
    }

    void trainers(RomHandler rom, List<Trainer> trainers) {
        if (!done) before(rom, trainers);
        done = false;
        if (selected.contains("Trainers")) {
            DiyPokemonLeagueMoves.apply(rom, trainers, seed);
            DiyPokemonTrainerMoves.withAttack(rom, trainers, seed);
        }
        if (difficulty != null) difficulty.train(rom, trainers);
    }

    Map<Integer, Shop> shops(RomHandler rom, Map<Integer, Shop> shops) {
        return selected.contains("Shops") ? DiyPokemonShops.withoutUnwanted(rom, shops, seed) : shops;
    }

    Map<Integer, List<MoveLearnt>> learnsets(RomHandler rom, Map<Integer, List<MoveLearnt>> learnsets) {
        if (selected.contains("Learnsets")) DiyPokemonLearnsets.ownTypes(rom, learnsets, seed);
        return learnsets;
    }

    // ---- Every game but those of generation 6 -----------------------------------------------------------

    // Nintendo 3DS: the learnsets are written here, once the types of this variant are decided.
    void ownLearnsets(RomHandler rom) {
        if (selected.contains("Learnsets") && !learnsetsWritten) DiyPokemonLearnsets.apply(rom, seed);
        learnsetsWritten = true;
    }

    // The teams of the original game, before anything changes them.
    List<Trainer> read(List<Trainer> trainers) {
        if (originalSize.isEmpty())
            for (Trainer trainer : trainers) {
                int level = 0;
                for (TrainerPokemon pokemon : trainer.pokemon) level = Math.max(level, pokemon.level);
                originalSize.put(trainer.index, trainer.pokemon.size());
                originalLevel.put(trainer.index, level);
            }
        return trainers;
    }

    void teams(RomHandler rom, List<Trainer> trainers) {
        if (selected.contains("BossTeams")) trim(trainers);
        if (faster && !trainersRaised) {
            DiyPokemonLevelCurve.trainers(trainers);
            trainersRaised = true;
        }
        before(rom, trainers);
        if (selected.contains("GymPowerCurve")) DiyPokemonGymRules.apply(rom, trainers, originalLevel, selected, seed);
        if (evolutionLevels && selected.contains("Trainers")) {
            evolutions.trainers(rom, trainers);
            // Two different ones may have become the same.
            DiyPokemonTrainerTeams.repeated(rom, trainers, seed);
        }
        if (selected.contains("TrainerRandomMoves")) DiyPokemonTrainerMoves.apply(rom, trainers, seed);
        trainers(rom, trainers);
    }

    // The randomizer adds five copies to every main trainer. The first rival battle and the partners of double battles stay as
    // they are.
    private void trim(List<Trainer> trainers) {
        int[] caps = DiyPokemonLevelCurve.caps(false);
        for (Trainer trainer : trainers) {
            Integer before = originalSize.get(trainer.index);
            if (before == null || !DiyPokemonOras3ds.main(trainer)) continue;
            int level = originalLevel.get(trainer.index), target = FULL_TEAM;
            if (trainer.tag.startsWith("RIVAL1-") || trainer.tag.startsWith("FRIEND") || level <= 5) target = before;
            else if (level <= caps[0]) target = Math.max(before, EARLY_TEAM);
            else if (level <= caps[1]) target = Math.max(before, SECOND_GYM_TEAM);
            while (trainer.pokemon.size() > target) DiyPokemonOras3ds.removeCopy(trainer.pokemon);
        }
    }

    void wild(RomHandler rom, List<EncounterSet> areas) {
        // The events come first: the wild Pokémon cannot be any of them.
        if (noStaticLegendaries && !staticsWritten && rom.canChangeStaticPokemon()) rom.setStaticPokemon(rom.getStaticPokemon());
        if (faster && !wildRaised) {
            DiyPokemonLevelCurve.wild(areas);
            wildRaised = true;
        }
        wildRules.apply(rom, areas, false);
        if (evolutionLevels) evolutions.wild(areas);
    }

    List<Pokemon> starters(RomHandler rom, List<Pokemon> starters) {
        return evolutionLevels ? evolutions.starters(rom, starters, 5) : starters;
    }

    // original: the trades as they were before this change.
    void trades(RomHandler rom, List<IngameTrade> trades, List<IngameTrade> original) {
        if (evolutionLevels) evolutions.trades(rom, trades, original);
        if (selected.contains("Trades")) different(rom, trades);
        DiyPokemonDistinct.trades(rom, trades, original);
    }

    // Nobody asks for the same species they give.
    private void different(RomHandler rom, List<IngameTrade> trades) {
        for (int i = 0; i < trades.size(); i++) {
            IngameTrade trade = trades.get(i);
            if (trade.requestedPokemon == null || trade.requestedPokemon != trade.givenPokemon) continue;
            java.util.Random random = new java.util.Random((seed ^ 0x5452414445L) * 0x9E3779B97F4A7C15L + i);
            do trade.requestedPokemon = rom.randomNonLegendaryPokemon(); while (trade.requestedPokemon == trade.givenPokemon);
        }
    }

    void statics(RomHandler rom, List<StaticEncounter> encounters) {
        staticsWritten = true;
        if (rom.generationOfPokemon() == 5) DiyPokemonStatics.grottos(encounters, rom.getStaticPokemon());
        if (faster && !staticsRaised) {
            DiyPokemonLevelCurve.statics(encounters);
            staticsRaised = true;
        }
        if (evolutionLevels && selected.contains("StaticPokemon")) evolutions.statics(rom, encounters);
        if (noStaticLegendaries)
            System.out.println("DIY static legendaries replaced " + DiyPokemonStatics.replaceLegendaries(rom, encounters, seed));
        DiyPokemonDistinct.statics(rom, encounters, java.util.Collections.emptySet());
        // The DS games already write the forme of the record.
        if (rom.generationOfPokemon() > 5) DiyPokemonStatics.formes(encounters);
    }

    // Before the game is written. Without random static Pokémon the randomizer never writes them: replace their legendaries and
    // raise their levels here.
    void saving(RomHandler rom) {
        if ((noStaticLegendaries || faster) && !staticsWritten && rom.canChangeStaticPokemon()) rom.setStaticPokemon(rom.getStaticPokemon());
        if (rom.generationOfPokemon() == 7 && (selected.contains("StaticPokemon") || faster)) totems(rom);
        if (selected.contains("FieldItems") && rom.generationOfPokemon() > 2)
            rom.setRegularFieldItems(DiyPokemonOras3ds.groundItems(rom, rom.getRegularFieldItems(), seed));
    }

    // The Totem Pokémon of Alola and the ones they call: apart from the other events in the game, so the randomizer leaves them
    // alone. Each one becomes another of similar strength, with the same berry and the same aura.
    private void totems(RomHandler rom) {
        List<TotemPokemon> totems = rom.getTotemPokemon();
        java.util.Random random = new java.util.Random(seed ^ 0x544F54454DL);
        Set<Pokemon> used = new java.util.HashSet<>();
        for (TotemPokemon totem : totems) {
            List<StaticEncounter> all = new java.util.ArrayList<>(totem.allies.values());
            all.add(0, totem);
            if (faster) DiyPokemonLevelCurve.statics(all);
            if (!selected.contains("StaticPokemon")) continue;
            for (StaticEncounter one : all) {
                if (one.pkmn == null) continue;
                Pokemon chosen = null;
                int power = one.pkmn.bstForPowerLevels();
                for (int margin = 20; chosen == null; margin += 20) {
                    List<Pokemon> fitting = new java.util.ArrayList<>();
                    for (Pokemon pokemon : rom.getPokemon())
                        if (pokemon != null && pokemon.number > 0 && pokemon.isLegendary() == one.pkmn.isLegendary() && !pokemon.isUltraBeast() && pokemon != one.pkmn &&
                            Math.abs(pokemon.bstForPowerLevels() - power) <= margin && !used.contains(pokemon) &&
                            (!evolutionLevels || DiyPokemonWildRules.requiredLevel(pokemon) <= one.level)) fitting.add(pokemon);
                    if (!fitting.isEmpty()) chosen = fitting.get(random.nextInt(fitting.size()));
                    else if (margin > 1000) used.clear();
                }
                used.add(chosen);
                one.pkmn = chosen;
                one.forme = 0;
                one.resetMoves = true;
            }
        }
        rom.setTotemPokemon(totems);
    }
}
