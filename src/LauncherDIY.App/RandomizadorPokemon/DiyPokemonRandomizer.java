import com.dabomstew.pkrandom.MiscTweak;
import com.dabomstew.pkrandom.RandomSource;
import com.dabomstew.pkrandom.Randomizer;
import com.dabomstew.pkrandom.Settings;
import com.dabomstew.pkrandom.ctr.GARCArchive;
import com.dabomstew.pkrandom.exceptions.RandomizerIOException;
import com.dabomstew.pkrandom.romhandlers.Abstract3DSRomHandler;
import com.dabomstew.pkrandom.pokemon.EncounterSet;
import com.dabomstew.pkrandom.pokemon.Evolution;
import com.dabomstew.pkrandom.pokemon.EvolutionType;
import com.dabomstew.pkrandom.pokemon.ExpCurve;
import com.dabomstew.pkrandom.pokemon.MegaEvolution;
import com.dabomstew.pkrandom.pokemon.MoveLearnt;
import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.pokemon.Shop;
import com.dabomstew.pkrandom.pokemon.Trainer;
import com.dabomstew.pkrandom.pokemon.IngameTrade;
import com.dabomstew.pkrandom.pokemon.StaticEncounter;
import com.dabomstew.pkrandom.romhandlers.Gen1RomHandler;
import com.dabomstew.pkrandom.romhandlers.Gen2RomHandler;
import com.dabomstew.pkrandom.romhandlers.Gen3RomHandler;
import com.dabomstew.pkrandom.romhandlers.Gen4RomHandler;
import com.dabomstew.pkrandom.romhandlers.Gen5RomHandler;
import com.dabomstew.pkrandom.romhandlers.Gen6RomHandler;
import com.dabomstew.pkrandom.romhandlers.Gen7RomHandler;
import com.dabomstew.pkrandom.romhandlers.RomHandler;

import java.io.File;
import java.io.IOException;
import java.nio.file.Files;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.HashSet;
import java.util.HashMap;
import java.util.Locale;
import java.util.Map;
import java.util.ResourceBundle;
import java.util.Set;

public final class DiyPokemonRandomizer {
    // Only offered after recognizing the 3DS edition, so choosing any of them has to recognize it again: an option that
    // is missing here would be rejected as unavailable when it is the only one of the list.
    private static final Set<String> NEEDS_3DS_PROFILE = new LinkedHashSet<>(Arrays.asList(
        "LevelCap", "StartingRareCandies", "Permadeath", "ShowdownExport", "SaveReminder", "BothBikes", "NuzlockeAssist",
        "NuzlockeDuplicates", "HealingAfterOpponent", "FixedBattleStyle", "WonderTrades", "LeagueRules", "PoliticalNpcs",
        "GiftItems", "HeartScales", "MartRareCandies", "ShinyRate", "FasterLevels", "ForgetHms", "FastEggs", "FieldHms",
        "Vials", "RotatingTeam", "GymWheel", "MedalCards", "QuickBalls", "SsLink", DiyPokemonEviolite.OPTION));
    // They need Launcher DIY next to the game: they cannot work in SS Link, which brings its own Azahar.
    private static final Set<String> NOT_IN_SS_LINK = new LinkedHashSet<>(Arrays.asList("SaveReminder",
        "BothBikes", "RotatingTeam", "GymWheel", "MedalCards"));

    public static void main(String[] args) {
        if (args.length > 2 && DiyPokemonBoundless.matches(args[2]) && DiyPokemonBoundless.restart(args)) return;
        System.exit(run(args));
    }

