"""Compila diy.c para Pokémon Platino (USA, rev. 0) o, con --diamante o --perla, para esos juegos (USA, rev. 5) o, con --heartgold, para
HeartGold (USA, rev. 0), y
deja el resultado en ../DiyPokemonPlatinumCode.java, ../DiyPokemonDiamondCode.java, ../DiyPokemonPearlCode.java
o ../DiyPokemonHeartGoldCode.java.

Necesita, en %LOCALAPPDATA%\\LauncherDIY-herramientas: armgcc, pokeplatinum-ref (descompilación), platinum-inc (cabeceras
de apoyo) y platinum-xmap/simbolos.json (simbolos-DP.json tiene las mismas funciones buscadas por su código en Diamante y simbolos-HG.json, en HeartGold). Solo hace falta para cambiar diy.c: el resultado se guarda en el proyecto.
Uso: python Compilar.py [--diamante|--perla|--heartgold] [--java]
"""
import json, os, re, struct, subprocess, sys

AQUI = os.path.dirname(os.path.abspath(__file__))
H = os.path.join(os.environ['LOCALAPPDATA'], 'LauncherDIY-herramientas')
GCC = os.path.join(H, 'armgcc/arm-gnu-toolchain-13.3.rel1-mingw-w64-i686-arm-none-eabi/bin/arm-none-eabi-')
REF = os.path.join(H, 'pokeplatinum-ref')
BASE = 0x01FFA000
ARM9, ITCM = -1, -2

from ganchos import GANCHOS, ELEGIR, GANCHOS_DP, ELEGIR_DP, GANCHOS_HG

PERLA = '--perla' in sys.argv
DP = PERLA or '--diamante' in sys.argv
HG = '--heartgold' in sys.argv
if DP:
    GANCHOS, ELEGIR = GANCHOS_DP, ELEGIR_DP
if HG:
    GANCHOS, ELEGIR = GANCHOS_HG, {}
CLASE = 'DiyPokemonHeartGoldCode' if HG else 'DiyPokemonPearlCode' if PERLA else 'DiyPokemonDiamondCode' if DP else 'DiyPokemonPlatinumCode'


def perla(overlay, donde):
    """En Perla lo que usamos del overlay 6 está 12 bytes después que en Diamante; todo lo demás, en el mismo sitio."""
    return donde + 12 if PERLA and overlay == 6 else donde


def simbolos():
    return json.load(open(os.path.join(H, 'platinum-xmap/simbolos%s.json' % ('-DP' if DP else '-HG' if HG else ''))))


def direccion(todos, nombre):
    lugares = todos[nombre]
    if nombre in ELEGIR:
        lugares = [l for l in lugares if l[1] == ELEGIR[nombre]]
    if len(lugares) != 1:
        raise SystemExit(f'{nombre}: {len(lugares)} direcciones {lugares}')
    return [lugares[0][0], perla(*lugares[0][:2]), *lugares[0][2:]]


def letras():
    tabla = {}
    for linea in open(os.path.join(REF, 'tools/msgenc/charmap.txt'), encoding='utf8'):
        m = re.match(r'\s*([0-9A-F]{4})=(.)$', linea.split('//')[0].rstrip('\n'))
        if m:
            tabla.setdefault(m[2], int(m[1], 16))
    tabla['\n'] = 0xE000
    return tabla


def textos(fuente):
    tabla = letras()

    def uno(m):
        texto = m[2].replace('\\n', '\n').replace('\\f', '\f')
        codigos = []
        for c in texto:
            if c not in tabla:
                raise SystemExit(f'Letra sin código: {c!r} en {m[1]}')
            codigos.append(tabla[c])
        return f'static const u16 {m[1]}[] = {{ {", ".join(map(hex, codigos + [0xFFFF]))} }};'
    return re.sub(r'^TEXTO\((\w+), "(.*)"\)$', uno, fuente, flags=re.M)


def ejecutar(*orden):
    r = subprocess.run(orden, capture_output=True, text=True, encoding='utf8', errors='replace')
    if r.returncode:
        raise SystemExit('\n'.join([l.replace(REF, '') for l in r.stderr.splitlines() if re.search('error|undefined', l)][:40]) or r.stderr[:4000])
    return r.stdout, r.stderr


