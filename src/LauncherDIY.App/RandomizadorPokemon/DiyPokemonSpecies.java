import com.dabomstew.pkrandom.pokemon.Pokemon;
import com.dabomstew.pkrandom.pokemon.Type;
import com.dabomstew.pkrandom.romhandlers.RomHandler;
import java.io.PrintStream;
import java.io.UnsupportedEncodingException;
import java.util.List;
import java.util.Map;

// The sheet of each species of Launcher DIY: prints what they are like in this very game. The moves and the evolutions
// go as in the sidecars of DiyPokemonMoveData, and besides:
//   DIY_GEN generation
//   T species form TYPE TYPE|-
//   N TM|HM number move          (the machines)
//   C species form TM5 HM2 ...   (the machines each one can use)
//   DIY_END
final class DiyPokemonSpecies {
    private DiyPokemonSpecies() { }

    static void print(RomHandler rom) throws UnsupportedEncodingException {
        PrintStream out = new PrintStream(System.out, false, "UTF-8");
        out.println("DIY_GEN " + rom.generationOfPokemon());
        out.print(DiyPokemonMoveData.evolutions(rom));
        out.print(DiyPokemonMoveData.moves(rom));
        for (Pokemon one : rom.getPokemonInclFormes())
            if (one != null) {
                out.println("T " + who(one) + " " + name(one.primaryType) + " " + name(one.secondaryType));
                // The first generation has one Special for both: this line takes the place of the one before.
                if (rom.generationOfPokemon() == 1)
                    out.println("B " + who(one) + " " + one.hp + " " + one.attack + " " + one.defense + " " + one.special + " " + one.special + " " + one.speed);
            }
        // Some games do not let these be read. The rest is still worth showing.
        try {
            List<Integer> machines = rom.getTMMoves(), hidden = rom.getHMMoves();
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < machines.size(); i++) text.append("N TM ").append(i + 1).append(' ').append(machines.get(i)).append('\n');
            for (int i = 0; i < hidden.size(); i++) text.append("N HM ").append(i + 1).append(' ').append(hidden.get(i)).append('\n');
            for (Map.Entry<Pokemon, boolean[]> one : rom.getTMHMCompatibility().entrySet()) {
                // The first place is not used.
                boolean[] can = one.getValue();
                text.append("C ").append(who(one.getKey()));
                for (int i = 1; i < can.length && i <= machines.size() + hidden.size(); i++)
                    if (can[i]) text.append(i <= machines.size() ? " TM" + i : " HM" + (i - machines.size()));
                text.append('\n');
            }
            out.print(text);
        } catch (RuntimeException error) { error.printStackTrace(); }
        out.println("DIY_END");
        out.flush();
    }

    private static String who(Pokemon one) { return DiyPokemonMoveData.species(one) + " " + DiyPokemonMoveData.form(one); }

    private static String name(Type type) { return type == null ? "-" : type.name(); }
}