    private static int run(String[] args) {
        String platform = args[1];
        String source = args[2];
        boolean inspect = "inspect".equals(args[0]);
        // "moves platform rom destination": only writes the Move Reminder and evolution sidecars of an existing variant.
        // "leaders platform rom": prints the teams of its Gym Leaders and League.
        boolean leaderData = "leaders".equals(args[0]);
        // "places platform rom": prints where every Pokemon is found.
        boolean placeData = "places".equals(args[0]);
        // "species platform rom": prints everything about each species.
        boolean speciesData = "species".equals(args[0]);
        boolean moveData = leaderData || placeData || speciesData || "moves".equals(args[0]);
        Set<String> selected = inspect || moveData ? Collections.emptySet() : new LinkedHashSet<>(Arrays.asList(args[5].split(",")));
        long seed = inspect || moveData ? 0 : Long.parseLong(args[4]);
        RomHandler rom = null;
        DiyPokemonLevelCap3ds cap3ds = null;
        boolean permadeathSupported = false;
        boolean wonderSupported = false;
        boolean kalosSupported = false;
        try {
            for (RomHandler.Factory format : formats(platform)) {
                if (format.isLoadable(source)) {
                    if ("3ds".equals(platform) && (inspect || !Collections.disjoint(selected, NEEDS_3DS_PROFILE))) {
                        String title = Abstract3DSRomHandler.getTitleIdFromFile(source);
                        cap3ds = inspect3dsCap(source, title);
                        permadeathSupported = cap3ds != null && (inspect || selected.contains("Permadeath")) &&
                            inspect3dsPermadeath(source, title);
                        wonderSupported = cap3ds != null && DiyPokemonPermadeath3ds.isHoenn(title);
                        kalosSupported = cap3ds != null && DiyPokemonKalos3ds.isTitle(title);
                        if (kalosSupported && selected.contains("SsLink")) cap3ds.useSsLink();
                    }
                    rom = createHandler(format, source, selected, seed, cap3ds, permadeathSupported, wonderSupported, kalosSupported);
                    break;
                }
            }
            if (rom == null) {
                return 2;
            }
            // A variant no longer matches the original checksums, so only its own data is checked for moves.
            if (!rom.loadRom(source) || (!moveData && !rom.isRomValid() && !DiyPokemonRenegade.isOriginal(source))) {
                return 3;
            }
            boolean boundless = DiyPokemonBoundless.is(rom);
            if (boundless) DiyPokemonBoundless.useFairies();
            if (!inspect && !moveData) DiyPokemonRevival.apply(rom);
            DiyPokemonWildRules.namedZones = DiyPokemonKalos3ds.is(rom);
            DiyPokemonWildRules.rememberVanilla(rom);
            DiyPokemonLevelCurve.use(rom);
            if (!inspect && !moveData) DiyPokemonDistinct.start(selected, seed);
            if (moveData) {
                if (placeData) {
                    DiyPokemonPlaces.print(rom, source);
                    return 0;
                }
                if (speciesData) {
                    DiyPokemonSpecies.print(rom);
                    return 0;
                }
                if (!(rom instanceof Gen6RomHandler) && !DiyPokemonPlatinum.is(rom) && !boundless) return 2;
                if (leaderData) DiyPokemonLeaderData.print(rom);
                else DiyPokemonMoveData.write(rom, args[3]);
                return 0;
            }
        } catch (IOException error) {
            error.printStackTrace();
            return 5;
        } catch (RuntimeException error) {
            error.printStackTrace();
            return 3;
        }

        Set<String> available = availableOptions(rom);
        if (cap3ds != null) {
            available.add("LevelCap");
            available.add("StartingRareCandies");
            available.add(DiyPokemonEviolite.OPTION);
            // X and Y have the battle style getter too, and Launcher DIY reads their save blocks through Azahar's
            // RPC (Showdown export and save reminder).
            if (DiyPokemonGymRules.supports(rom)) {
                available.add("FixedBattleStyle");
                available.add("ShowdownExport");
                available.add("SaveReminder"); // Launcher DIY only: nothing to change in the ROM.
            }
            if (DiyPokemonGyms3ds.supports(rom)) {
                available.add("RotatingTeam"); // Launcher DIY only as well.
                available.add("GymWheel");
                available.add("MedalCards");
            }
            if (DiyPokemonGymRules.isHoenn3ds(rom)) {
                available.add("BothBikes"); // Launcher DIY only as well.
                available.add("NuzlockeAssist");
                available.add("NuzlockeDuplicates");
                available.add("HealingAfterOpponent");
            }
            if (DiyPokemonKalos3ds.is(rom))
                available.addAll(Arrays.asList("HealingAfterOpponent", "NuzlockeAssist", "NuzlockeDuplicates"));
        }
        if (permadeathSupported) available.add("Permadeath");
        if (wonderSupported) available.add("WonderTrades");
        if (wonderSupported) available.add("LeagueRules");
        if (wonderSupported) available.add("PoliticalNpcs");
        if (wonderSupported) available.add("GiftItems");
        if (wonderSupported) available.addAll(Arrays.asList("HeartScales", "MartRareCandies", "ShinyRate", "ForgetHms", "FastEggs", "FieldHms", "Vials", "QuickBalls"));
        if (kalosSupported && DiyPokemonKalos3ds.is(rom)) available.add("WonderTrades");
        if (kalosSupported && DiyPokemonKalos3ds.is(rom))
            available.addAll(Arrays.asList("HeartScales", "MartRareCandies", "ShinyRate", "ForgetHms", "FastEggs", "GiftItems", "PoliticalNpcs", "FieldHms", "Vials", "LeagueRules", "QuickBalls"));
        if (kalosSupported && DiyPokemonKalos3ds.supportsSsLink(rom)) available.add("SsLink");
        available.add("GymPowerCurve");
        available.add("FasterLevels");
        // Generations 1 and 2 keep each trainer in its place of the ROM: no room for more Pokemon or for moves of their own.
        if (rom.generationOfPokemon() > 2) available.addAll(Arrays.asList("BossTeams", "TrainerRandomMoves"));
        if (rom.generationOfPokemon() == 4 && DiyPokemonLevelCapGen4.supports(rom.getROMCode(), source)) {
            available.add("LevelCap");
            available.add("StartingRareCandies");
            if (DiyPokemonPlatinum.is(rom)) available.addAll(DiyPokemonPlatinum.OPTIONS);
            else if (DiyPokemonPlatinum.isDiamondOrPearl(rom) || DiyPokemonPlatinum.isHeartGold(rom)) available.addAll(DiyPokemonPlatinum.DIAMOND_OPTIONS);
        }
        if (DiyPokemonBoundless.is(rom)) DiyPokemonBoundless.limit(available);
        if (DiyPokemonBoundless.isUnova(rom)) available.addAll(DiyPokemonBoundless.UNOVA_OPTIONS);
        if (inspect) {
            System.out.println("DIY_OPTIONS " + String.join(",", available));
            return 0;
        }

        if (!available.containsAll(selected)
                || (selected.contains("SsLink") && !Collections.disjoint(selected, NOT_IN_SS_LINK))
                || (selected.contains("NuzlockeDuplicates") && !selected.contains("NuzlockeAssist"))
                || (!selected.contains("WildEncounters") &&
                    (selected.contains("SimilarWild") || selected.contains("NoWildLegendaries") ||
                     selected.contains("WildEvolutionLevels") || selected.contains("WildPowerCurve") ||
                     selected.contains("WildVariety")))
                || DiyPokemonDifficulty.count(selected) > 1
                || (selected.contains("TwoEvolutionStarters") && !selected.contains("Starters"))
                || (!selected.contains("Trainers") &&
                    (selected.contains("SimilarTrainers") || selected.contains("NoTrainerLegendaries") ||
                     selected.contains("GymPowerCurve") || selected.contains("TrainerRandomMoves") ||
                     selected.contains("BossTeams")))
                || (selected.contains("FasterLevels") &&
                    (!selected.contains("Trainers") || !selected.contains("WildEncounters")))
                || (selected.contains("RivalStarter") && !selected.contains("Trainers") && !selected.contains("Starters"))) {
            return 4;
        }

        Settings settings = configure(rom, selected);
        if (selected.contains("LevelEvolutions")) DiyPokemonPlainEvolutions.apply(rom);
        ResourceBundle strings = ResourceBundle.getBundle("com.dabomstew.pkrandom.newgui.Bundle", Locale.ROOT);
        new Randomizer(settings, rom, strings, false).randomize(args[3], System.out, seed);
        // The games of the Nintendo DS whose saves Launcher DIY reads.
        boolean ds = DiyPokemonPlatinum.is(rom) || DiyPokemonBoundless.is(rom);
        if (selected.contains("WonderTrades") && rom.generationOfPokemon() > 5) {
            try {
                DiyPokemonWonderTrade3ds.writePool(rom, args[3]);
            } catch (IOException error) {
                throw new RandomizerIOException(error);
            }
        }
        boolean levelCap = selected.contains("LevelCap");
        boolean candies = selected.contains("StartingRareCandies");
        boolean permadeath = selected.contains("Permadeath");
        // In SS Link the app only looks at the game, which needs nothing of its own for it.
        boolean nuzlocke = selected.contains("NuzlockeAssist") && !selected.contains("SsLink");
        boolean healing = selected.contains("HealingAfterOpponent");
        boolean heartScales = selected.contains("HeartScales");
        boolean shiny = selected.contains("ShinyRate");
        boolean freeMart = selected.contains("MartRareCandies");
        boolean fieldHms = selected.contains("FieldHms");
        boolean vials = selected.contains("Vials") && (DiyPokemonGymRules.isHoenn3ds(rom) || DiyPokemonKalos3ds.is(rom));
        if (rom instanceof Gen6RomHandler || ds) {
            try {
                DiyPokemonMoveData.write(rom, args[3]);
            } catch (IOException error) {
                throw new RandomizerIOException(error);
            }
        }
        if (rom instanceof Gen6RomHandler || ds) {
            try {
                if (selected.contains("FasterLevels")) DiyPokemonLevelCurve.writeSidecar(args[3]);
                else if (ds) DiyPokemonLevelCurve.writeSidecar(args[3], DiyPokemonLevelCurve.caps(false));
                // Launcher DIY knows Omega Ruby's caps; Pokémon Y brings its own.
                else if (DiyPokemonKalos3ds.is(rom)) DiyPokemonLevelCurve.writeSidecar(args[3], DiyPokemonKalos3ds.CAPS);
                else Files.deleteIfExists(new File(DiyPokemonLevelCurve.sidecarPath(args[3])).toPath());
            } catch (IOException error) {
                throw new RandomizerIOException(error);
            }
        }
        if (selected.contains("LeagueRules") && DiyPokemonOras3ds.leagueShop != null) {
            try {
                DiyPokemonOras3ds.writeLeagueSidecar(rom, args[3], DiyPokemonKalos3ds.is(rom)
                    ? DiyPokemonKalos3ds.LEAGUE_TRAINERS : DiyPokemonOras3ds.LEAGUE_TRAINERS);
            } catch (IOException error) {
                throw new RandomizerIOException(error);
            }
        }
        if (rom instanceof Gen6RomHandler && rom.hasMegaEvolutions()) {
            try {
                DiyPokemonMegaStones.writeSidecar(rom, seed, args[3]);
            } catch (IOException error) {
                throw new RandomizerIOException(error);
            }
        }
        if (vials) {
            try {
                DiyPokemonVials3ds.writeSidecar(args[3]);
            } catch (IOException error) {
                throw new RandomizerIOException(error);
            }
        }
        if ((selected.contains("RotatingTeam") || selected.contains("GymWheel") || selected.contains("MedalCards")) && DiyPokemonGyms3ds.supports(rom)) {
            try {
                DiyPokemonGyms3ds.writeSidecar(rom, args[3], selected.contains("RotatingTeam"), selected.contains("GymWheel"),
                    selected.contains("MedalCards"), selected.contains("LevelCap"), selected.contains("Permadeath"));
            } catch (IOException error) {
                throw new RandomizerIOException(error);
            }
        }
        if (cap3ds != null && (levelCap || candies || heartScales || permadeath || nuzlocke || healing || shiny || freeMart || fieldHms || vials)) {
            try {
                cap3ds.finish(args[3], levelCap, candies, heartScales, permadeath, nuzlocke, healing || nuzlocke, shiny, freeMart,
                    fieldHms, vials);
            } catch (IOException error) {
                throw new RandomizerIOException(error);
            }
        }
        return 0;
    }

    private static DiyPokemonLevelCap3ds inspect3dsCap(String source, String title) {
        try {
            return DiyPokemonLevelCap3ds.inspect(source, title);
        } catch (IOException error) {
            System.err.println("3DS level cap unavailable: " + error.getMessage());
            return null;
        }
    }

    private static boolean inspect3dsPermadeath(String source, String title) {
        try {
            return DiyPokemonPermadeath3ds.supports(source, title);
        } catch (IOException error) {
            System.err.println("3DS permadeath unavailable: " + error.getMessage());
            return false;
        }
    }