def compilar(extra=''):
    """Devuelve (binario, direcciones de las funciones del módulo)."""
    tmp = os.path.join(H, 'platinum-inc/salida')
    os.makedirs(tmp, exist_ok=True)
    ruta = lambda n: os.path.join(tmp, n)
    fuente = textos(open(os.path.join(AQUI, 'diy.c'), encoding='utf8').read() + extra)
    open(ruta('diy.c'), 'w', encoding='utf8').write(fuente)
    inc = [x for d in (AQUI, os.path.join(H, 'platinum-inc'), REF, os.path.join(REF, 'include')) for x in ('-I', d)]
    _, avisos = ejecutar(GCC + 'gcc.exe', '-c', '-mthumb', '-mcpu=arm946e-s', '-Os', '-ffreestanding', '-fno-common', '-std=gnu99',
                         '-fno-short-enums', '-ffunction-sections', '-Werror=implicit-function-declaration', '-Werror=incompatible-pointer-types',
                         '-fno-tree-loop-distribute-patterns', *(['-DJUEGO_DP'] if DP else ['-DJUEGO_HG'] if HG else []), *inc, ruta('diy.c'), '-o', ruta('diy.o'))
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
        funcion = l[3] in ('.text', '.itcm') or 'text' in l[3]
        # Las rutinas de MSL son ARM; las del juego, Thumb.
        lineas += [f'.global {n}', f'.type {n}, %{"function" if funcion else "object"}', f'.set {n}, {l[1] | (1 if funcion else 0):#x}']
    open(ruta('juego.s'), 'w').write('\n'.join(lineas) + '\n')
    ejecutar(GCC + 'gcc.exe', '-c', '-mthumb', '-mcpu=arm946e-s', ruta('juego.s'), '-o', ruta('juego.o'))
    open(ruta('diy.ld'), 'w').write('SECTIONS { . = %#x; .t : { KEEP(*(.config)) *(.text*) *(.rodata*) *(.data*) *(.bss*) } /DISCARD/ : { *(.ARM*) *(.comment) *(.note*) } }' % BASE)
    ejecutar(GCC + 'gcc.exe', '-nostdlib', '-mthumb', '-mcpu=arm946e-s', '-Wl,-T,' + ruta('diy.ld'), '-Wl,--emit-relocs', ruta('diy.o'), ruta('juego.o'), '-lgcc', '-o', ruta('diy.elf'))
    ejecutar(GCC + 'objcopy.exe', '-O', 'binary', '-j', '.t', '--set-section-flags', '.t=alloc,load,contents', ruta('diy.elf'), ruta('diy.bin'))
    propios = {}
    for l in ejecutar(GCC + 'nm.exe', ruta('diy.elf'))[0].splitlines():
        a, t, n = l.split()
        if t in 'TtRrDdBb' and int(a, 16) >= BASE and int(a, 16) < 0x02000000:
            propios[n] = int(a, 16)
    # La consola lo carga por palabras: con otra medida el juego no arranca.
    datos = open(ruta('diy.bin'), 'rb').read()
    datos += bytes(-len(datos) % 4)
    if BASE + len(datos) > 0x02000000:
        raise SystemExit('El módulo no cabe en la ITCM')
    return datos, propios


def bl(desde, hasta):
    d = (hasta & ~1) - desde - 4
    assert -0x400000 <= d < 0x400000
    return struct.pack('<HH', 0xF000 | (d >> 12) & 0x7FF, 0xF800 | (d >> 1) & 0x7FF)


def ganchos(propios):
    """(opciones, overlay o -1, dirección, bytes esperados, bytes nuevos)."""
    todos = simbolos()
    salida = []
    for g in GANCHOS:
        opciones, overlay, donde = g[0], g[1], perla(g[1], g[2])
        if g[3] == 'bl':
            salida.append((opciones, overlay, donde, bl(donde, direccion(todos, g[4])[1]), bl(donde, propios[g[5]])))
        elif g[3] == 'saltar':  # Sustituye una función entera: ldr r3, [pc]; bx r3; dirección.
            assert donde % 4 == 0, hex(donde)
            salida.append((opciones, overlay, donde, bytes.fromhex(g[4]), struct.pack('<HHI', 0x4B00, 0x4718, propios[g[5]] | 1)))
        elif g[3] == 'cero':  # movs r0, #0; nop en lugar de la llamada.
            salida.append((opciones, overlay, donde, bl(donde, direccion(todos, g[4])[1]), struct.pack('<HH', 0x2000, 0x46C0)))
        elif g[3] == 'uno':
            salida.append((opciones, overlay, donde, bl(donde, direccion(todos, g[4])[1]), struct.pack('<HH', 0x2001, 0x46C0)))
        else:
            raise SystemExit(g)
    return salida


def java(datos, propios):
    filas = []
    for opciones, overlay, donde, antes, despues in ganchos(propios):
        filas.append(f'        {{ "{opciones}", "{overlay}", "{donde:08X}", "{antes.hex().upper()}", "{despues.hex().upper()}" }},')
    hexa = datos.hex().upper()
    trozos = [hexa[i:i + 120] for i in range(0, len(hexa), 120)]
    texto = f'''/**
 * Generado por Platino/Compilar.py a partir de Platino/diy.c. No se edita a mano.
 */
final class {CLASE} {{
    static final int BASE = 0x{BASE:08X};
    static final int LEVEL_CAP = 0x{propios['diyLevelCap'] | 1:08X};
    static final int BAG_INIT = 0x{propios['diyBagInit'] | 1:08X};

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
