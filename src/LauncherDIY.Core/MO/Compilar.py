"""Compila Gen1.asm, Gen2.asm y Gen3.c para los once juegos y deja el resultado en ../PokemonFieldHms.Code.cs.

Solo hace falta para cambiar esas rutinas: el resultado se guarda en el proyecto. Necesita, en %LOCALAPPDATA%\\LauncherDIY-herramientas:
rgbds, armgcc y pret/<juego>-sym (rama «symbols» de las descompilaciones de pret).
Uso: python -X utf8 Compilar.py "<carpeta con las ROM originales>"
"""
import glob, hashlib, os, re, struct, subprocess, sys, tempfile

AQUI = os.path.dirname(os.path.abspath(__file__))
H = os.path.join(os.environ['LOCALAPPDATA'], 'LauncherDIY-herramientas')
GCC = os.path.join(H, 'armgcc/arm-gnu-toolchain-13.3.rel1-mingw-w64-i686-arm-none-eabi/bin/arm-none-eabi-')
SITIO = 0xF02000  # after what PokemonGen3LevelCap installs

GAMES = [
    # title of the ROM, symbols, generation, options
    ('Red', 'pokered-sym/pokered', 1, {}), ('Blue', 'pokered-sym/pokeblue', 1, {}),
    ('Yellow', 'pokeyellow-sym/pokeyellow', 1, {}),
    ('Gold', 'pokegold-sym/pokegold', 2, {}), ('Silver', 'pokegold-sym/pokesilver', 2, {}),
    ('Crystal', 'pokecrystal-sym/pokecrystal', 2, {}),
    ('Ruby', 'pokeruby-sym/pokeruby', 3, dict(MOVES=14, HMS=8, FIRST=10, BADGES=0x807, RUBY=1)),
    ('Sapphire', 'pokeruby-sym/pokesapphire', 3, dict(MOVES=14, HMS=8, FIRST=10, BADGES=0x807, RUBY=1)),
    ('Emerald', 'pokeemerald-sym/pokeemerald', 3, dict(MOVES=14, HMS=8, FIRST=19, BADGES=0x867, EMERALD=1)),
    ('FireRed', 'pokefirered-sym/pokefirered', 3, dict(MOVES=12, HMS=7, FIRST=18, BADGES=0x820)),
    ('LeafGreen', 'pokefirered-sym/pokeleafgreen', 3, dict(MOVES=12, HMS=7, FIRST=18, BADGES=0x820)),
]


def ejecuta(*orden):
    hecho = subprocess.run(orden, capture_output=True, text=True)
    if hecho.returncode:
        raise SystemExit(hecho.stdout + hecho.stderr)
    return hecho.stdout


def simbolos_gb(archivo):
    """Nombre -> (banco, dirección)."""
    return {m[3]: (int(m[1], 16), int(m[2], 16)) for m in
            re.finditer(r'^([0-9a-f]{2}):([0-9a-f]{4}) (\S+)$', open(archivo + '.sym', encoding='utf8').read(), re.M)}