    private static RomHandler createHandler(RomHandler.Factory format, String source, Set<String> selected, long seed,
                                            DiyPokemonLevelCap3ds cap3ds, boolean permadeathSupported,
                                            boolean wonderSupported, boolean kalosSupported) {
        DiyPokemonWildRules wildRules = new DiyPokemonWildRules(selected, seed);
        DiyPokemonCommonRules rules = new DiyPokemonCommonRules(selected, seed, wildRules);
        boolean learnsets = selected.contains("Learnsets");
        boolean levelCap = selected.contains("LevelCap");
        boolean candies = selected.contains("StartingRareCandies");
        // Its patch Following Renegade Platinum needs it always, also to read a variant.
        DiyPokemonPlatinum.Game sinnoh = format instanceof Gen4RomHandler.Factory ? DiyPokemonPlatinum.game(source) : null;
        if (sinnoh == DiyPokemonPlatinum.PLATINUM ? selected.isEmpty() ||
                !Collections.disjoint(selected, DiyPokemonPlatinum.OPTIONS) || DiyPokemonRenegade.isOriginal(source)
            : sinnoh != null && !Collections.disjoint(selected, DiyPokemonPlatinum.DIAMOND_OPTIONS)) {
            return new DiyPokemonPlatinumRom(sinnoh, selected, seed, rules);
        }
        if (format instanceof Gen4RomHandler.Factory) {
            return new DiyPokemonLevelCapGen4(levelCap, candies, 0, selected.contains("FasterLevels")) {
                @Override
                public com.dabomstew.pkrandom.pokemon.ItemList getAllowedItems() {
                    return DiyPokemonRevival.without(this, super.getAllowedItems());
                }

                @Override
                public com.dabomstew.pkrandom.pokemon.ItemList getNonBadItems() {
                    return DiyPokemonRevival.without(this, super.getNonBadItems());
                }

                @Override
                public List<Integer> getRegularShopItems() {
                    return DiyPokemonRevival.without(this, super.getRegularShopItems());
                }

                @Override
                public void setEncounters(boolean timed, List<EncounterSet> areas) {
                    rules.wild(this, areas);
                    super.setEncounters(timed, areas);
                }

                @Override
                public List<Trainer> getTrainers() {
                    return rules.read(super.getTrainers());
                }

                @Override
                public void setTrainers(List<Trainer> trainers, boolean doubleBattleMode) {
                    rules.teams(this, trainers);
                    super.setTrainers(trainers, doubleBattleMode);
                }

                @Override
                public boolean setStarters(List<Pokemon> starters) {
                    return super.setStarters(rules.starters(this, starters));
                }

                @Override
                public boolean setStaticPokemon(List<StaticEncounter> encounters) {
                    rules.statics(this, encounters);
                    return super.setStaticPokemon(encounters);
                }

                @Override
                public void setIngameTrades(List<IngameTrade> trades) {
                    rules.trades(this, trades, getIngameTrades());
                    super.setIngameTrades(trades);
                }

                @Override
                public void setMovesLearnt(Map<Integer, List<MoveLearnt>> learnsets) {
                    super.setMovesLearnt(rules.learnsets(this, learnsets));
                }

                @Override
                public void setShopItems(Map<Integer, Shop> shops) {
                    super.setShopItems(rules.shops(this, shops));
                }

                @Override
                protected void savingROM() {
                    rules.saving(this);
                    super.savingROM();
                }
            };
        }
        DiyPokemonBoundless.Game unova = format instanceof Gen5RomHandler.Factory ? DiyPokemonBoundless.game(source) : null;
        if (unova == DiyPokemonBoundless.BOUNDLESS || unova != null && !Collections.disjoint(selected, DiyPokemonBoundless.UNOVA_OPTIONS))
            return new DiyPokemonBoundlessRom(unova, selected, seed, rules);
        if (format instanceof Gen5RomHandler.Factory) {
            return new DiyPokemonLevelCapDs(levelCap, candies, selected.contains("FasterLevels")) {
                @Override
                public com.dabomstew.pkrandom.pokemon.ItemList getAllowedItems() {
                    return DiyPokemonRevival.without(this, super.getAllowedItems());
                }

                @Override
                public com.dabomstew.pkrandom.pokemon.ItemList getNonBadItems() {
                    return DiyPokemonRevival.without(this, super.getNonBadItems());
                }

                @Override
                public List<Integer> getRegularShopItems() {
                    return DiyPokemonRevival.without(this, super.getRegularShopItems());
                }

                @Override
                public void setEncounters(boolean timed, List<EncounterSet> areas) {
                    rules.wild(this, areas);
                    super.setEncounters(timed, areas);
                }

                @Override
                public List<Trainer> getTrainers() {
                    return rules.read(super.getTrainers());
                }

                @Override
                public void setTrainers(List<Trainer> trainers, boolean doubleBattleMode) {
                    rules.teams(this, trainers);
                    super.setTrainers(trainers, doubleBattleMode);
                }

                @Override
                public boolean setStarters(List<Pokemon> starters) {
                    return super.setStarters(rules.starters(this, starters));
                }

                @Override
                public boolean setStaticPokemon(List<StaticEncounter> encounters) {
                    rules.statics(this, encounters);
                    return super.setStaticPokemon(encounters);
                }

                @Override
                public void setIngameTrades(List<IngameTrade> trades) {
                    rules.trades(this, trades, getIngameTrades());
                    DiyPokemonTradeTexts texts = DiyPokemonTradeTexts.read(this);
                    super.setIngameTrades(trades);
                    if (texts != null) texts.write();
                }

                @Override
                public void setMovesLearnt(Map<Integer, List<MoveLearnt>> learnsets) {
                    super.setMovesLearnt(rules.learnsets(this, learnsets));
                }

                @Override
                public void setShopItems(Map<Integer, Shop> shops) {
                    super.setShopItems(rules.shops(this, shops));
                }

                @Override
                protected void savingROM() {
                    rules.saving(this);
                    super.savingROM();
                }
            };
        }
        boolean wildMegaStones = selected.contains("WildMegaStones");
        boolean patch3dsCap = cap3ds != null && selected.contains("LevelCap");
        boolean patch3dsCandies = cap3ds != null && candies;
        boolean patch3dsPermadeath = permadeathSupported && selected.contains("Permadeath");
        boolean patch3dsNuzlocke = cap3ds != null && selected.contains("NuzlockeAssist") && !selected.contains("SsLink");
        boolean patch3dsHealing = cap3ds != null && selected.contains("HealingAfterOpponent");
        boolean patch3dsBattleStyle = cap3ds != null && selected.contains("FixedBattleStyle");
        boolean patch3dsWonder = (wonderSupported || kalosSupported) && selected.contains("WonderTrades");
        boolean patch3dsPolitics = (wonderSupported || kalosSupported) && selected.contains("PoliticalNpcs");
        boolean patch3dsGifts = (wonderSupported || kalosSupported) && selected.contains("GiftItems");
        boolean gymPowerCurve = selected.contains("GymPowerCurve");
        boolean trainerMoves = selected.contains("TrainerRandomMoves");
        boolean evolutionLevels = selected.contains("WildEvolutionLevels");
        boolean patch3dsScales = (wonderSupported || kalosSupported) && selected.contains("HeartScales");
        boolean patch3dsMart = (wonderSupported || kalosSupported) && selected.contains("MartRareCandies");
        boolean patch3dsQuickBalls = (wonderSupported || kalosSupported) && selected.contains("QuickBalls");
        boolean patch3dsShiny = (wonderSupported || kalosSupported) && selected.contains("ShinyRate");
        boolean patch3dsForgetHms = (wonderSupported || kalosSupported) && selected.contains("ForgetHms");
        boolean patch3dsFastEggs = (wonderSupported || kalosSupported) && selected.contains("FastEggs");
        boolean patch3dsFieldHms = (wonderSupported || kalosSupported) && selected.contains("FieldHms");
        boolean patch3dsLeague = (wonderSupported || kalosSupported) && selected.contains("LeagueRules");
        boolean ssLink = kalosSupported && selected.contains("SsLink");
        boolean patch3dsVials = (wonderSupported || kalosSupported) && selected.contains("Vials");
        boolean patch3dsEviolite = cap3ds != null && selected.contains(DiyPokemonEviolite.OPTION);
        boolean bossTeams = selected.contains("BossTeams");
        boolean fieldItems = selected.contains("FieldItems");
        boolean fasterLevels = selected.contains("FasterLevels");
        boolean noStaticLegendaries = selected.contains("NoStaticLegendaries");
        boolean randomStatics = selected.contains("StaticPokemon");
        DiyPokemonEvolutionLevels evolutions = new DiyPokemonEvolutionLevels(seed);
        // Every 3DS game goes through this handler: starters always get their Mega Stone.
        if (format instanceof Gen6RomHandler.Factory) {
            return new Gen6RomHandler(RandomSource.instance()) {
                private final Map<Integer, Integer> originalSize = new HashMap<>();
                private final Map<Integer, Integer> originalLevel = new HashMap<>();
                private Set<Integer> bannedItems;
                private final List<Pokemon> originalStatics = new ArrayList<>();
                private final Map<Integer, Pokemon> originalMegas = new java.util.TreeMap<>();
                private Pokemon lucario;
                private boolean staticsRaised, trainersRaised, wildRaised, staticsWritten, learnsetsWritten;

                // Once the types of this variant are decided, and before any trainer takes its moves from them.
                private void learnsets() {
                    if (learnsets && !learnsetsWritten) DiyPokemonLearnsets.apply(this, seed);
                    learnsetsWritten = true;
                }

                @Override
                public void setShopItems(Map<Integer, Shop> shops) {
                    super.setShopItems(rules.shops(this, shops));
                }

                private Set<Integer> bannedItems() {
                    if (bannedItems == null) bannedItems = DiyPokemonOras3ds.bannedItems(this);
                    return bannedItems;
                }

                @Override
                public com.dabomstew.pkrandom.pokemon.ItemList getAllowedItems() {
                    return DiyPokemonRevival.without(this, DiyPokemonOras3ds.ban(super.getAllowedItems(), bannedItems()));
                }

                @Override
                public com.dabomstew.pkrandom.pokemon.ItemList getNonBadItems() {
                    return DiyPokemonRevival.without(this, DiyPokemonOras3ds.ban(super.getNonBadItems(), bannedItems()));
                }

                @Override
                public List<Integer> getRegularShopItems() {
                    return DiyPokemonRevival.without(this, super.getRegularShopItems());
                }

                @Override
                public List<Trainer> getTrainers() {
                    List<Trainer> trainers = super.getTrainers();
                    if (originalSize.isEmpty())
                        for (Trainer trainer : trainers) {
                            originalSize.put(trainer.index, trainer.pokemon.size());
                            int level = 0;
                            for (com.dabomstew.pkrandom.pokemon.TrainerPokemon pokemon : trainer.pokemon)
                                level = Math.max(level, pokemon.level);
                            originalLevel.put(trainer.index, level);
                        }
                    return trainers;
                }

                @Override
                public void setTrainers(List<Trainer> trainers, boolean doubleBattleMode) {
                    if (bossTeams) DiyPokemonOras3ds.trimTeams(trainers, originalSize, originalLevel, kalosSupported);
                    if (fasterLevels && !trainersRaised) {
                        DiyPokemonLevelCurve.trainers(trainers);
                        trainersRaised = true;
                    }
                    rules.before(this, trainers);
                    if (gymPowerCurve) DiyPokemonGymRules.apply(this, trainers, originalLevel, selected, seed);
                    if (evolutionLevels) evolutions.trainers(this, trainers);
                    // Two different ones may have become the same.
                    if (selected.contains("Trainers")) DiyPokemonTrainerTeams.repeated(this, trainers, seed);
                    if (trainerMoves) DiyPokemonTrainerMoves.apply(this, trainers, seed);
                    learnsets();
                    rules.trainers(this, trainers);
                    super.setTrainers(trainers, doubleBattleMode);
                }

                @Override
                public List<StaticEncounter> getStaticPokemon() {
                    List<StaticEncounter> encounters = super.getStaticPokemon();
                    if (originalStatics.isEmpty())
                        for (StaticEncounter encounter : encounters) {
                            if (encounter.canMegaEvolve()) originalMegas.put(originalStatics.size(), encounter.pkmn);
                            originalStatics.add(encounter.pkmn);
                        }
                    return encounters;
                }

                @Override
                public boolean setStaticPokemon(List<StaticEncounter> encounters) {
                    staticsWritten = true;
                    if (fasterLevels && !staticsRaised) {
                        DiyPokemonLevelCurve.statics(encounters);
                        staticsRaised = true;
                    }
                    if (evolutionLevels) evolutions.statics(this, encounters);
                    if (noStaticLegendaries)
                        System.out.println("DIY static legendaries replaced " + DiyPokemonStatics.replaceLegendaries(this, encounters, seed));
                    if (randomStatics || noStaticLegendaries)
                        DiyPokemonStatics.keepMegas(this, encounters, originalMegas, randomStatics, seed);
                    System.out.println("DIY repeated lines replaced " + DiyPokemonDistinct.statics(this, encounters, originalMegas.keySet()));
                    if (wildMegaStones || randomStatics || noStaticLegendaries) DiyPokemonMegaStones.giveStatics(this, encounters, seed);
                    if (DiyPokemonKalos3ds.is(this) && DiyPokemonKalos3ds.LUCARIO < encounters.size())
                        lucario = encounters.get(DiyPokemonKalos3ds.LUCARIO).pkmn;
                    return super.setStaticPokemon(DiyPokemonStatics.formes(encounters));
                }

                @Override
                public boolean setStarters(List<Pokemon> starters) {
                    return super.setStarters(evolutionLevels ? evolutions.starters(this, starters, 5) : starters);
                }

                @Override
                public void setIngameTrades(List<IngameTrade> trades) {
                    if (evolutionLevels) evolutions.trades(this, trades, getIngameTrades());
                    DiyPokemonDistinct.trades(this, trades, getIngameTrades());
                    if (wildMegaStones) DiyPokemonMegaStones.giveTrades(this, trades, seed);
                    super.setIngameTrades(trades);
                }

                @Override
                public void setEncounters(boolean timed, List<EncounterSet> areas) {
                    // Pokémon Y shares the zone encounter memory of Omega Ruby: same grouping and species limit.
                    // The events come first: the wild Pokémon cannot be any of them.
                    if (noStaticLegendaries && !staticsWritten) setStaticPokemon(getStaticPokemon());
                    boolean hoenn = getROMName().contains("Omega Ruby") || getROMName().contains("Alpha Sapphire") ||
                        DiyPokemonKalos3ds.is(this);
                    if (fasterLevels && !wildRaised) {
                        DiyPokemonLevelCurve.wild(areas);
                        wildRaised = true;
                    }
                    DiyPokemonWildRules.uniformHordes(areas);
                    wildRules.apply(this, areas, hoenn);
                    if (evolutionLevels) evolutions.wild(areas);
                    if (hoenn) DiyPokemonWildRules.limitZoneSpecies(areas);
                    super.setEncounters(timed, areas);
                }

                @Override
                protected void savingROM() throws IOException {
                    learnsets();
                    // Without random static Pokémon the randomizer never writes them: replace their legendaries here.
                    if (noStaticLegendaries && !staticsWritten) setStaticPokemon(getStaticPokemon());
                    // Without random static Pokémon the randomizer never writes them: raise their levels here.
                    if (fasterLevels && !staticsRaised) {
                        List<StaticEncounter> statics = getStaticPokemon();
                        DiyPokemonLevelCurve.statics(statics);
                        staticsRaised = true;
                        super.setStaticPokemon(DiyPokemonStatics.formes(statics));
                    }
                    if (wildMegaStones) {
                        DiyPokemonMegaStones.giveWild(this, seed);
                        // Every Pokemon already brings its stone: none lies on the ground.
                        setFieldItems(DiyPokemonMegaStones.withoutGroundStones(this, getFieldItems(), seed));
                    }
                    if (fieldItems) setFieldItems(DiyPokemonOras3ds.groundItems(this, getFieldItems(), seed));
                    // Every TM is obtained once at most: on the ground, from a townsperson or in a TM shop (four in Hoenn and in Kalos).
                    String giftZones = kalosSupported ? DiyPokemonKalos3ds.ZONES : DiyPokemonGiftItems3ds.ZONES;
                    java.util.Set<Integer> takenTms = new java.util.HashSet<>();
                    if (fieldItems && (wonderSupported || kalosSupported)) {
                        java.util.Set<Integer> given = patch3dsGifts ? DiyPokemonGiftItems3ds.keptTms()
                            : DiyPokemonGiftItems3ds.givenTms(readGARC(giftZones, true), this);
                        setFieldItems(DiyPokemonOras3ds.uniqueGroundTms(getFieldItems(), given, seed));
                    }
                    for (int item : getFieldItems()) if (DiyPokemonOras3ds.isTm(item)) takenTms.add(item);
                    if (supportsStarterHeldItems()) giveStarterMegaStones(this, seed);
                    if (patch3dsWonder && kalosSupported) DiyPokemonWonderTrade3ds.prepareKalos(this);
                    else if (patch3dsWonder) DiyPokemonWonderTrade3ds.prepare(this);
                    super.savingROM();
                    if (selected.contains("Shops") && DiyPokemonGymRules.isHoenn3ds(this)) {
                        byte[] code = readCode();
                        int[] tms = DiyPokemonOras3ds.slateportTms(code, seed, takenTms);
                        for (int tm : tms) takenTms.add(tm);
                        System.out.println("DIY Slateport TMs " + java.util.Arrays.toString(tms));
                        tms = DiyPokemonOras3ds.tmShops(code, seed, takenTms);
                        for (int tm : tms) takenTms.add(tm);
                        writeCode(code);
                        System.out.println("DIY Mauville and Lilycove TMs " + java.util.Arrays.toString(tms));
                    }
                    if (selected.contains("Shops") && kalosSupported) {
                        byte[] code = readCode();
                        int[] tms = DiyPokemonKalos3ds.tmShops(code, seed, takenTms);
                        for (int tm : tms) takenTms.add(tm);
                        writeCode(code);
                        System.out.println("DIY Kalos TM shops " + java.util.Arrays.toString(tms));
                    }
                    if (patch3dsGifts) {
                        GARCArchive zones = readGARC(giftZones, true);
                        System.out.println("DIY gift items " + DiyPokemonGiftItems3ds.apply(zones, this, seed, takenTms, null));
                        writeGARC(giftZones, zones);
                    }
                    if ((patch3dsPolitics || patch3dsWonder) && kalosSupported) {
                        GARCArchive story = readGARC(DiyPokemonPoliticalNpcs3ds.KALOS_SPANISH_STORY, true);
                        GARCArchive strings = readGARC(DiyPokemonPoliticalNpcs3ds.KALOS_SPANISH_STRINGS, true);
                        if (patch3dsPolitics) {
                        java.util.Set<Integer> roles = new java.util.HashSet<>();
                        for (Trainer trainer : getTrainers()) if (trainer.tag != null) roles.add(trainer.index);
                        int lines = DiyPokemonPoliticalNpcs3ds.applyKalos(readGARC(DiyPokemonPoliticalNpcs3ds.KALOS_ZONES, true),
                            readGARC(DiyPokemonPoliticalNpcs3ds.KALOS_ENGLISH_STORY, true), story,
                            readGARC(DiyPokemonPoliticalNpcs3ds.KALOS_ENGLISH_STRINGS, true), strings,
                            readGARC(DiyPokemonPoliticalNpcs3ds.KALOS_TRAINER_LINES, true).getFile(1), roles, seed);
                        System.out.println("DIY political lines " + lines);
                        }
                        if (patch3dsWonder) DiyPokemonWonderTrade3ds.patchSpanishKalos(story, strings);
                        writeGARC(DiyPokemonPoliticalNpcs3ds.KALOS_SPANISH_STORY, story);
                        writeGARC(DiyPokemonPoliticalNpcs3ds.KALOS_SPANISH_STRINGS, strings);
                    } else if (patch3dsWonder || patch3dsPolitics) {
                        GARCArchive story = readGARC(DiyPokemonWonderTrade3ds.SPANISH_STORY, true);
                        GARCArchive strings = readGARC(DiyPokemonWonderTrade3ds.SPANISH_STRINGS, true);
                        if (patch3dsPolitics) {
                            int lines = DiyPokemonPoliticalNpcs3ds.apply(readGARC(DiyPokemonPoliticalNpcs3ds.ZONES, true),
                                readGARC(DiyPokemonPoliticalNpcs3ds.ENGLISH_STORY, true), story,
                                readGARC(DiyPokemonPoliticalNpcs3ds.ENGLISH_STRINGS, true), strings,
                                readGARC(DiyPokemonPoliticalNpcs3ds.TRAINER_OFFSETS, true).getFile(0), seed);
                            System.out.println("DIY political lines " + lines);
                        }
                        if (patch3dsWonder) DiyPokemonWonderTrade3ds.patchSpanish(story, strings);
                        writeGARC(DiyPokemonWonderTrade3ds.SPANISH_STORY, story);
                        writeGARC(DiyPokemonWonderTrade3ds.SPANISH_STRINGS, strings);
                    }
                    // After the political lines, so that they cannot take a line of this scene.
                    if (lucario != null && lucario.number != DiyPokemonKalos3ds.LUCARIO_SPECIES) {
                        for (String path : new String[] {DiyPokemonPoliticalNpcs3ds.KALOS_SPANISH_STORY,
                                                         DiyPokemonPoliticalNpcs3ds.KALOS_ENGLISH_STORY}) {
                            GARCArchive story = readGARC(path, true);
                            DiyPokemonKalos3ds.renameLucario(story, lucario.name, path.equals(DiyPokemonPoliticalNpcs3ds.KALOS_SPANISH_STORY));
                            writeGARC(path, story);
                        }
                    }
                    if (patch3dsCap || patch3dsCandies || patch3dsPermadeath || patch3dsNuzlocke || patch3dsHealing ||
                        patch3dsBattleStyle || patch3dsWonder || patch3dsScales || patch3dsMart || patch3dsShiny ||
                        patch3dsForgetHms || patch3dsFastEggs || patch3dsFieldHms || patch3dsLeague || patch3dsVials ||
                        patch3dsQuickBalls || ssLink) {
                        boolean sapphire = DiyPokemonAlphaSapphire.is(this);
                        byte[] original = readCode();
                        byte[] code = sapphire ? DiyPokemonAlphaSapphire.toOmega(original) : original;
                        byte[] crr = patch3dsCap || patch3dsPermadeath || patch3dsHealing || patch3dsNuzlocke ||
                            patch3dsForgetHms || patch3dsFastEggs || patch3dsFieldHms ? readFile(DiyPokemonLevelCap3ds.CRR) : null;
                        byte[] field = patch3dsCap || patch3dsNuzlocke || patch3dsFastEggs || patch3dsFieldHms
                            ? readFile(DiyPokemonLevelCap3ds.DAY_CARE_FILE) : null;
                        byte[] battle = patch3dsCap || patch3dsHealing || patch3dsNuzlocke || patch3dsForgetHms
                            ? readFile(cap3ds.battleFile()) : null;
                        if (ssLink) cap3ds.prepareSsLink(code);
                        if (patch3dsCap) {
                            if (fasterLevels) cap3ds.useLevels(DiyPokemonLevelCurve.caps());
                            cap3ds.patch(code, battle, crr);
                            cap3ds.patchDayCare(field, crr);
                        }
                        if (patch3dsCandies || patch3dsScales || patch3dsVials)
                            cap3ds.patchStartingItems(code, patch3dsCap, patch3dsCandies, patch3dsScales, patch3dsVials);
                        if (kalosSupported) {
                            if (patch3dsMart || patch3dsLeague || patch3dsQuickBalls)
                                DiyPokemonOras3ds.martListsKalos(code, patch3dsMart, patch3dsLeague, patch3dsQuickBalls);
                        } else if (patch3dsMart || patch3dsLeague || patch3dsQuickBalls) {
                            DiyPokemonOras3ds.martLists(code, patch3dsMart, patch3dsLeague, patch3dsQuickBalls);
                            if (patch3dsMart) DiyPokemonOras3ds.freeItemQuantity(code);
                        }
                        if (patch3dsShiny) {
                            if (kalosSupported) DiyPokemonOras3ds.shinyRate(code,
                                ssLink ? DiyPokemonLevelCap3ds.LINK_SHINY_AT : DiyPokemonKalos3ds.SHINY_AT);
                            else DiyPokemonOras3ds.shinyRate(code);
                        }
                        if (patch3dsPermadeath) {
                            byte[] box = readFile(DiyPokemonPermadeath3ds.BOX);
                            String itemPath = DiyPokemonPermadeath3ds.items(kalosSupported);
                            byte[] items = readFile(itemPath);
                            if (kalosSupported) DiyPokemonPermadeath3ds.patchKalos(code, box, items, crr);
                            else DiyPokemonPermadeath3ds.patch(code, box, items, crr);
                            if (patch3dsMart && kalosSupported)
                                DiyPokemonOras3ds.rareCandyPrice(items, DiyPokemonKalos3ds.CANDY_PRICE);
                            else if (patch3dsMart) DiyPokemonOras3ds.freeRareCandies(items);
                            writeFile(DiyPokemonPermadeath3ds.BOX, box);
                            writeFile(itemPath, items);
                        } else if (patch3dsMart && kalosSupported) {
                            byte[] items = readFile(DiyPokemonKalos3ds.ITEM_DATA);
                            DiyPokemonOras3ds.rareCandyPrice(items, DiyPokemonKalos3ds.CANDY_PRICE);
                            writeFile(DiyPokemonKalos3ds.ITEM_DATA, items);
                        } else if (patch3dsMart) {
                            byte[] items = readFile(DiyPokemonOras3ds.ITEM_DATA);
                            DiyPokemonOras3ds.freeRareCandies(items);
                            writeFile(DiyPokemonOras3ds.ITEM_DATA, items);
                        }
                        if (patch3dsNuzlocke && kalosSupported) {
                            DiyPokemonNuzlocke3ds.patchKalos(code);
                        } else if (patch3dsNuzlocke) {
                            DiyPokemonNuzlocke3ds.patch(code);
                            DiyPokemonNuzlocke3ds.patchBanner(field, crr, getEncounters(false));
                        }
                        if ((patch3dsHealing || patch3dsNuzlocke) && kalosSupported)
                            DiyPokemonHealing3ds.patchKalos(code, battle, crr, patch3dsNuzlocke, patch3dsHealing);
                        else if (patch3dsHealing || patch3dsNuzlocke)
                            DiyPokemonHealing3ds.patch(code, battle, crr, patch3dsNuzlocke, patch3dsHealing);
                        if (patch3dsBattleStyle && kalosSupported)
                            DiyPokemonBattleStyle3ds.patch(code, DiyPokemonKalos3ds.BATTLE_STYLE_GETTER);
                        else if (patch3dsBattleStyle) DiyPokemonBattleStyle3ds.patch(code);
                        if (patch3dsWonder && kalosSupported) DiyPokemonWonderTrade3ds.patchCodeKalos(code, this,
                            DiyPokemonMegaStones.choices(this, seed), fasterLevels ? DiyPokemonLevelCurve.caps() : DiyPokemonKalos3ds.CAPS);
                        else if (patch3dsWonder) DiyPokemonWonderTrade3ds.patchCode(code);
                        if (patch3dsForgetHms) {
                            byte[] screen = readFile(DiyPokemonOras3ds.MOVE_FORGET_FILE);
                            if (kalosSupported)
                                DiyPokemonOras3ds.forgetHms(screen, battle, crr, DiyPokemonKalos3ds.FORGET_SCREEN,
                                    DiyPokemonKalos3ds.FORGET_BATTLE);
                            else DiyPokemonOras3ds.forgetHms(screen, battle, crr);
                            writeFile(DiyPokemonOras3ds.MOVE_FORGET_FILE, screen);
                        }
                        if (patch3dsFieldHms) {
                            byte[] party = readFile(DiyPokemonFieldHms3ds.PARTY_FILE);
                            if (kalosSupported) DiyPokemonFieldHms3ds.patchKalos(code, field, party, crr);
                            else DiyPokemonFieldHms3ds.patch(code, field, party, crr, sapphire);
                            writeFile(DiyPokemonFieldHms3ds.PARTY_FILE, party);
                            if (!kalosSupported) {
                                byte[] crs = readFile(DiyPokemonFieldHms3ds.STATIC_FILE);
                                DiyPokemonFieldHms3ds.extendStaticText(crs, sapphire);
                                writeFile(DiyPokemonFieldHms3ds.STATIC_FILE, crs);
                            }
                        }
                        if (patch3dsFastEggs) {
                            String path = kalosSupported ? DiyPokemonKalos3ds.PERSONAL : DiyPokemonOras3ds.PERSONAL;
                            GARCArchive personal = readGARC(path, true);
                            if (kalosSupported)
                                DiyPokemonOras3ds.fastEggs(field, crr, personal, DiyPokemonKalos3ds.EGG_CYCLE_CHECK);
                            else DiyPokemonOras3ds.fastEggs(field, crr, personal);
                            writeGARC(path, personal);
                        }
                        if (patch3dsLeague) {
                            // Full Restore and Max Elixir for 10 ₽; only the League list sells them (Launcher DIY shows that list there).
                            String itemData = kalosSupported ? DiyPokemonKalos3ds.ITEM_DATA : DiyPokemonOras3ds.ITEM_DATA;
                            byte[] items = readFile(itemData);
                            DiyPokemonOras3ds.itemPrice(items, DiyPokemonOras3ds.FULL_RESTORE, 1);
                            DiyPokemonOras3ds.itemPrice(items, DiyPokemonOras3ds.MAX_ELIXIR, 1);
                            writeFile(itemData, items);
                        }
                        if (patch3dsVials) {
                            // The Casteliacone becomes the Vial; Launcher DIY heals the party and refills it.
                            String itemData = kalosSupported ? DiyPokemonKalos3ds.ITEM_DATA : DiyPokemonOras3ds.ITEM_DATA;
                            String spanishPath = kalosSupported ? DiyPokemonPoliticalNpcs3ds.KALOS_SPANISH_STRINGS
                                : DiyPokemonWonderTrade3ds.SPANISH_STRINGS;
                            String englishPath = kalosSupported ? DiyPokemonPoliticalNpcs3ds.KALOS_ENGLISH_STRINGS
                                : DiyPokemonPoliticalNpcs3ds.ENGLISH_STRINGS;
                            byte[] items = readFile(itemData);
                            DiyPokemonVials3ds.patchItem(items, kalosSupported);
                            writeFile(itemData, items);
                            GARCArchive spanish = readGARC(spanishPath, true);
                            GARCArchive english = readGARC(englishPath, true);
                            DiyPokemonVials3ds.patchText(spanish, english, kalosSupported);
                            writeGARC(spanishPath, spanish);
                            writeGARC(englishPath, english);
                        }
                        if (battle != null) writeFile(cap3ds.battleFile(), battle);
                        if (field != null) writeFile(DiyPokemonLevelCap3ds.DAY_CARE_FILE, field);
                        if (crr != null) writeFile(DiyPokemonLevelCap3ds.CRR, crr);
                        writeCode(sapphire ? DiyPokemonAlphaSapphire.fromOmega(code, original) : code);
                    }
                    if (patch3dsEviolite) {
                        byte[] code = readCode();
                        DiyPokemonEviolite.patch3ds(code);
                        writeCode(code);
                    }
                }
            };
        }
        if (format instanceof Gen7RomHandler.Factory) {
            return new Gen7RomHandler(RandomSource.instance()) {
                @Override
                public com.dabomstew.pkrandom.pokemon.ItemList getAllowedItems() {
                    return DiyPokemonRevival.without(this, super.getAllowedItems());
                }

                @Override
                public com.dabomstew.pkrandom.pokemon.ItemList getNonBadItems() {
                    return DiyPokemonRevival.without(this, super.getNonBadItems());
                }

                @Override
                public List<Integer> getRegularShopItems() {
                    return DiyPokemonRevival.without(this, super.getRegularShopItems());
                }

                @Override
                public void setEncounters(boolean timed, List<EncounterSet> areas) {
                    rules.wild(this, areas);
                    super.setEncounters(timed, areas);
                }

                @Override
                public List<Trainer> getTrainers() {
                    return rules.read(super.getTrainers());
                }

                @Override
                public void setTrainers(List<Trainer> trainers, boolean doubleBattleMode) {
                    rules.ownLearnsets(this);
                    rules.teams(this, trainers);
                    super.setTrainers(trainers, doubleBattleMode);
                }

                @Override
                public boolean setStarters(List<Pokemon> starters) {
                    return super.setStarters(rules.starters(this, starters));
                }

                @Override
                public boolean setStaticPokemon(List<StaticEncounter> encounters) {
                    rules.statics(this, encounters);
                    return super.setStaticPokemon(encounters);
                }

                @Override
                public void setIngameTrades(List<IngameTrade> trades) {
                    rules.trades(this, trades, getIngameTrades());
                    super.setIngameTrades(trades);
                }

                @Override
                public void setShopItems(Map<Integer, Shop> shops) {
                    super.setShopItems(rules.shops(this, shops));
                }

                @Override
                protected void savingROM() {
                    rules.ownLearnsets(this);
                    rules.saving(this);
                    if (wildMegaStones) DiyPokemonMegaStones.giveWild(this, seed);
                    super.savingROM();
                    if (patch3dsCap || patch3dsCandies || patch3dsEviolite) {
                        try {
                            byte[] code = readCode();
                            if (patch3dsCap) {
                                if (fasterLevels) cap3ds.raiseTrials();
                                byte[] battle = readFile(cap3ds.battleFile());
                                byte[] crr = readFile(DiyPokemonLevelCap3ds.CRR);
                                cap3ds.patch(code, battle, crr);
                                writeFile(cap3ds.battleFile(), battle);
                                writeFile(DiyPokemonLevelCap3ds.CRR, crr);
                            }
                            if (patch3dsCandies) cap3ds.patchStartingItems(code, patch3dsCap, true, false);
                            if (patch3dsEviolite) DiyPokemonEviolite.patch3ds(code);
                            writeCode(code);
                        } catch (IOException error) {
                            throw new RandomizerIOException(error);
                        }
                    }
                }
            };
        }
        if (format instanceof Gen1RomHandler.Factory) {
            return new Gen1RomHandler(RandomSource.instance()) {
                @Override
                public com.dabomstew.pkrandom.pokemon.ItemList getAllowedItems() {
                    return DiyPokemonRevival.without(this, super.getAllowedItems());
                }

                @Override
                public com.dabomstew.pkrandom.pokemon.ItemList getNonBadItems() {
                    return DiyPokemonRevival.without(this, super.getNonBadItems());
                }

                @Override
                public List<Integer> getRegularShopItems() {
                    return DiyPokemonRevival.without(this, super.getRegularShopItems());
                }

                @Override
                public void setEncounters(boolean timed, List<EncounterSet> areas) {
                    rules.wild(this, areas);
                    super.setEncounters(timed, areas);
                }

                @Override
                public List<Trainer> getTrainers() {
                    return rules.read(super.getTrainers());
                }

                @Override
                public void setTrainers(List<Trainer> trainers, boolean doubleBattleMode) {
                    rules.teams(this, trainers);
                    super.setTrainers(trainers, doubleBattleMode);
                }

                @Override
                public boolean setStarters(List<Pokemon> starters) {
                    return super.setStarters(rules.starters(this, starters));
                }

                @Override
                public boolean setStaticPokemon(List<StaticEncounter> encounters) {
                    rules.statics(this, encounters);
                    return super.setStaticPokemon(encounters);
                }

                @Override
                public void setIngameTrades(List<IngameTrade> trades) {
                    rules.trades(this, trades, getIngameTrades());
                    super.setIngameTrades(trades);
                }

                @Override
                public void setMovesLearnt(Map<Integer, List<MoveLearnt>> learnsets) {
                    super.setMovesLearnt(rules.learnsets(this, learnsets));
                }

                @Override
                public void savingRom() {
                    rules.saving(this);
                    super.savingRom();
                }
            };
        }
        if (format instanceof Gen2RomHandler.Factory) {
            return new Gen2RomHandler(RandomSource.instance()) {
                @Override
                public com.dabomstew.pkrandom.pokemon.ItemList getAllowedItems() {
                    return DiyPokemonRevival.without(this, super.getAllowedItems());
                }

                @Override
                public com.dabomstew.pkrandom.pokemon.ItemList getNonBadItems() {
                    return DiyPokemonRevival.without(this, super.getNonBadItems());
                }

                @Override
                public List<Integer> getRegularShopItems() {
                    return DiyPokemonRevival.without(this, super.getRegularShopItems());
                }

                @Override
                public void setEncounters(boolean timed, List<EncounterSet> areas) {
                    rules.wild(this, areas);
                    super.setEncounters(timed, areas);
                }

                @Override
                public List<Trainer> getTrainers() {
                    return rules.read(super.getTrainers());
                }

                @Override
                public void setTrainers(List<Trainer> trainers, boolean doubleBattleMode) {
                    rules.teams(this, trainers);
                    super.setTrainers(trainers, doubleBattleMode);
                }

                @Override
                public boolean setStarters(List<Pokemon> starters) {
                    return super.setStarters(rules.starters(this, starters));
                }

                @Override
                public boolean setStaticPokemon(List<StaticEncounter> encounters) {
                    rules.statics(this, encounters);
                    return super.setStaticPokemon(encounters);
                }

                @Override
                public void setIngameTrades(List<IngameTrade> trades) {
                    rules.trades(this, trades, getIngameTrades());
                    super.setIngameTrades(trades);
                }

                @Override
                public void setMovesLearnt(Map<Integer, List<MoveLearnt>> learnsets) {
                    super.setMovesLearnt(rules.learnsets(this, learnsets));
                }

                @Override
                public void savingRom() {
                    rules.saving(this);
                    super.savingRom();
                }
            };
        }
        if (format instanceof Gen3RomHandler.Factory) {
            return new Gen3RomHandler(RandomSource.instance()) {
                @Override
                public com.dabomstew.pkrandom.pokemon.ItemList getAllowedItems() {
                    return DiyPokemonRevival.without(this, super.getAllowedItems());
                }

                @Override
                public com.dabomstew.pkrandom.pokemon.ItemList getNonBadItems() {
                    return DiyPokemonRevival.without(this, super.getNonBadItems());
                }

                @Override
                public List<Integer> getRegularShopItems() {
                    return DiyPokemonRevival.without(this, super.getRegularShopItems());
                }

                @Override
                public void setEncounters(boolean timed, List<EncounterSet> areas) {
                    rules.wild(this, areas);
                    super.setEncounters(timed, areas);
                }

                @Override
                public List<Trainer> getTrainers() {
                    return rules.read(super.getTrainers());
                }

                @Override
                public void setTrainers(List<Trainer> trainers, boolean doubleBattleMode) {
                    rules.teams(this, trainers);
                    super.setTrainers(trainers, doubleBattleMode);
                }

                @Override
                public boolean setStarters(List<Pokemon> starters) {
                    return super.setStarters(rules.starters(this, starters));
                }

                @Override
                public boolean setStaticPokemon(List<StaticEncounter> encounters) {
                    rules.statics(this, encounters);
                    return super.setStaticPokemon(encounters);
                }

                @Override
                public void setIngameTrades(List<IngameTrade> trades) {
                    rules.trades(this, trades, getIngameTrades());
                    super.setIngameTrades(trades);
                }

                @Override
                public void setMovesLearnt(Map<Integer, List<MoveLearnt>> learnsets) {
                    super.setMovesLearnt(rules.learnsets(this, learnsets));
                }

                @Override
                public void setShopItems(Map<Integer, Shop> shops) {
                    super.setShopItems(rules.shops(this, shops));
                }

                @Override
                public void savingRom() {
                    rules.saving(this);
                    super.savingRom();
                }
            };
        }
        return format.create(RandomSource.instance());
    }

