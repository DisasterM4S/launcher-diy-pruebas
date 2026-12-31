namespace LauncherDIY.Core;

// Nicknames for the Pokémon the Rustboro kid sends: figures of Spanish history, at most 12 characters (the
// Generation 6 nickname limit). Each game walks the list in its own order without repeating.
internal static class AzaharTradeNames
{
    internal static readonly string[] Names =
    [
        "Viriato", "Séneca", "Trajano", "Adriano", "Teodosio", "Recaredo", "Pelayo", "Abderramán",
        "Almanzor", "El Cid", "Jimena", "Alfonso X", "Averroes", "Maimónides", "Jaime I", "Isabel I",
        "Fernando II", "Colón", "Cisneros", "Juana I", "Carlos V", "Felipe II", "H. Cortés", "Pizarro",
        "Elcano", "Magallanes", "Orellana", "Balboa", "Cabeza Vaca", "Blas de Lezo", "Cervantes", "Lope de Vega",
        "Quevedo", "Góngora", "Calderón", "Garcilaso", "Sta. Teresa", "Nebrija", "Velázquez", "Murillo",
        "Zurbarán", "El Greco", "Ribera", "Goya", "Sorolla", "Picasso", "Dalí", "Miró",
        "Gaudí", "Machado", "Lorca", "Unamuno", "Galdós", "Bécquer", "Rosalía", "Larra",
        "Valle-Inclán", "Juan Ramón", "Alberti", "Cernuda", "M. Hernández", "Ortega", "Zambrano", "Ramón Cajal",
        "Severo Ochoa", "Isaac Peral", "La Cierva", "Servet", "Agustina", "M. Pineda", "Daoíz", "Velarde",
        "Espartero", "Prim", "Cánovas", "Sagasta", "Pi y Margall", "Castelar", "Campoamor", "V. Kent",
        "C. Arenal", "Pardo Bazán", "Isabel II", "Carlos III", "Felipe V", "Fernando VII", "Alfonso XIII", "J. Carlos I",
        "Suárez", "Falla", "Albéniz", "Granados", "Sarasate", "Casals", "Rodrigo", "P. de Lucía",
        "Camarón", "Lola Flores", "Buñuel", "Almodóvar",
    ];

    internal static string For(string romPath, int trade)
    {
        int start = 0;
        foreach (char c in Path.GetFileNameWithoutExtension(romPath)) start = (start * 31 + c) & 0x7FFFFFFF;
        // 37 is coprime with 100: the first hundred trades of a game never repeat a name.
        return Names[(start + trade * 37) % Names.Length];
    }
}
