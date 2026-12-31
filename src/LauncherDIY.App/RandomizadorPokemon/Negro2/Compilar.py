"""Compila diy.c para Pokémon Boundless Black 2 v1.1.0 y deja el resultado en ../DiyPokemonBoundlessCode.java.

Con --negro2, --blanco2, --negro o --blanco, para esos juegos sin el parche: DiyPokemonBlack2Code.java, DiyPokemonWhite2Code.java,
DiyPokemonBlackCode.java y DiyPokemonWhiteCode.java.

Necesita, en %LOCALAPPDATA%\\LauncherDIY-herramientas: armgcc, pokebw2-ref (descompilación) y bw2-inc (cabeceras de apoyo).
Solo hace falta para cambiar diy.c: el resultado se guarda en el proyecto.
Uso: python -X utf8 Compilar.py [--negro2 | --blanco2 | --negro | --blanco] [--java]
"""
import bisect, glob, os, re, struct, subprocess, sys

AQUI = os.path.dirname(os.path.abspath(__file__))
H = os.path.join(os.environ['LOCALAPPDATA'], 'LauncherDIY-herramientas')
GCC = os.path.join(H, 'armgcc/arm-gnu-toolchain-13.3.rel1-mingw-w64-i686-arm-none-eabi/bin/arm-none-eabi-')
REF = os.path.join(H, 'pokebw2-ref')
# El sitio libre empieza donde acaba lo que carga el juego o el parche, y es lo que dice la dirección de LIBRE. Lo que ocupe el
# módulo se le quita a la memoria del juego.
CLASE, CONFIG, BASE, LIBRE, OPCIONES = ('DiyPokemonBlack2Code', 'b2_us', 0x021FD080, 0x0207B3F0, ['-DBLACK2', '-DORIGINAL']) if '--negro2' in sys.argv else \
    ('DiyPokemonWhite2Code', 'w2_us', 0x021FD0C0, 0x0207B41C, ['-DWHITE2', '-DORIGINAL']) if '--blanco2' in sys.argv else \
    ('DiyPokemonBlackCode', 'negro', 0x02213D20, 0x02086744, ['-DBLACK2', '-DORIGINAL', '-DPRIMEROS']) if '--negro' in sys.argv else \
    ('DiyPokemonWhiteCode', 'blanco', 0x02213D40, 0x0208675C, ['-DBLACK2', '-DORIGINAL', '-DPRIMEROS']) if '--blanco' in sys.argv else \
    ('DiyPokemonBoundlessCode', 'b2_us', 0x02232080, 0x0207B3F0, ['-DBLACK2'])
ORIGINAL = '-DORIGINAL' in OPCIONES
BLANCO = CONFIG == 'blanco'
MAXIMO = 0x2400

import ganchos as G
from ganchos import ELEGIR, PARCHE


def simbolos(juego=CONFIG):
    """Nombre -> [(overlay o -1, dirección, si es función, si es Thumb)]."""
    if juego in ('negro', 'blanco'):
        return {n: [(l[0], l[3] if BLANCO else l[2], l[1] != 'd', l[1] == 't')] for n, l in G.PRIMEROS.items()}
    todos = {n: [(-1, a, f, True)] for n, (a, f) in PARCHE.items() if not ORIGINAL}
    config = os.path.join(REF, 'config', juego, 'arm9')
    for archivo in [config + '/symbols.txt', *glob.glob(config + '/overlays/ov*/symbols.txt')]:
        ov = re.search(r'ov(\d+)[\\/]symbols', archivo)
        for linea in open(archivo, encoding='utf8'):
            m = re.match(r'(\S+) kind:(\w+)(?:\((\w+))?.*addr:0x([0-9a-f]+)', linea)
            if m:
                todos.setdefault(m[1], []).append((int(ov[1]) if ov else -1, int(m[4], 16), m[2] == 'function', m[3] == 'thumb'))
    return todos