    // A starter whose line (as evolved in this game) can Mega Evolve holds that Mega Stone from the start.
    // Lines with two stones (Charizard X/Y) get one of them chosen by the seed.
    static void giveStarterMegaStones(RomHandler rom, long seed) {
        Map<Pokemon, List<Integer>> stones = new HashMap<>();
        for (MegaEvolution mega : rom.getMegaEvolutions())
            if (mega.method == 1 && mega.argument > 0)
                stones.computeIfAbsent(mega.from, pokemon -> new ArrayList<>()).add(mega.argument);
        List<Pokemon> starters = rom.getStarters();
        List<Integer> items = new ArrayList<>(rom.getStarterHeldItems());
        for (int i = 0; i < starters.size() && i < items.size(); i++) {
            List<Integer> line = new ArrayList<>();
            java.util.ArrayDeque<Pokemon> queue = new java.util.ArrayDeque<>();
            Set<Pokemon> seen = new HashSet<>();
            queue.add(starters.get(i));
            while (!queue.isEmpty()) {
                Pokemon pokemon = queue.poll();
                if (pokemon == null || !seen.add(pokemon)) continue;
                line.addAll(stones.getOrDefault(pokemon, java.util.Collections.emptyList()));
                for (Evolution evolution : pokemon.evolutionsFrom) queue.add(evolution.to);
            }
            if (!line.isEmpty())
                items.set(i, line.get((int) Math.floorMod(seed ^ starters.get(i).number, (long) line.size())));
        }
        rom.setStarterHeldItems(items);
    }

