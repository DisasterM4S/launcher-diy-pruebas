import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.pokemon.Trainer;
import com.dabomstew.pkrandom.pokemon.TrainerPokemon;
import com.dabomstew.pkrandom.romhandlers.RomHandler;

// The next rival of "Mi partida" in Launcher DIY: prints the teams of the eight Gym Leaders in badge order and then
// the first League battles, as they are in the variant.
//   DIY_RIVAL number trainerId               number: 1 to 8 the leaders, 9 to 12 the Elite Four, 13 the Champion
//   DIY_MEMBER species form level item move move move move
final class DiyPokemonLeaderData {
    private DiyPokemonLeaderData() { }

    static void print(RomHandler rom) {
        // Both games of each pair share the trainer numbers.
        boolean sinnoh = DiyPokemonPlatinum.is(rom);
        boolean kalos = !rom.getROMName().contains("Omega Ruby") && !rom.getROMName().contains("Alpha Sapphire");
        int number = 0;
        boolean boundless = DiyPokemonBoundless.is(rom);
        for (int[] group : boundless ? new int[][] {DiyPokemonBoundless.LEADER_IDS, DiyPokemonBoundless.LEAGUE_TRAINERS} : new int[][] {
                sinnoh ? DiyPokemonPlatinum.LEADER_IDS : kalos ? DiyPokemonKalos3ds.LEADER_IDS : DiyPokemonGymRules.LEADER_IDS,
                sinnoh ? DiyPokemonPlatinum.LEAGUE_TRAINERS : kalos ? DiyPokemonKalos3ds.LEAGUE_TRAINERS : DiyPokemonOras3ds.LEAGUE_TRAINERS })
            for (int id : group) print(rom, ++number, id);
    }

    private static void print(RomHandler rom, int number, int id) {
        Trainer trainer = rom.getTrainers().stream().filter(t -> t.index == id).findFirst()
            .orElseThrow(() -> new IllegalStateException("Missing trainer " + id));
        System.out.println("DIY_RIVAL " + number + " " + id);
        for (TrainerPokemon slot : trainer.pokemon) {
            Pokemon species = slot.pokemon.baseForme == null ? slot.pokemon : slot.pokemon.baseForme;
            StringBuilder text = new StringBuilder("DIY_MEMBER ").append(species.number).append(' ').append(slot.forme)
                .append(' ').append(slot.level).append(' ').append(slot.heldItem);
            for (int move : slot.moves) if (move > 0) text.append(' ').append(move);
            System.out.println(text);
        }
    }
}