def lista():
    """Los ganchos del juego que se compila: las direcciones están en Negro 2, y Blanco 2 las tiene en las mismas funciones."""
    if CONFIG in ('negro', 'blanco'):
        return [g[:2] + (g[3] if BLANCO else g[2],) + g[4:] for g in G.GANCHOS_PRIMEROS]
    if CONFIG == 'b2_us':
        return G.del_juego() if ORIGINAL else G.GANCHOS
    negro, blanco = simbolos('b2_us'), simbolos()
    salida = []
    for g in G.del_juego():
        lugares = sorted((l[1], n) for n, ls in negro.items() for l in ls if l[0] == g[1])
        inicio, nombre = lugares[bisect.bisect_right(lugares, (g[2], '~')) - 1]
        otros = [l[1] for l in blanco[nombre] if l[0] == g[1]]
        if len(otros) != 1:
            raise SystemExit(f'{nombre}: {len(otros)} direcciones en Blanco 2')
        salida.append(g[:2] + (otros[0] + g[2] - inicio,) + g[3:])
    return salida


def direccion(todos, nombre):
    lugares = todos[nombre]
    if nombre in ELEGIR:
        lugares = [l for l in lugares if l[0] == ELEGIR[nombre]]
    if len(lugares) != 1:
        raise SystemExit(f'{nombre}: {len(lugares)} direcciones {lugares}')
    return lugares[0]


def textos(fuente):
    def uno(m):
        codigos = [0xFFFE if c == '\n' else ord(c) for c in m[2].replace('\\n', '\n')]
        return f'static const u16 {m[1]}[] = {{ {", ".join(map(hex, codigos + [0xFFFF]))} }};'
    return re.sub(r'^TEXTO\((\w+), "(.*)"\)$', uno, fuente, flags=re.M)


def ejecutar(*orden):
    r = subprocess.run(orden, capture_output=True, text=True, encoding='utf8', errors='replace')
    if r.returncode:
        raise SystemExit('\n'.join([l.replace(REF, '') for l in r.stderr.splitlines() if re.search('error|undefined', l)][:40]) or r.stderr[:4000])
    return r.stdout, r.stderr


def compilar(extra=''):
    """Devuelve (binario, direcciones de las funciones del módulo)."""
    tmp = os.path.join(H, 'bw2-inc/salida')
    os.makedirs(tmp, exist_ok=True)
    ruta = lambda n: os.path.join(tmp, n)
    fuente = textos(open(os.path.join(AQUI, 'diy.c'), encoding='utf8').read() + extra)
    open(ruta('diy.c'), 'w', encoding='utf8').write(fuente)
    inc = [x for d in (os.path.join(H, 'bw2-inc'), os.path.join(REF, 'include'), *glob.glob(REF + '/lib/*/include')) for x in ('-I', d)]
    _, avisos = ejecutar(GCC + 'gcc.exe', '-c', '-mthumb', '-mcpu=arm946e-s', '-Os', '-ffreestanding', '-fno-common', '-std=gnu99', *OPCIONES,
                         '-fno-short-enums', '-ffunction-sections', '-Werror=implicit-function-declaration', '-Werror=incompatible-pointer-types',
                         '-fno-tree-loop-distribute-patterns', *inc, ruta('diy.c'), '-o', ruta('diy.o'))
    for l in avisos.splitlines():
        if 'diy.c' in l and 'warning' in l:
            print(l)
    libres = [l.split()[-1] for l in ejecutar(GCC + 'nm.exe', '-u', ruta('diy.o'))[0].splitlines()]
    todos = simbolos()
    lineas = ['.syntax unified', '.thumb']
    for n in libres:
        if n.startswith('__aeabi_'):  # División: la pone libgcc.
            continue
        if n not in todos:
            raise SystemExit('No está en el juego: ' + n)
        l = direccion(todos, n)
        lineas += [f'.global {n}', f'.type {n}, %{"function" if l[2] else "object"}', f'.set {n}, {l[1] | l[3] if l[2] else l[1]:#x}']
    open(ruta('juego.s'), 'w').write('\n'.join(lineas) + '\n')
    ejecutar(GCC + 'gcc.exe', '-c', '-mthumb', '-mcpu=arm946e-s', ruta('juego.s'), '-o', ruta('juego.o'))
    open(ruta('diy.ld'), 'w').write('SECTIONS { . = %#x; .t : { KEEP(*(.config)) *(.text*) *(.rodata*) *(.data*) *(.bss*) } /DISCARD/ : { *(.ARM*) *(.comment) *(.note*) } }' % BASE)
    ejecutar(GCC + 'gcc.exe', '-nostdlib', '-mthumb', '-mcpu=arm946e-s', '-Wl,-T,' + ruta('diy.ld'), '-Wl,--emit-relocs', ruta('diy.o'), ruta('juego.o'), '-lgcc', '-o', ruta('diy.elf'))
    ejecutar(GCC + 'objcopy.exe', '-O', 'binary', '-j', '.t', '--set-section-flags', '.t=alloc,load,contents', ruta('diy.elf'), ruta('diy.bin'))
    propios = {}
    for l in ejecutar(GCC + 'nm.exe', ruta('diy.elf'))[0].splitlines():
        a, t, n = l.split()
        if t in 'TtRrDdBb' and BASE <= int(a, 16) < BASE + MAXIMO:
            propios[n] = int(a, 16)
    # La consola lo carga en trozos de 32.
    datos = open(ruta('diy.bin'), 'rb').read()
    datos += bytes(-len(datos) % 32)
    if len(datos) > MAXIMO:
        raise SystemExit(f'El módulo ocupa demasiado: {len(datos)}')
    return datos, propios