def gb(rom, simbolos, generacion, tmp):
    fuente = open(f'{AQUI}/Gen{generacion}.asm', encoding='utf8').read()
    fijos = dict(EGG=0xFD, MONMENUITEM_STATS=15)
    nombres = {n for n in re.findall(r'\b[A-Za-z]\w+', re.sub(r';.*', '', fuente)) if n in simbolos or n in fijos}
    propios = set(re.findall(r'^(\w+):', fuente, re.M))
    ceros = ''.join(f'DEF {n} EQU ${fijos.get(n) if n in fijos else simbolos[n][1]:04x}\n' for n in sorted(nombres - propios))
    open(f'{tmp}/a.asm', 'w', encoding='utf8').write(ceros + fuente)
    ejecuta(f'{H}/rgbds/rgbasm', '-o', f'{tmp}/a.o', f'{tmp}/a.asm')
    ejecuta(f'{H}/rgbds/rgblink', '-o', f'{tmp}/a.gb', '-n', f'{tmp}/a.sym', '-m', f'{tmp}/a.map', f'{tmp}/a.o')
    imagen, nuevos = open(f'{tmp}/a.gb', 'rb').read(), simbolos_gb(f'{tmp}/a')
    cambios = []
    for banco, inicio, fin in seccion_gb(f'{tmp}/a.map'):
        lugar = (banco - 1) * 0x4000 + inicio
        cambios.append((lugar, bytes(fin - inicio + 1), imagen[lugar:lugar + fin - inicio + 1]))

    def cambia(donde, antes, despues):
        assert rom[donde:donde + len(antes)] == antes, hex(donde)
        cambios.append((donde, antes, despues))

    def lugar(nombre):
        banco, direccion = simbolos[nombre]
        return (banco - 1) * 0x4000 + direccion

    def llamada(nombre, en, tras=b''):
        """La única llamada a la función dentro de los 400 bytes que siguen a otra."""
        busca = tras + b'\xCD' + struct.pack('<H', simbolos[nombre][1])
        trozo = rom[lugar(en):lugar(en) + 400]
        assert trozo.count(busca) >= 1, nombre
        return lugar(en) + trozo.index(busca) + len(tras)

    if generacion == 1:
        donde = llamada('GetMonFieldMoves', 'DisplayFieldMoveMonMenu')
        cambia(donde, rom[donde:donde + 3], b'\xCD' + struct.pack('<H', nuevos['Moves'][1]))
    else:
        donde = lugar('CheckPartyMove')
        cambia(donde, bytes.fromhex('1E00AF'), b'\xC3' + struct.pack('<H', nuevos['PartyMove'][1]))
        donde = llamada('AddMonMenuItem', 'GetMonSubmenuItems', b'\x3E\x0F')
        cambia(donde, rom[donde:donde + 3], b'\xCD' + struct.pack('<H', nuevos['Menu'][1]))
    return cambios


def seccion_gb(mapa):
    banco = 0
    for linea in open(mapa, encoding='utf8'):
        if m := re.match(r'ROMX bank #(\d+)', linea):
            banco = int(m[1])
        elif m := re.search(r'SECTION: \$([0-9a-f]+)-\$([0-9a-f]+)', linea):
            yield banco, int(m[1], 16), int(m[2], 16)


