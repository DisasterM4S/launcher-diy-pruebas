// Pokémon Y (USA): the game itself counts the surprise trades of the house in the northwest of Santalune City, two per Gym
// Badge, and picks what it gives when Launcher DIY is not following the run. Embedded in DiyPokemonWonderTrade3ds.java.
// It goes at 0x35E108, over a rendering function that neither code.bin nor any CRO module calls or points to.
//   arm-none-eabi-gcc -mcpu=mpcore -mthumb -mfloat-abi=soft -Os -ffreestanding -c PokemonYWonderTrade.c
//   arm-none-eabi-ld -e 0 -T a script with: SECTIONS { . = 0x35E108; .text : { *(.text.entry) *(.text*) *(.glue_7*)
//     *(.rodata*) . = ALIGN(4); levels = .; pool = . + 8; stones = pool + 364; } /DISCARD/ : { *(.ARM.*) *(.comment) } }
//   arm-none-eabi-objcopy -O binary
// Hooks (each replaces the first instruction): IsFlag 0x140170, SetFlag 0x3E3250 and the getters of the trade table for the
// species 0x3B0404, level 0x3B0394, nature 0x3AFD5C, held item 0x3B035C and "has a held item" 0x3B043C.
__asm__(R"(
.section .text.entry, "ax"
.syntax unified
.arm
_start:
is_flag:            @ replaces "cmp r1, #0" at 0x140170
  push {lr}
  ldr lr, =426
  cmp r1, lr
  pop {lr}
  bne 1f
  push {r4, lr}
  blx closed
  pop {r4, pc}
1: cmp r1, #0
  b 0x140174
set_flag:           @ replaces "cmp r1, #0" at 0x3e3250
  ldr r2, =426
  cmp r1, r2
  ldrbeq r2, [r0, #0x493]
  addeq r2, r2, #1
  strbeq r2, [r0, #0x493]
  cmp r1, #0
  b 0x3e3254
species: mov r1, #0
  b get
level: mov r1, #1
  b get
nature: mov r1, #2
  b get
item: mov r1, #3
  b get
has_item: mov r1, #4
get:
  cmp r0, #2
  beq 2f
  cmp r0, #9        @ original first instruction, then the original getter
  adr r2, back
  ldr pc, [r2, r1, lsl #2]
2: mov r0, r1
  push {r4, lr}
  blx offer
  pop {r4, pc}
back: .word 0x3b0408, 0x3b0398, 0x3afd60, 0x3b0360, 0x3b0440
  .pool
.section .text
)");
typedef unsigned char u8; typedef unsigned short u16; typedef unsigned int u32;
#define COUNT (0x2F4 + 0x19F)              // event flags 3320-3327: nothing in the game uses them
#define WORK 0x13148                       // event work inside the save
#define ENTRY ((const u8 *)0x005450C0)
#define PRIME 727
extern const u8 levels[8];
extern const u8 pool[4][91];              // one per two badges: species natural at both levels
extern const u16 stones[];                 // species | stone index << 10 (index 0-27: item 656 on; 28-63: item 752 on), ends with 0
static u32 badges(const u8 *save) { u32 b = save[0x3424], n = 0; while (b) { n += b & 1; b >>= 1; } return n; }
// IsFlag(426): the trade is closed while no trades remain.
u32 closed(const u8 *work) { return work[COUNT] >= 2 * badges(work - WORK); }
static const u8 *save(void) {
    const u8 *p = *(const u8 **)0x005E9E90;
    if (p && (p = *(const u8 **)(p + 0x1C))) p = *(const u8 **)p;
    return p;
}
// kind: 0 species, 1 level, 2 nature, 3 held item, 4 whether it has one. Launcher DIY writes its own offer in the table, which wins:
// it avoids the families the player already has and favours rare ones with more badges. The three high bits of its nature
// say which trade it is for (count & 7), so it does not outlive that trade; the randomizer leaves 0xFF, which is for none.
u32 offer(u32 kind) {
    const u8 *s = save();
    if (!s || ((ENTRY[0xC] & 31) < 25 && ENTRY[0xC] >> 5 == (s[WORK + COUNT] & 7))) {
        if (kind == 0) return *(const u16 *)ENTRY;
        if (kind == 1) return ENTRY[4];
        if (kind == 2) return ENTRY[0xC] & 31;
        u32 item = *(const u16 *)(ENTRY + 0x10);
        return kind == 3 ? item : item != 0;
    }
    u32 used = s[WORK + COUNT], tier = badges(s), seed = *(const u32 *)(s + 0x129B0) * 0x9E3779B1u, at, species;
    if (tier) tier--;
    if (kind == 1) return levels[tier];
    if (kind == 2) return ((seed >> 8) + used * 7) & 15;
    // Each trade takes the next one of a permutation of its list. The lists share no evolution line and have 16 each
    // (DiyPokemonDistinct), one for every trade of a run, so none repeats.
    u32 step = 1 + (seed >> 24), skip = used;
    at = seed >> 7 & 511;
    do {
        at += step;
        if (at >= PRIME) at -= PRIME;
        species = at;
    } while (species > 720 || !(pool[tier >> 1][species >> 3] >> (species & 7) & 1) || skip--);
    species++;
    if (kind == 0) return species;
    for (const u16 *p = stones; *p; p++) if ((*p & 1023) == species) {
        u32 stone = *p >> 10;
        return kind == 4 ? 1 : stone < 28 ? 656 + stone : 724 + stone;
    }
    return 0;
}