def bl(desde, hasta):
    d = (hasta & ~1) - desde - 4
    assert -0x400000 <= d < 0x400000
    return struct.pack('<HH', 0xF000 | (d >> 12) & 0x7FF, 0xF800 | (d >> 1) & 0x7FF)


def llamada(desde, funcion):
    """Lo que tiene el juego donde llama a esa función: BLX si es de ARM."""
    _, hasta, _, thumb = funcion
    if thumb:
        return bl(desde, hasta)
    d = hasta - (desde + 4 & ~3)
    assert d % 4 == 0 and -0x400000 <= d < 0x400000
    return struct.pack('<HH', 0xF000 | (d >> 12) & 0x7FF, 0xE800 | (d >> 1) & 0x7FF)


def ganchos(propios):
    """(opciones, overlay o -1, dirección, bytes esperados, bytes nuevos)."""
    todos = simbolos()
    salida = []
    for g in lista():
        opciones, overlay, donde = g[0], g[1], g[2]
        if g[3] == 'bl':
            salida.append((opciones, overlay, donde, llamada(donde, direccion(todos, g[4])), bl(donde, propios[g[5]])))
        elif g[3] == 'saltar':  # Sustituye una función entera: ldr r3, [pc]; bx r3; dirección. Los bytes de antes no se miran.
            assert donde % 4 == 0, hex(donde)
            salida.append((opciones, overlay, donde, b'', struct.pack('<HHI', 0x4B00, 0x4718, propios[g[5]] | 1)))
        elif g[3] == 'puntero':
            salida.append((opciones, overlay, donde, struct.pack('<I', direccion(todos, g[4])[1] | 1), struct.pack('<I', propios[g[5]] | 1)))
        elif g[3] == 'uno':
            salida.append((opciones, overlay, donde, llamada(donde, direccion(todos, g[4])), struct.pack('<HH', 0x2001, 0x46C0)))
        else:
            raise SystemExit(g)
    return salida


def java(datos, propios):
    filas = []
    for opciones, overlay, donde, antes, despues in ganchos(propios):
        filas.append(f'        {{ "{opciones}", "{overlay}", "{donde:08X}", "{antes.hex().upper()}", "{despues.hex().upper()}" }},')
    hexa = datos.hex().upper()
    trozos = [hexa[i:i + 120] for i in range(0, len(hexa), 120)]
    extra = f'    /** Dónde guarda el juego el principio de la memoria libre, y la función del límite de nivel. */\n    static final int FREE_MEMORY_AT = 0x{LIBRE:08X}, LEVEL_CAP = 0x{propios["diyLevelCap"] | 1:08X};\n' if ORIGINAL else ''
    texto = f'''/**
 * Generado por Negro2/Compilar.py a partir de Negro2/diy.c. No se edita a mano.
 */
final class {CLASE} {{
    static final int BASE = 0x{BASE:08X};
{extra}
    /** Opciones (cualquiera de ellas), overlay (-1 es el ARM9), dirección, bytes originales y bytes nuevos. */
    static final String[][] HOOKS = {{
{chr(10).join(filas)}
    }};

    static final String[] CODE = {{
{chr(10).join('        "' + t + '",' for t in trozos)}
    }};

    private {CLASE}() {{
    }}
}}
'''
    open(os.path.join(AQUI, f'../{CLASE}.java'), 'w', encoding='utf8', newline='\n').write(texto)


if __name__ == '__main__':
    datos, propios = compilar()
    print(len(datos), 'bytes;', len(ganchos(propios)), 'ganchos')
    if '--java' in sys.argv:
        java(datos, propios)
