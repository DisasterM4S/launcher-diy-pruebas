using System.Globalization;

namespace LauncherDIY.Core;

// The Pokémon games in English and in Spanish by the sum of their file, to name the one that a patch asks for. From the lists of No-Intro.
// The last three are the old copies that many patches ask for: see RomPatch.OldCopy.
internal static class KnownRoms
{
    private static readonly Dictionary<uint, string> Names = """
        9F7FDD53 Rojo (USA)
        D6DA8A1A Azul (USA)
        7D527D62 Amarillo (USA)
        D8507D8A Rojo (España)
        D95416F9 Azul (España)
        964B7A10 Amarillo (España)
        6BDE3C3E Oro (USA)
        8AD48636 Plata (USA)
        EE6F5188 Cristal (USA) 1.0
        3358E30A Cristal (USA) 1.1
        3434A92B Oro (España)
        1D9FAAC5 Plata (España)
        FF0A6F8A Cristal (España)
        F0815EE7 Rubí (USA) 1.0
        61641576 Rubí (USA) 1.1
        AEAC73E6 Rubí (USA) 1.2
        554DEDC4 Zafiro (USA) 1.0
        BAFEDAE5 Zafiro (USA) 1.1
        9CC4410E Zafiro (USA) 1.2
        1F1C08FB Esmeralda (USA)
        DD88761C Rojo Fuego (USA) 1.0
        84EE4776 Rojo Fuego (USA) 1.1
        D69C96CC Verde Hoja (USA) 1.0
        DAFFECEC Verde Hoja (USA) 1.1
        EB0729CF Rubí (España) 1.0
        B980FFF5 Rubí (España) 1.1
        A04F5F0B Zafiro (España) 1.0
        F2C88931 Zafiro (España) 1.1
        8C4D3108 Esmeralda (España)
        9F08064E Rojo Fuego (España)
        2CA11D59 Verde Hoja (España)
        84427823 Diamante (USA)
        DCF7050B Diamante (Europa)
        AA3E6B39 Diamante (España)
        E2D87EBF Perla (USA)
        BA6D0397 Perla (Europa)
        4B3E6450 Perla (España)
        9253921D Platino (USA) 1.0
        69D628E8 Platino (USA) 1.1
        71ACA63A Platino (Europa)
        9B4C38AE Platino (España)
        C180A0E9 HeartGold (USA)
        B64A5EFB HeartGold (Europa)
        0E3670CD HeartGold (España)
        D8EA6090 SoulSilver (USA)
        968CDE08 SoulSilver (Europa)
        50238ECB SoulSilver (España)
        4F6E5580 Negro (USA y Europa)
        B552501C Blanco (USA y Europa)
        2CA88FAA Negro (España)
        32657121 Blanco (España)
        D4427FD1 Negro 2 (USA y Europa)
        777EB04F Blanco 2 (USA y Europa)
        06CE7DD3 Negro 2 (España)
        EA70C572 Blanco 2 (España)
        1D8A5220 Platino (USA) 1.0
        FFD28F00 HeartGold (USA)
        EBB387E7 SoulSilver (USA)
        """.Split('\n', StringSplitOptions.TrimEntries).ToDictionary(line => uint.Parse(line[..8], NumberStyles.HexNumber, CultureInfo.InvariantCulture), line => "Pokémon " + line[9..]);

    public static string? NameOf(uint sum) => Names.GetValueOrDefault(sum);
}
