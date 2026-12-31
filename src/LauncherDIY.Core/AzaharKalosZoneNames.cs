namespace LauncherDIY.Core;

// Spanish place name of every Pokémon Y zone, read from the game's zone data (location id at +0x1C) and its
// Spanish location-name text (a/0/7/8, file 72). Empty when the zone has no usable name.
internal static class AzaharKalosZoneNames
{
    internal const int Count = 360;

    internal static string Of(int zone) => zone >= 0 && zone < Names.Length ? Names[zone] : "";

    private static readonly string[] Names =
    [
        "Pueblo Boceto", "Pueblo Boceto", "Pueblo Boceto", "Pueblo Boceto", "Pueblo Boceto", "Pueblo Boceto",
        "Pueblo Boceto", "Pueblo Boceto", "Pueblo Acuarela", "Pueblo Acuarela", "Pueblo Acuarela", "Pueblo Acuarela",
        "Pueblo Vánitas", "Pueblo Vánitas", "Castillo Caduco", "Castillo Caduco", "Castillo Caduco", "Pueblo Vánitas",
        "Pueblo Vánitas", "Pueblo Vánitas", "Pueblo Vánitas", "Pueblo Crómlech", "Pueblo Crómlech", "Pueblo Crómlech",
        "Pueblo Crómlech", "Pueblo Crómlech", "Pueblo Crómlech", "Pueblo Crómlech", "Pueblo Crómlech", "Pueblo Fresco",
        "Pueblo Fresco", "Acceso a Fresco", "Acceso a Fresco", "Pueblo Fresco", "Pueblo Fresco", "Pueblo Fresco",
        "Pueblo Fresco", "Pueblo Fresco", "Pueblo Mosaico", "Acceso a Mosaico", "Pueblo Mosaico", "Pueblo Mosaico",
        "Pueblo Mosaico", "Pueblo Mosaico", "Pueblo Mosaico", "Pueblo Petroglifo", "Acceso a Petroglifo", "Pueblo Petroglifo",
        "Acuario Petroglifo", "Pueblo Petroglifo", "Pueblo Petroglifo", "Pueblo Petroglifo", "Pueblo Petroglifo", "Ciudad Novarte",
        "Ciudad Novarte", "Ciudad Novarte", "Ciudad Novarte", "Ciudad Novarte", "Ciudad Novarte", "Ciudad Novarte",
        "Ciudad Novarte", "Ciudad Novarte", "Ciudad Novarte", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia",
        "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Acceso a Luminalia", "Acceso a Luminalia",
        "Acceso a Luminalia", "Acceso a Luminalia", "Acceso a Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Torre Prisma",
        "Torre Prisma", "Torre Prisma", "Torre Prisma", "Torre Prisma", "Torre Prisma", "Ciudad Luminalia",
        "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia",
        "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Laboratorios Lysson", "Laboratorios Lysson",
        "Laboratorios Lysson", "Laboratorios Lysson", "Laboratorios Lysson", "Laboratorios Lysson", "Laboratorios Lysson", "Laboratorios Lysson",
        "Laboratorios Lysson", "Laboratorios Lysson", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia",
        "Ciudad Luminalia", "Estación Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia",
        "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia",
        "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia",
        "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia",
        "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia",
        "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia",
        "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia",
        "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia", "Ciudad Luminalia",
        "Ciudad Luminalia", "Ciudad Relieve", "Ciudad Relieve", "Ciudad Relieve", "Ciudad Relieve", "Ciudad Relieve",
        "Ciudad Relieve", "Ciudad Relieve", "Ciudad Relieve", "Ciudad Relieve", "Ciudad Relieve", "Ciudad Relieve",
        "Ciudad Relieve", "Ciudad Relieve", "Ciudad Relieve", "Ciudad Relieve", "Ciudad Yantra", "Acceso a Yantra",
        "Ciudad Yantra", "Ciudad Yantra", "Ciudad Yantra", "Ciudad Yantra", "Ciudad Yantra", "Ciudad Yantra",
        "Ciudad Yantra", "Torre Maestra", "Torre Maestra", "Torre Maestra", "Torre Maestra", "Torre Maestra",
        "Torre Maestra", "Ciudad Témpera", "Ciudad Témpera", "Acceso a Témpera", "Ciudad Témpera", "Ciudad Témpera",
        "Ciudad Témpera", "Ciudad Témpera", "Ciudad Témpera", "Ciudad Témpera", "Ciudad Témpera", "Ciudad Témpera",
        "Ciudad Témpera", "Ciudad Témpera", "Ciudad Romantis", "Acceso a Romantis", "Ciudad Romantis", "Ciudad Romantis",
        "Ciudad Romantis", "Ciudad Romantis", "Ciudad Romantis", "Ciudad Romantis", "Ciudad Romantis", "Ciudad Romantis",
        "Ciudad Romantis", "Ciudad Fluxus", "Acceso a Fluxus", "Acceso a Fluxus", "Ciudad Fluxus", "Ciudad Fluxus",
        "Ciudad Fluxus", "Ciudad Fluxus", "Ciudad Fluxus", "Ciudad Fluxus", "Ciudad Fluxus", "Ciudad Fluxus",
        "Ciudad Fractal", "Acceso a Fractal", "Acceso a Fractal", "Ciudad Fractal", "Ciudad Fractal", "Ciudad Fractal",
        "Ciudad Fractal", "Ciudad Fractal", "Ciudad Fractal", "Ciudad Fractal", "Ciudad Fractal", "Ciudad Batik",
        "Ciudad Batik", "Ciudad Batik", "Estación Batik", "Ciudad Batik", "Ciudad Batik", "Ciudad Batik",
        "Ciudad Batik", "Mansión Batalla", "Mansión Batalla", "Liga Pokémon", "Liga Pokémon", "Liga Pokémon",
        "Liga Pokémon", "Sala de las Llamas", "Sala de la Esclusa", "Sala del Metal", "Sala del Draco", "Sala de las Llamas",
        "Sala de la Esclusa", "Sala del Metal", "Sala del Draco", "Sala de la Luz", "Sala de la Luz", "Liga Pokémon",
        "Ruta 1", "Ruta 2", "Ruta 3", "Ruta 4", "Ruta 5", "Ruta 6",
        "Ruta 7", "Ruta 7", "Ruta 8", "Ruta 9", "Ruta 10", "Ruta 11",
        "Ruta 12", "Ruta 12", "Ruta 13", "Ruta 14", "Ruta 14", "Ruta 15",
        "Ruta 16", "Ruta 16", "Ruta 17", "Ruta 18", "Ruta 18", "Ruta 19",
        "Ruta 20", "Ruta 21", "Ruta 21", "Ruta 22", "Bosque de Novarte", "Palacio Cénit",
        "Palacio Cénit", "Palacio Cénit", "Palacio Cénit", "Palacio Cénit", "Palacio Cénit", "Palacio Cénit",
        "Palacio Cénit", "Palacio Cénit", "Palacio Cénit", "Palacio Cénit", "Palacio Cénit", "Palacio Cénit",
        "Palacio Cénit", "Palacio Cénit", "Palacio Cénit", "Cueva Brillante", "Cueva Brillante", "Cueva Reflejos",
        "Cueva Reflejos", "Cueva Reflejos", "Cueva Reflejos", "Fábrica Poké Balls", "Fábrica Poké Balls", "Fábrica Poké Balls",
        "Fábrica Poké Balls", "Gruta Helada", "Gruta Helada", "Gruta Helada", "Gruta Helada", "Gruta Helada",
        "Villa Pokémon", "Mazmorra Rara", "Calle Victoria", "Acceso Liga Pokémon", "Calle Victoria", "Calle Victoria",
        "Calle Victoria", "Calle Victoria", "Calle Victoria", "Calle Victoria", "Calle Victoria", "Bastión Batalla",
        "Bastión Batalla", "Bastión Batalla", "Bastión Batalla", "Bastión Batalla", "Gruta Tierraunida", "Central de Kalos",
        "Central de Kalos", "Central de Kalos", "Central de Kalos", "Guarida Team Flare", "Guarida Team Flare", "Guarida Team Flare",
        "Guarida Team Flare", "Cueva Desenlace", "Cueva Desenlace", "Cueva Desenlace", "Cueva Desenlace", "Cueva Desenlace",
        "Cueva Desenlace", "Hotel Desolación", "Estancia Vacua", "Cueva Talasia", "Ruta 7", "Ruta 7",
        "Safari Amistad", "Safari Amistad", "Ciudad Fluxus", "Bahía Azul", "Mansión Batalla", "Ciudad Luminalia",
    ];
}