    private static Set<String> availableOptions(RomHandler rom) {
        Set<String> options = new LinkedHashSet<>(Arrays.asList(
            "Starters", "WildEncounters", "Trainers", "Trades", "Types", "ShuffleStats", "Evolutions",
            "Learnsets", "MovePower", "MoveAccuracy", "MoveType", "MovePp", "Tms", "FieldItems",
            "SimilarWild", "SimilarTrainers", "NoWildLegendaries", "NoTrainerLegendaries", "RivalStarter",
            "LevelEvolutions", "EasierEvolutions", "EasierCatching",
            "TwoEvolutionStarters", "WildEvolutionLevels", "WildPowerCurve", "TmCompatibility", "WildVariety",
            "EasyRivals", "HardRivals", "ExtremeRivals"));
        if (rom.canChangeStaticPokemon()) options.add("StaticPokemon");
        if (rom.canChangeStaticPokemon()) options.add("NoStaticLegendaries");
        if (rom.abilitiesPerPokemon() > 0) options.addAll(Arrays.asList("Abilities", "Pickup"));
        if (rom.hasMoveTutors()) options.add("Tutors");
        if (rom.hasShopRandomization()) options.add("Shops");
        if (rom.hasPhysicalSpecialSplit()) options.add("MoveCategory");
        if (rom.generationOfPokemon() > 1) options.add("WildHeldItems");
        if (rom.generationOfPokemon() == 5 && DiyPokemonLevelCapDs.supports(rom.getROMCode())) {
            options.add("LevelCap");
            options.add("StartingRareCandies");
        }
        if (rom.hasMegaEvolutions() && rom.getMegaEvolutions().stream().anyMatch(mega -> mega.method == 1)) {
            options.add("WildMegaStones");
        }
        if (rom.generationOfPokemon() < 7) options.add("UniversalHms");
        if ((rom.miscTweaksAvailable() & MiscTweak.FASTEST_TEXT.getValue()) != 0) options.add("FastText");
        if ((rom.miscTweaksAvailable() & MiscTweak.RUNNING_SHOES_INDOORS.getValue()) != 0) options.add("IndoorRunning");
        return options;
    }

