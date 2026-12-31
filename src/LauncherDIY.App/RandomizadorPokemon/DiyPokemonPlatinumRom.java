import com.dabomstew.pkrandom.exceptions.RandomizerIOException;
import com.dabomstew.pkrandom.newnds.NARCArchive;
import com.dabomstew.pkrandom.pokemon.IngameTrade;
import com.dabomstew.pkrandom.pokemon.EncounterSet;
import com.dabomstew.pkrandom.pokemon.ItemList;
import com.dabomstew.pkrandom.pokemon.MoveLearnt;
import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.pokemon.Shop;
import com.dabomstew.pkrandom.pokemon.StaticEncounter;
import com.dabomstew.pkrandom.pokemon.Trainer;
import com.dabomstew.pkrandom.pokemon.TrainerPokemon;
import com.dabomstew.pkrandom.pokemon.Type;

import java.io.IOException;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;

// Pokémon Platinum, Diamond, Pearl and HeartGold with the options they share with Omega Ruby and Pokémon Y, and Platinum's patch
// Following Renegade Platinum.
class DiyPokemonPlatinumRom extends DiyPokemonLevelCapGen4 {
    private final DiyPokemonPlatinum.Game game;
    private final Set<String> selected;
    private final long seed;
    private final DiyPokemonCommonRules rules;
    private boolean renegade;
    private int[] caps = DiyPokemonPlatinum.CAPS;
    private Map<Integer, Map<Integer, Integer>> starterChecks;
    private List<Pokemon> starters;
    private Map<String, Integer> gifts;
    private List<IngameTrade> trades;

    DiyPokemonPlatinumRom(DiyPokemonPlatinum.Game game, Set<String> selected, long seed, DiyPokemonCommonRules rules) {
        super(selected.contains("LevelCap"), false, game.levelCap & ~1);
        this.game = game;
        this.selected = selected;
        this.seed = seed;
        this.rules = rules;
    }

    @Override
    protected void loadedROM(String code, byte version) {
        try {
            renegade = game == DiyPokemonPlatinum.PLATINUM && DiyPokemonRenegade.is(this);
            if (renegade) DiyPokemonRenegade.readFairies();
            super.loadedROM(code, version);
            if (!renegade) return;
            DiyPokemonRenegade.prepare(this);
            caps = DiyPokemonRenegade.caps(getTrainers());
            gifts = DiyPokemonRenegade.gifts(readNARC(game.scripts));
            trades = getIngameTrades();
        } catch (IOException error) {
            throw new RandomizerIOException(error);
        }
    }

    boolean renegade() {
        return renegade;
    }

    int[] caps() {
        return caps;
    }

    @Override
    public NARCArchive readNARC(String path) throws IOException {
        NARCArchive archive = super.readNARC(path);
        if (renegade) DiyPokemonRenegade.fillWild(path, archive);
        return archive;
    }

    @Override
    public boolean typeInGame(Type type) {
        return renegade && type == Type.FAIRY || super.typeInGame(type);
    }

    @Override
    public boolean setStarters(List<Pokemon> wanted) {
        List<Pokemon> chosen = rules.starters(this, wanted);
        if (renegade) {
            try {
                if (starterChecks == null) starterChecks = DiyPokemonRenegade.starterChecks(readNARC(game.scripts));
            } catch (IOException error) {
                throw new RandomizerIOException(error);
            }
            starters = chosen;
        }
        return super.setStarters(chosen);
    }

    @Override
    public ItemList getAllowedItems() {
        ItemList items = DiyPokemonRevival.without(this, super.getAllowedItems());
        return selected.contains("Vials") ? DiyPokemonPlatinum.withoutVial(items) : items;
    }

    @Override
    public ItemList getNonBadItems() {
        ItemList items = DiyPokemonRevival.without(this, super.getNonBadItems());
        return selected.contains("Vials") ? DiyPokemonPlatinum.withoutVial(items) : items;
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
        List<Trainer> trainers = super.getTrainers();
        if (renegade) {
            DiyPokemonRenegade.fill(trainers, getPokemon());
            DiyPokemonRenegade.tag(trainers);
        }
        return rules.read(trainers);
    }

    @Override
    public void setTrainers(List<Trainer> trainers, boolean doubleBattleMode) {
        rules.teams(this, trainers);
        super.setTrainers(trainers, doubleBattleMode);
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
    protected void savingROM() {
        rules.saving(this);
        // Shuckle holds Berry Juice in HeartGold: each one would be another charge.
        if (game.johto && selected.contains("Vials"))
            for (Pokemon species : getPokemonInclFormes())
                if (species != null) {
                    if (species.guaranteedHeldItem == DiyPokemonPlatinum.VIAL) species.guaranteedHeldItem = 0;
                    if (species.commonHeldItem == DiyPokemonPlatinum.VIAL) species.commonHeldItem = 0;
                    if (species.rareHeldItem == DiyPokemonPlatinum.VIAL) species.rareHeldItem = 0;
                }
        super.savingROM();
        try {
            boolean gifts = selected.contains("GiftItems"), trader = selected.contains("WonderTrades"),
                politics = selected.contains("PoliticalNpcs"), vials = selected.contains("Vials");
            if (renegade) {
                DiyPokemonRenegade.writeFairies(this);
                NARCArchive scripts = readNARC(game.scripts), texts = readNARC(game.texts);
                if (starters != null) DiyPokemonRenegade.writeStarters(scripts, starterChecks, starters);
                DiyPokemonRenegade.renameGifts(readARM9(), scripts, texts, this.gifts, getPokemon());
                DiyPokemonRenegade.renameTrades(texts, trades, getIngameTrades(), trader);
                writeNARC(game.scripts, scripts);
                writeNARC(game.texts, texts);
            }
            if (gifts || trader || politics || vials) {
                NARCArchive scripts = readNARC(game.scripts), texts = readNARC(game.texts);
                if (politics)
                    System.out.println("DIY political lines " + DiyPokemonPlatinumNpcs.apply(game, readARM9(), scripts, texts,
                        readNARC(game.trainerLines).files.get(0), getTrainers(), seed, renegade));
                if (gifts) System.out.println("DIY gift items " + DiyPokemonPlatinum.gifts(this, game, scripts, texts, seed));
                if (trader) {
                    DiyPokemonPlatinum.traderScript(scripts, game);
                    DiyPokemonPlatinum.traderText(texts, game);
                }
                if (vials) DiyPokemonPlatinum.vialText(texts, game);
                writeNARC(game.scripts, scripts);
                writeNARC(game.texts, texts);
            }
            DiyPokemonPlatinum.items(this, game, selected);
            DiyPokemonPlatinum.install(this, game, selected, DiyPokemonLevelCurve.caps(selected.contains("FasterLevels")));
        } catch (IOException error) {
            throw new RandomizerIOException(error);
        }
    }

    byte[] arm9() throws IOException {
        return readARM9();
    }

    void arm9(byte[] data) throws IOException {
        writeARM9(data);
    }

    byte[] overlay(int number) throws IOException {
        return readOverlay(number);
    }

    void overlay(int number, byte[] data) throws IOException {
        writeOverlay(number, data);
    }
}