def gba(rom, archivo, opciones, tmp):
    simbolos = {m[2]: (int(m[1], 16)) for m in
                re.finditer(r'^([0-9a-f]{8}) \w [0-9a-f]{8} (\S+)$', open(archivo + '.sym', encoding='utf8').read(), re.M)}
    ruby = 'RUBY' in opciones
    otros = dict(GetMonData=['GetMonData', 'GetMonData3', 'GetMonData2'], MonKnowsMove=['MonKnowsMove', 'pokemon_has_move'],
                 sFieldMoves=['sFieldMoves', 'sPokeMenuFieldMoves'],
                 sFieldMoveCursorCallbacks=['sFieldMoveCursorCallbacks', 'sFieldMoveFuncs'],
                 FIELD_CALLBACK=['gFieldCallback2', 'gFieldCallback'])
    faltan = 'sPokeMenuOptionsNo sPokeMenuOptionsOrder gLastFieldPokeMenuOpened' if ruby else 'sPartyMenuInternal'
    faltan += ' InBattlePike' if 'EMERALD' in opciones else ''
    usados = 'gPlayerParty gSpecialVar_Result gSpecialVar_0x8004 GetMonData MonKnowsMove CanMonLearnTMHM CheckBagHasItem FlagGet ' \
             'ItemIsMail ScriptReadHalfword TestPlayerAvatarFlags gPostMenuFieldCallback FIELD_CALLBACK sFieldMoves ' \
             'sFieldMoveCursorCallbacks ' + faltan
    # Data addresses go as they are and functions with the Thumb bit, through small jumps of the linker.
    enlace = ''
    for n in usados.split():
        direccion = next(simbolos[o] for o in otros.get(n, [n]) if o in simbolos)
        es_funcion = direccion >> 24 == 8 and not n.startswith('s')
        enlace += f'.global {n}\n' + (f'.thumb_func\n.type {n}, %function\n' if es_funcion else '') + f'.set {n}, 0x{direccion:08x}{" + 1" if es_funcion else ""}\n'
    open(f'{tmp}/s.s', 'w').write('.syntax unified\n.thumb\n' + enlace)
    ejecuta(GCC + 'gcc', '-mthumb', '-mcpu=arm7tdmi', '-Os', '-ffreestanding', '-nostdlib', '-mlong-calls', '-fno-toplevel-reorder',
            '-Wall', '-Werror', *[f'-D{k}={v}' for k, v in opciones.items()], f'-Wl,-Ttext=0x{0x8000000 + SITIO:x}',
            '-Wl,--build-id=none', '-Wl,-e,Menu', '-o', f'{tmp}/a.elf', f'{AQUI}/Gen3.c', f'{tmp}/s.s')
    ejecuta(GCC + 'objcopy', '-O', 'binary', f'{tmp}/a.elf', f'{tmp}/a.bin')
    codigo = open(f'{tmp}/a.bin', 'rb').read()
    nuevos = {l.split()[2]: int(l.split()[0], 16) for l in ejecuta(GCC + 'nm', f'{tmp}/a.elf').splitlines()}
    cambios = [(SITIO, b'\xFF' * len(codigo), codigo)]
    for viejo, nuevo in (('ScrCmd_checkpartymove',) * 2, ('PartyHasMonWithSurf',) * 2,
                         ('sub_8089A8C' if ruby else 'SetPartyMonFieldSelectionActions', 'Menu')):
        donde = simbolos[viejo] - 0x8000000
        assert donde % 4 == 0
        cambios.append((donde, rom[donde:donde + 8], bytes.fromhex('004B1847') + struct.pack('<I', nuevos[nuevo] | 1)))
    return cambios


def main():
    roms = {}
    for archivo in glob.glob(glob.escape(sys.argv[1]) + '/*.gb*'):
        roms[re.search(r'- (\w+) Version', archivo)[1]] = open(archivo, 'rb').read()
    salida = ['namespace LauncherDIY.Core;', '', '// Lo escribe MO/Compilar.py.', 'internal static partial class PokemonFieldHms', '{',
              '    // Por el SHA-256 de cada juego, lo que cambia: dirección, lo que había y lo que queda.',
              '    private static readonly Dictionary<string, Change[]> Games = new()', '    {']
    for juego, archivo, generacion, opciones in GAMES:
        rom = roms[juego]
        with tempfile.TemporaryDirectory() as tmp:
            ruta = f'{H}/pret/{archivo}'
            cambios = gba(rom, ruta, opciones, tmp) if generacion == 3 else gb(rom, simbolos_gb(ruta), generacion, tmp)
        for donde, antes, despues in cambios:
            assert rom[donde:donde + len(antes)] == antes, (juego, hex(donde))
        print(juego, [(hex(d), len(n)) for d, _, n in cambios])
        salida += [f'        // {juego}', f'        ["{hashlib.sha256(rom).hexdigest().upper()}"] =', '        [']
        for donde, antes, despues in cambios:
            previo = 'null' if len(set(antes)) == 1 else f'"{antes.hex().upper()}"'
            salida.append(f'            new(0x{donde:X}, {previo},')
            trozos = [despues.hex().upper()[i:i + 100] for i in range(0, len(despues) * 2, 100)]
            salida.append(' +\n'.join(f'                "{t}"' for t in trozos) + '),')
        salida.append('        ],')
    salida += ['    };', '}', '']
    open(f'{AQUI}/../PokemonFieldHms.Code.cs', 'w', encoding='utf8', newline='\n').write('\n'.join(salida))


main()
