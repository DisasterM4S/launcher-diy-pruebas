# Compilar Launcher DIY

Hace falta Windows y el SDK de .NET 10. Para probar la aplicación, sin el randomizador:

```powershell
dotnet build LauncherDIY.slnx -c Release
```

Para la carpeta completa hacen falta además [PokeRandoZX.jar 4.6.1](https://github.com/Ajarmar/universal-pokemon-randomizer-zx/releases/tag/v4.6.1) y un JDK 8 de 64 bits que incluya el runtime:

```powershell
.\scripts\Publicar.ps1 -PokemonZxJar 'C:\Herramientas\PokeRandoZX.jar' -JavaJdk 'C:\Herramientas\jdk8'
```

`scripts\Empaquetar.ps1` monta el zip con esa carpeta y los emuladores de un zip anterior. No se incluyen juegos.

## Carpetas

| Carpeta | Contenido |
| --- | --- |
| `src/LauncherDIY.App` | La ventana y las páginas (C# y WPF). |
| `src/LauncherDIY.App/RandomizadorPokemon` | El adaptador de Universal Pokémon Randomizer ZX. `Boundless` son clases de ZX modificadas en 2026. |
| `src/LauncherDIY.Core` | Biblioteca, emuladores, partidas y actualizaciones. Lee las partidas con PKHeX.Core. |
| `src/Puente` | Un ejecutable pequeño para quien viene de las primeras versiones. |
| `scripts` | Compilar y montar el zip. |
| `docs` | Esta página, la guía que va en la descarga, las imágenes y las licencias. |

El código de cada versión, desde la 0.3.117, está en su etiqueta.