    private static Settings configure(RomHandler rom, Set<String> selected) {
        Settings settings = new Settings();
        settings.setRomName(rom.getROMName());
        settings.setSelectedEXPCurve(ExpCurve.MEDIUM_FAST);

        boolean starters = selected.contains("Starters");
        boolean wild = selected.contains("WildEncounters");
        boolean trainers = selected.contains("Trainers");
        boolean fixed = selected.contains("StaticPokemon");
        boolean trades = selected.contains("Trades");
        boolean twoEvolutions = selected.contains("TwoEvolutionStarters");
        settings.setStartersMod(!starters, false, starters && !twoEvolutions, starters && twoEvolutions);
        settings.setWildPokemonMod(!wild, wild, false, false);
        settings.setUseTimeBasedEncounters(wild && rom.hasTimeBasedEncounters());
        settings.setTrainersMod(!trainers, trainers, false, false, false, false);
        settings.setStaticPokemonMod(!fixed, fixed, false, false);
        settings.setInGameTradesMod(!trades, false, trades);

        boolean types = selected.contains("Types");
        boolean stats = selected.contains("ShuffleStats");
        boolean abilities = selected.contains("Abilities");
        boolean evolutions = selected.contains("Evolutions");
        settings.setTypesMod(!types, types, false);
        settings.setBaseStatisticsMod(!stats, stats, false);
        settings.setAbilitiesMod(!abilities, abilities);
        settings.setAllowWonderGuard(false);
        settings.setEvolutionsMod(!evolutions, evolutions, false);
        settings.setEvosMaxThreeStages(evolutions);
        settings.setEvosForceChange(evolutions);

        boolean learnsets = selected.contains("Learnsets");
        boolean tms = selected.contains("Tms");
        boolean tutors = selected.contains("Tutors");
        // On 3DS DiyPokemonLearnsets writes the learnsets itself (original levels plus extra moves).
        boolean ownLearnsets = learnsets && rom instanceof Abstract3DSRomHandler;
        settings.setMovesetsMod(!learnsets || ownLearnsets, false, learnsets && !ownLearnsets, false);
        settings.setRandomizeMovePowers(selected.contains("MovePower"));
        settings.setRandomizeMoveAccuracies(selected.contains("MoveAccuracy"));
        settings.setRandomizeMoveTypes(selected.contains("MoveType"));
        settings.setRandomizeMovePPs(selected.contains("MovePp"));
        settings.setRandomizeMoveCategory(selected.contains("MoveCategory"));
        settings.setTmsMod(!tms, tms);
        boolean tmCompatibility = selected.contains("TmCompatibility");
        settings.setTmsHmsCompatibilityMod(!tmCompatibility, false, tmCompatibility, false);
        settings.setKeepFieldMoveTMs(tms);
        settings.setMoveTutorMovesMod(!tutors, tutors);
        settings.setKeepFieldMoveTutors(tutors);

        boolean field = selected.contains("FieldItems");
        boolean shops = selected.contains("Shops");
        boolean pickup = selected.contains("Pickup");
        settings.setFieldItemsMod(!field, false, field, false);
        settings.setShopItemsMod(!shops, false, shops);
        settings.setPickupItemsMod(!pickup, pickup);
        settings.setRandomizeWildPokemonHeldItems(selected.contains("WildHeldItems"));

        boolean similarWild = selected.contains("SimilarWild");
        settings.setWildPokemonRestrictionMod(!similarWild, similarWild, false, false);
        settings.setTrainersUsePokemonOfSimilarStrength(selected.contains("SimilarTrainers"));
        // By nothing: only so that the trainers are written when nothing else changes them (DiyPokemonDifficulty).
        if (DiyPokemonDifficulty.count(selected) > 0) settings.setTrainersLevelModified(true);
        if (selected.contains("BossTeams")) {
            // Copies first, trimmed by DiyPokemonOras3ds.trimTeams: four up to the first gym, six afterwards.
            settings.setAdditionalBossTrainerPokemon(5);
            settings.setAdditionalImportantTrainerPokemon(5);
        }
        settings.setBlockWildLegendaries(selected.contains("NoWildLegendaries"));
        settings.setTrainersBlockLegendaries(selected.contains("NoTrainerLegendaries"));
        settings.setRivalCarriesStarterThroughout(selected.contains("RivalStarter"));
        settings.setChangeImpossibleEvolutions(selected.contains("LevelEvolutions"));
        settings.setMakeEvolutionsEasier(selected.contains("EasierEvolutions"));
        settings.setUseMinimumCatchRate(selected.contains("EasierCatching"));
        settings.setFullHMCompat(selected.contains("UniversalHms"));

        int tweaks = 0;
        if (selected.contains("FastText")) tweaks |= MiscTweak.FASTEST_TEXT.getValue();
        if (selected.contains("IndoorRunning")) tweaks |= MiscTweak.RUNNING_SHOES_INDOORS.getValue();
        settings.setCurrentMiscTweaks(tweaks);
        settings.tweakForRom(rom);
        // Diamond, Pearl and Platinum also have them, although the randomizer says no; they add species by day and by night.
        if (wild && rom.generationOfPokemon() == 4 && selected.contains("WildVariety")) settings.setUseTimeBasedEncounters(true);
        return settings;
    }

    private static RomHandler.Factory[] formats(String platform) {
        switch (platform) {
            case "gb":
                return new RomHandler.Factory[] { new Gen1RomHandler.Factory() };
            case "gbc":
                return new RomHandler.Factory[] { new Gen1RomHandler.Factory(), new Gen2RomHandler.Factory() };
            case "gba":
                return new RomHandler.Factory[] { new Gen3RomHandler.Factory() };
            case "ds":
            case "dsi":
                return new RomHandler.Factory[] { new Gen4RomHandler.Factory(), new Gen5RomHandler.Factory() };
            case "3ds":
                return new RomHandler.Factory[] { new Gen6RomHandler.Factory(), new Gen7RomHandler.Factory() };
            default:
                return new RomHandler.Factory[0];
        }
    }
}
