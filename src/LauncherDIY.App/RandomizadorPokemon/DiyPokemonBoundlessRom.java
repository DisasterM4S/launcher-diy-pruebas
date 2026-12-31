import com.dabomstew.pkrandom.exceptions.RandomizerIOException;
import com.dabomstew.pkrandom.newnds.NARCArchive;
import com.dabomstew.pkrandom.pokemon.EncounterSet;
import com.dabomstew.pkrandom.pokemon.IngameTrade;
import com.dabomstew.pkrandom.pokemon.ItemList;
import com.dabomstew.pkrandom.pokemon.MoveLearnt;
import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.pokemon.Shop;
import com.dabomstew.pkrandom.pokemon.StaticEncounter;
import com.dabomstew.pkrandom.pokemon.Trainer;
import com.dabomstew.pkrandom.pokemon.TrainerPokemon;
import com.dabomstew.pkrandom.romhandlers.Gen5RomHandler;

import java.io.IOException;
import java.lang.reflect.Field;
import java.lang.reflect.Method;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;

// Black, White, Black 2, White 2 and Pokémon Boundless Black 2 with the options it shares with Omega Ruby, Pokémon Y and Platinum.
class DiyPokemonBoundlessRom extends DiyPokemonLevelCapDs {
    final DiyPokemonBoundless.Game game;
    private final Set<String> selected;
    private final long seed;
    private final DiyPokemonCommonRules rules;
    private boolean installing;
    private List<Integer> machines;

    DiyPokemonBoundlessRom(DiyPokemonBoundless.Game game, Set<String> selected, long seed, DiyPokemonCommonRules rules) {
        // The patch has its own level cap.
        super(!game.patched() && selected.contains("LevelCap"),
            selected.contains("StartingRareCandies") && !DiyPokemonBoundless.ownBag(selected), !game.patched() && selected.contains("FasterLevels"));
        this.game = game;
        this.selected = selected;
        this.seed = seed;
        this.rules = rules;
    }

    @Override
    protected void loadedROM(String code, byte version) {
        super.loadedROM(code, version);
        machines = new ArrayList<>(getTMMoves());
    }

    // The two files that the surprise trades add are not trades of the game.
    @Override
    public NARCArchive readNARC(String path) throws IOException {
        NARCArchive archive = super.readNARC(path);
        if (!installing && game.tradesPath().equals(path) && archive.files.size() > game.trades)
            archive.files.subList(game.trades, archive.files.size()).clear();
        return archive;
    }

    @Override
    public boolean setStarters(List<Pokemon> chosen) {
        return super.setStarters(rules.starters(this, chosen));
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
        return rules.read(super.getTrainers());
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
    public void setIngameTrades(List<IngameTrade> trades) {
        rules.trades(this, trades, getIngameTrades());
        if (selected.contains("WildMegaStones")) DiyPokemonMegaStones.giveTrades(this, trades, seed);
        super.setIngameTrades(trades);
    }

    @Override
    public boolean setStaticPokemon(List<StaticEncounter> encounters) {
        rules.statics(this, encounters);
        return super.setStaticPokemon(encounters);
    }

    @Override
    protected void savingROM() {
        rules.saving(this);
        if (selected.contains("WildMegaStones")) DiyPokemonMegaStones.giveWild(this, seed);
        try {
            // The scripts and the texts stay in memory until the handler saves them.
            NARCArchive scripts = scripts();
            if (selected.contains("PoliticalNpcs"))
                System.out.println("DIY political lines " + DiyPokemonBoundlessNpcs.politics(this, scripts, getTrainers(), seed));
            if (selected.contains("GiftItems"))
                System.out.println("DIY gift items " + DiyPokemonBoundlessNpcs.gifts(this, scripts, machines, seed));
            if (selected.contains("Vials")) DiyPokemonBoundlessNpcs.vials(this, scripts);
            if (selected.contains("WonderTrades")) DiyPokemonBoundlessNpcs.trader(this, scripts);
            super.savingROM();
            installing = true;
            DiyPokemonBoundless.items(this, selected);
            DiyPokemonBoundless.install(this, selected);
            if (selected.contains(DiyPokemonEviolite.OPTION)) DiyPokemonEviolite.unova(this);
        } catch (IOException error) {
            throw new RandomizerIOException(error);
        }
    }

    private NARCArchive scripts() throws IOException {
        return archive("scriptNarc");
    }

    private NARCArchive archive(String name) throws IOException {
        try {
            Field field = Gen5RomHandler.class.getDeclaredField(name);
            field.setAccessible(true);
            return (NARCArchive)field.get(this);
        } catch (ReflectiveOperationException error) {
            throw new IOException("Unavailable: " + name, error);
        }
    }

    // A text bank: of the story (what people say) or of the system (names and trainers).
    @SuppressWarnings("unchecked")
    List<String> text(boolean story, int bank) throws IOException {
        try {
            Method method = Gen5RomHandler.class.getDeclaredMethod("getStrings", boolean.class, int.class);
            method.setAccessible(true);
            return (List<String>)method.invoke(this, story, bank);
        } catch (ReflectiveOperationException error) {
            throw new IOException("Unreadable text " + bank, error);
        }
    }

    void text(boolean story, int bank, List<String> lines) throws IOException {
        // The handler writes as many lines as there were: the new ones need a place first.
        List<byte[]> banks = archive(story ? "storyTextNarc" : "stringsNarc").files;
        banks.set(bank, DiyPokemonBoundlessNpcs.moreLines(banks.get(bank), lines.size()));
        try {
            Method method = Gen5RomHandler.class.getDeclaredMethod("setStrings", boolean.class, int.class, List.class);
            method.setAccessible(true);
            method.invoke(this, story, bank, lines);
        } catch (ReflectiveOperationException error) {
            throw new IOException("Unwritable text " + bank, error);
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
