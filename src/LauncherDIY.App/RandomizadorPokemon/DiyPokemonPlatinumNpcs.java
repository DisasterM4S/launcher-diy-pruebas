import com.dabomstew.pkrandom.newnds.NARCArchive;
import com.dabomstew.pkrandom.pokemon.Trainer;

import java.io.IOException;
import java.util.Arrays;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Random;
import java.util.Set;
import java.util.TreeMap;
import java.util.TreeSet;
import java.util.regex.Pattern;

// Pokémon Platinum, Diamond and Pearl (USA): the phrases of DiyPokemonFrases for townspeople and regular trainers. Only townspeople whose
// whole script is one message can lose it: whoever gives, sells, explains or takes part in a scene has more code.
final class DiyPokemonPlatinumNpcs {
    private static final int MAP_SIZE = 24;
    // LockAll, FacePlayer, Message n, WaitButton, CloseMessage, ReleaseAll, End.
    private static final byte[] TALK = {0x60, 0, 0x68, 0, 0x2C, 0}, END = {0x31, 0, 0x34, 0, 0x61, 0, 2, 0};
    private static final byte[] TALK_HG = {0x60, 0, 0x68, 0, 0x2D, 0}, END_HG = {0x32, 0, 0x35, 0, 0x61, 0, 2, 0};
    private static final Set<String> STORY_TRAINERS = new HashSet<>(Arrays.asList(
        "Cheryl", "Riley", "Marley", "Buck", "Mira", "Palmer", "Lucas", "Dawn"));
    private static final Set<String> JOHTO_STORY_TRAINERS = new HashSet<>(Arrays.asList(
        "Lance", "Proton", "Petrel", "Ariana", "Archer", "Eusine", "Red", "Blue", "Giovanni", "Silver", "Ethan", "Lyra",
        "Zuki", "Naoko", "Miki", "Sayo", "Kuni"));
    private static final Set<String> SPANISH_STORY_TRAINERS = new HashSet<>(Arrays.asList(
        "Malta", "Quinoa", "Sémola", "Bulgur", "Maiza", "Jericor", "León", "Maya", "Fortuny"));
    private static final String[] KEYWORDS = {
        "here", "take this", "take it", "give", "receive", "obtain", "tm", "tms", "hm", "hms", "badge", "badges", "gym", "team",
        "galactic", "galactic’s", "barry", "cyrus", "mars", "jupiter", "saturn", "charon", "looker", "rowan", "cynthia", "lucas",
        "dawn", "roark", "gardenia", "fantina", "maylene", "wake", "byron", "candice", "volkner", "palmer", "commander",
        "please", "go to", "north", "south", "east", "west", "pokédex", "key", "ticket", "berry", "berries", "it’s a",
        "there’s a", "save", "trade", "nurse", "heal", "buy", "sell", "money", "follow", "wait", "listen", "help", "need",
        "quick", "hurry", "flute", "ship", "thank you", "thanks", "legendary", "lake", "dialga", "palkia", "giratina", "uxie",
        "mesprit", "azelf", "darkrai", "cresselia", "answer", "question", "quiz", "prize", "reward", "coin", "coins", "kit",
        "case", "bike", "bicycle", "fossil", "accessory", "accessories", "contest", "poffin", "poffins", "ribbon", "press",
        "button", "stylus", "touch screen", "handed", "exchange", "choose", "bring", "show me", "lend", "try this", "use this",
        "have this", "for you", "rod", "underground", "vs", "seeker", "swarm", "password", "code", "deliver", "parcel",
    };
    // The ones only HeartGold needs.
    private static final String[] JOHTO_KEYWORDS = {
        "rocket", "silver", "lance", "elm", "oak", "falkner", "bugsy", "whitney", "morty", "chuck", "jasmine", "pryce", "clair",
        "brock", "misty", "surge", "erika", "janine", "sabrina", "blaine", "blue", "red", "ethan", "lyra", "kimono", "ho-oh",
        "lugia", "suicune", "entei", "raikou", "celebi", "snorlax", "sudowoodo", "apricorn", "apricorns", "kurt", "bill", "eusine",
        "pokéathlon", "radio", "phone", "call", "pokégear", "map", "safari", "bug-catching", "train", "pass", "s.s. aqua",
        "machine part", "sage", "tower", "gate", "headbutt", "photo",
    };
    // The same for Following Renegade Platinum, whose texts are in Spanish; also places and moves, because they give hints.
    private static final String[] SPANISH_KEYWORDS = {
        "aquí", "ahí", "allí", "toma", "tomad", "coge", "ten", "quédate", "dar", "darte", "darme", "doy", "dio", "recibe",
        "recibir", "recibes", "obtener", "obtén", "consigue", "conseguir", "mt", "mts", "mo", "mos", "medalla", "medallas",
        "gimnasio", "gimnasios", "líder", "equipo", "galaxia", "helio", "venus", "ceres", "saturno", "plutón", "handsome",
        "serbal", "cintia", "león", "maya", "roco", "gardenia", "fantina", "brega", "mananti", "acerón", "inverna", "lectro",
        "jericor", "comandante", "por favor", "ve a", "ir a", "norte", "sur", "este", "oeste", "pokédex", "llave", "ticket",
        "billete", "baya", "bayas", "es un", "es una", "hay un", "hay una", "guardar", "guarda", "intercambio",
        "intercambiar", "intercambiamos", "enfermera", "curar", "cura", "curo", "comprar", "compra", "vender", "vende",
        "vendo", "dinero", "sígueme", "seguir", "espera", "escucha", "ayuda", "ayudar", "ayúdame", "necesito", "necesitas",
        "necesita", "rápido", "deprisa", "flauta", "barco", "gracias", "legendario", "legendarios", "lago", "dialga",
        "palkia", "giratina", "uxie", "mesprit", "azelf", "darkrai", "cresselia", "shaymin", "arceus", "respuesta",
        "responder", "pregunta", "premio", "premios", "recompensa", "ficha", "fichas", "kit", "estuche", "caja", "bici",
        "bicicleta", "fósil", "fósiles", "accesorio", "accesorios", "concurso", "concursos", "pokocho", "pokochos", "cinta",
        "cintas", "pulsa", "pulsar", "botón", "lápiz táctil", "pantalla táctil", "entregar", "entrega", "elige", "elegir",
        "trae", "tráeme", "traer", "enséñame", "enseñar", "presta", "prueba esto", "usa", "usar", "úsalo", "para ti", "caña",
        "subsuelo", "buscapelea", "contraseña", "código", "paquete", "carta", "bolsa", "objeto", "objetos", "enseñó",
        "cueva", "monte", "entrada", "salida", "camino", "bosque", "corte", "surf", "fuerza", "vuelo", "despejar", "cascada",
        "treparrocas", "golpe roca", "alto mando", "liga", "torre", "frente", "safari", "gran pantano", "parque",
        "centro pokémon", "tienda", "megaevolución", "orbe",
        "tipo", "tipos", "hada", "habilidad", "habilidades", "nivel", "evoluciona", "evolucionan", "evolucionar", "guardería", "huevo",
        "miel", "pluma", "regalo", "vuelve", "pasar", "superiores", "terminal global",
    };
    private static final Pattern KEYWORD = words(KEYWORDS), JOHTO_KEYWORD = words(JOHTO_KEYWORDS), SPANISH_KEYWORD = words(SPANISH_KEYWORDS);
    private static final Pattern SPEAKER = Pattern.compile("^[\\p{Lu}][\\p{L}’'. ]{0,15}: ?.*", Pattern.DOTALL);

