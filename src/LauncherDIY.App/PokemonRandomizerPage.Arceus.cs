using LauncherDIY.Core;
using static LauncherDIY.Core.PokemonOption;

namespace LauncherDIY.App;

// Leyendas Pokémon: Arceus is played in another way, so many options are told with other words.
public partial class PokemonRandomizerPage
{
    private static readonly Dictionary<PokemonOption, (string Label, string Description)> InArceus = new()
    {
        [Starters] = ("Pokémon iniciales", "Cambia a Rowlet, Cyndaquil y Oshawott, los Pokémon que puedes elegir al empezar. En las escenas de la playa aún se ven los de siempre."),
        [WildEncounters] = ("Encuentros salvajes", "Cambia las especies de las cinco zonas de Hisui, también los alfa y los de las apariciones masivas. Todas las familias se pueden encontrar. Los señoriales, los legendarios y los de la historia no cambian."),
        [Trainers] = ("Equipos de entrenadores", "Cambia los Pokémon de todos los entrenadores, también los de los clanes y los del final de la historia, con sus niveles originales."),
        [StaticPokemon] = ("Pokémon de misiones", "Cambia los Pokémon de las misiones y los que te regalan por otros de fuerza parecida. Los señoriales y los legendarios no cambian."),
        [Learnsets] = ("Movimientos aprendidos por nivel", "Movimientos al azar al subir de nivel. El primero es siempre un ataque y muchos son de su tipo."),
        [Tutors] = ("Movimientos del campo de entrenamiento", "Cambia los movimientos que se enseñan en el campo de entrenamiento, con los mismos precios."),
        [TmCompatibility] = ("Compatibilidad aleatoria con el campo de entrenamiento", "Cada Pokémon puede aprender cada uno de esos movimientos con un 50 % de probabilidad, sin importar su tipo."),
        [FieldItems] = ("Objetos del mapa", "Cambia lo que recoges de plantas, rocas y árboles. Los materiales para hacer Poké Balls siguen siendo fáciles de encontrar."),
        [GiftItems] = ("Regalos y recompensas", "Cambia los objetos que te dan los vecinos, las misiones, el huerto y los fuegos fatuos. Los objetos clave, las tablas, las recetas y las Poké Balls no cambian."),
        [Shops] = ("Inventario de tiendas", "Cambia lo que se vende en la aldea y en los campamentos, también por puntos de mérito. Las Poké Balls y lo necesario para hacerlas siguen a la venta."),
        [WildHeldItems] = ("Botín de Pokémon salvajes", "Cambia los objetos que sueltan los Pokémon al capturarlos o vencerlos."),
        [MartRareCandies] = ("Caramelos Raros en las tiendas", "La tienda de la aldea y las de los campamentos venden Caramelos Raros desde el principio, a 10 ₽."),
        [StartingRareCandies] = ("Empezar con 999 Caramelos Raros", "Los recibes junto con tu primer Pokémon, al empezar una partida nueva."),
        [FasterLevels] = ("Progresión más rápida", "Sube los niveles de entrenadores, salvajes, alfa y misiones a medida que avanzas: poco al principio, y hasta el 90 al final de la historia."),
        [WildEvolutionLevels] = ("Respetar el nivel de evolución", "Ningún Pokémon aparece evolucionado antes de su nivel de evolución, y si ya lo ha alcanzado, aparece evolucionado. Las evoluciones sin nivel cuentan desde el 30, o desde el 20 si aún queda otra después."),
        [WildVariety] = ("Más variedad por zona", "Cada lugar tiene sus propias especies y salen más distintas. Sin esta opción, cada especie se cambia siempre por la misma en toda su zona."),
        [BossTeams] = ("Equipos completos para personajes principales", "Los personajes de la historia que luchan con un Pokémon cada vez llevan más: 2 al principio, 3 desde el nivel 15, 4 desde el 25 y 6 desde el 45."),
        [GymPowerCurve] = ("Ajustar la fuerza de los personajes principales", "Los personajes de la historia usan especies más fuertes a medida que avanzas, con dos legendarios como mucho."),
        [NoWildLegendaries] = ("Excluir legendarios y singulares de encuentros salvajes", "No salen legendarios ni singulares en lugar de otras especies. Sin esta opción, aparecen muy pocos. Los del propio juego siguen en su sitio."),
        [NoTrainerLegendaries] = ("Excluir legendarios de entrenadores", "Ningún entrenador lleva legendarios ni singulares, salvo el último de la historia. Sin esta opción, son raros y no salen antes del nivel 40."),
        [LevelEvolutions] = ("Evolucionar solo por nivel", "Basta con subir de nivel: sin objetos, amistad, horas ni condiciones especiales. Eevee y Scyther siguen eligiendo su evolución con una piedra, un objeto o la hora."),
        [EasierEvolutions] = ("Evolucionar antes", "Baja los niveles más altos: ninguna evolución pasa del 40, ni del 30 si aún queda otra después."),
        [ShinyRate] = ("Probabilidad de shiny 1/1024", "Los shiny salen 1 de cada 1024 veces en lugar de 1 de cada 4096. Lo que ya los hace más fáciles de encontrar, como completar su página de la Pokédex o las apariciones masivas, también cuenta cuatro veces más."),
        [PoliticalNpcs] = ("Vecinos politizados", "Los vecinos dicen frases satíricas de política española, de todos los colores. Solo en partidas en español."),
    };
}