    private DiyPokemonPlatinumNpcs() { }

    private static Pattern words(String[] words) {
        return Pattern.compile("(?<![\\p{L}])(?:" + String.join("|", Arrays.stream(words).map(Pattern::quote).toArray(String[]::new)) + ")(?![\\p{L}])");
    }

    static boolean replaceable(String line, boolean spanish) {
        String plain = line.replaceAll("\\\\[npl]", " ").replaceAll("\\s+", " ").trim();
        if (plain.contains("\\v") || plain.contains("\\x") || SPEAKER.matcher(plain).matches()) return false;
        return DiyPokemonPoliticalNpcs3ds.filler(plain, plain, spanish ? SPANISH_KEYWORD : KEYWORD);
    }

    private static boolean replaceable(DiyPokemonPlatinum.Game game, String line, boolean spanish) {
        return replaceable(line, spanish) &&
            (!game.johto || !JOHTO_KEYWORD.matcher(line.replaceAll("\\\\[npl]", " ").toLowerCase(java.util.Locale.ROOT)).find());
    }

    // Script file -> text file of its map; the scripts that use more than one also go to "shared".
    static Map<Integer, Integer> texts(DiyPokemonPlatinum.Game game, byte[] arm9, int scripts, int texts, Set<Integer> shared) throws IOException {
        Map<Integer, Integer> textOf = new TreeMap<>();
        for (int map = 0; map < game.maps; map++) {
            int at = game.mapHeaders + map * MAP_SIZE;
            int script = DiyPokemonPlatinum.word(arm9, at + game.mapScript), text = DiyPokemonPlatinum.word(arm9, at + game.mapText);
            if (script >= scripts || text >= texts) throw new IOException("Unexpected map header " + map);
            Integer before = textOf.put(script, text);
            if (before != null && before != text) shared.add(script);
        }
        return textOf;
    }

    // Text file -> lines of townspeople who only say that.
    static Map<Integer, Set<Integer>> townspeople(DiyPokemonPlatinum.Game game, byte[] arm9, NARCArchive scripts, int texts) throws IOException {
        Set<Integer> shared = new HashSet<>();
        Map<Integer, Integer> textOf = texts(game, arm9, scripts.files.size(), texts, shared);
        Map<Integer, Set<Integer>> lines = new TreeMap<>();
        for (Map.Entry<Integer, Integer> entry : textOf.entrySet()) {
            int text = entry.getValue();
            if (shared.contains(entry.getKey()) || text == game.traderText) continue;
            byte[] script = scripts.files.get(entry.getKey());
            byte[] talk = game.johto ? TALK_HG : TALK, end = game.johto ? END_HG : END;
            for (int at = 0; at + TALK.length + 1 + END.length <= script.length; at++)
                if (matches(script, at, talk) && matches(script, at + TALK.length + 1, end))
                    lines.computeIfAbsent(text, key -> new TreeSet<>()).add(script[at + TALK.length] & 0xFF);
        }
        return lines;
    }

    private static boolean matches(byte[] data, int at, byte[] pattern) {
        for (int i = 0; i < pattern.length; i++) if (data[at + i] != pattern[i]) return false;
        return true;
    }

    // Returns the number of replaced lines.
    static int apply(DiyPokemonPlatinum.Game game, byte[] arm9, NARCArchive scripts, NARCArchive texts, byte[] trainerLines, List<Trainer> trainers, long seed,
                     boolean spanish)
                     throws IOException {
        Random random = new Random(seed ^ 0x504F4C4954494341L);
        DiyPokemonPoliticalNpcs3ds.Deck right = new DiyPokemonPoliticalNpcs3ds.Deck(random, DiyPokemonFrases.DERECHA);
        DiyPokemonPoliticalNpcs3ds.Deck left = new DiyPokemonPoliticalNpcs3ds.Deck(random, DiyPokemonFrases.IZQUIERDA);
        int replaced = 0;
        for (Map.Entry<Integer, Set<Integer>> entry : townspeople(game, arm9, scripts, texts.files.size()).entrySet()) {
            DiyPokemonPlatinum.Text text = new DiyPokemonPlatinum.Text(texts, entry.getKey());
            boolean changed = false;
            for (int line : entry.getValue()) {
                if (line >= text.lines.size() || !replaceable(game, text.lines.get(line), spanish)) continue;
                text.lines.set(line, phrase(game, random.nextBoolean() ? right : left));
                changed = true;
                replaced++;
            }
            if (changed) text.save();
        }

        // Every trainer line has its trainer in the table; leaders, the League, rivals and commanders keep theirs.
        Set<String> names = new HashSet<>(spanish ? SPANISH_STORY_TRAINERS : game.johto ? JOHTO_STORY_TRAINERS : STORY_TRAINERS);
        for (Trainer trainer : trainers) if (trainer.isBoss() || trainer.isImportant()) names.add(name(trainer));
        Set<Integer> kept = new HashSet<>();
        for (Trainer trainer : trainers) if (names.contains(name(trainer))) kept.add(trainer.index);
        DiyPokemonPlatinum.Text text = new DiyPokemonPlatinum.Text(texts, game.trainerText);
        if (trainerLines.length != text.lines.size() * 4) throw new IOException("Unexpected trainer dialogue layout");
        Map<Integer, DiyPokemonPoliticalNpcs3ds.Deck> decks = new HashMap<>();
        for (int line = 0; line < text.lines.size(); line++) {
            int trainer = DiyPokemonPlatinum.word(trainerLines, line * 4);
            if (kept.contains(trainer)) continue;
            DiyPokemonPoliticalNpcs3ds.Deck deck = decks.computeIfAbsent(trainer, id -> random.nextBoolean() ? right : left);
            String value = text.lines.get(line);
            if (!replaceable(game, value, spanish)) continue;
            // The game's own line break or page at the end.
            String end = value.endsWith("\\p") || value.endsWith("\\n") || value.endsWith("\\l") ? value.substring(value.length() - 2) : "";
            text.lines.set(line, phrase(game, deck) + end);
            replaced++;
        }
        text.save();
        return replaced;
    }

    private static String name(Trainer trainer) {
        String name = trainer.fullDisplayName == null ? "" : trainer.fullDisplayName;
        return name.substring(name.lastIndexOf(' ') + 1);
    }

    // The phrases are set in Hoenn and name one of its cities: here it is Jubilife City or Goldenrod City.
    private static String phrase(DiyPokemonPlatinum.Game game, DiyPokemonPoliticalNpcs3ds.Deck deck) {
        return DiyPokemonPlatinum.wrap(deck.next().replace("Férrica", game.johto ? "Trigal" : "Jubileo")
            .replace("Hoenn", game.johto ? "Johto" : "Sinnoh"));
    }
}
