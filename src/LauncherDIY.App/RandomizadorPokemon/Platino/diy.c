// Reglas de Launcher DIY para Pokémon Platino (USA, rev. 0) y, con JUEGO_DP, para Diamante y Perla (USA, rev. 5), que comparten
// casi todo su código. Se compila con Compilar.py, que deja el resultado en DiyPokemonPlatinumCode.java y DiyPokemonDiamondCode.java. Va en la ITCM, después de lo que añaden ZX y el límite de nivel. Los nombres del juego
// son los de la descompilación pública pret/pokeplatinum; las cabeceras y direcciones no se guardan en el proyecto.
#include "juego.h"

enum {
    MART_CANDIES = 1 << 0, QUICK_BALLS = 1 << 1, SHINY = 1 << 2, FAST_EGGS = 1 << 3, FIELD_HMS = 1 << 4,
    HEALING = 1 << 5, PERMADEATH = 1 << 6, NUZLOCKE = 1 << 7, DUPLICATES = 1 << 8, LEAGUE = 1 << 9, VIALS = 1 << 10,
    HEART_SCALES = 1 << 11, STARTING_CANDIES = 1 << 12, WONDER_TRADES = 1 << 13,
};

#ifdef JUEGO_HG
#define ZONES 256
#define ZONE_OF(label) gConfig.zoneOf[label]
#else
#define ZONES 126
#define ZONE_OF(label) gConfig.zone[label]
#endif
#define NO_ZONE 0xFF
#define VIAL ITEM_BERRY_JUICE
#define VIAL_COUNT 2
#define DEAD_BOX 17
#define SE_HEAL 1516 // SEQ_SE_DP_KAIFUKU
// Sin usar en el juego: 112 marcas de entrenadores que no existen y marcas y variables sueltas.
#ifdef JUEGO_HG
#define FLAG_ACTIVE 2099
#define FLAG_ZONE 2100
#define FLAG_GAME_CLEAR 0x964
#else
#define FLAG_ZONE 2288
#define FLAG_ACTIVE 0x3BF
#endif
#define VAR_TRADES 0x406C
// Lo que mueven el tope las cartas de medalla: medallas que se tienen en el byte bajo y 128 más el cambio en el alto. La escribe
// Launcher DIY en la partida (MelonGame.cs).
#define VAR_CAP_CHANGE 0x406D

// Lo escribe el adaptador Java al crear la variante.
typedef struct Config {
    u32 magic;
    u32 options;
    void (*bagInit)(Bag *bag);
    u8 caps[8];
    u8 league[8]; // Aaron, Bertha, Flint, Lucian y Cynthia, ya con el margen.
    u8 zone[128]; // Nombre de lugar -> número de zona.
    u16 family[496];
    // Intercambios prodigiosos, por especie: nivel mínimo (0 si no se ofrece), nivel en el que ya habría evolucionado y rareza.
    u8 tradeLevel[496], tradeEvolves[496], tradeTier[496];
    u32 tradeNames; // Motes añadidos al banco de nombres de los intercambios.
#ifdef JUEGO_HG
    u8 zoneOf[256]; // Nombre de lugar -> número de zona.
    u8 johto[16], kanto[16]; // Marca de la medalla y tope hasta tenerla, de menor a mayor.
    u8 countCap[17]; // Tope con ese número de medallas: el nivel de los intercambios.
    u8 leagueCap; // Tope de la Liga sin sus reglas.
#endif
} Config;

__attribute__((section(".config"), used)) volatile Config gConfig = { .magic = 0x50594944 };

#define ON(option) (gConfig.options & (option))

TEXTO(txtSpent, "Ya gastaste tu oportunidad\nen esta zona.")
TEXTO(txtFree, "Captura disponible")
TEXTO(txtGone, "Captura gastada")
TEXTO(txtHealing, "Aún no puedes curar: espera a que\nel rival use un objeto así.")
TEXTO(txtVial, "¡El Vial ha curado a todo el equipo!")
TEXTO(txtNoNeed, "Tu equipo ya está en plena forma.")
TEXTO(txtDead, "Muertos")

static struct {
    u8 credits[6];
    u8 blocked, counts, duplicate, zone;
} gBattle;

static VarsFlags *flags(void) { return SaveData_GetVarsFlags(SaveData_Ptr()); }
static u32 badges(void) { return TrainerInfo_BadgeCount(SaveData_GetTrainerInfo(SaveData_Ptr())); }
static u32 mapId(void) { return FieldOverworldState_GetPlayerLocation(SaveData_GetFieldOverworldState(SaveData_Ptr()))->mapHeaderID; }

// ---- Límite de nivel

#ifdef JUEGO_HG
static BOOL gameClear(void) { return VarsFlags_CheckFlag(flags(), FLAG_GAME_CLEAR); }

static u32 pending(u32 owned, const volatile u8 *caps)
{
    for (int i = 0; i < 16; i += 2)
        if (!(owned & caps[i])) return caps[i + 1];
    return 0;
}

// Las salas de la Liga son mapas seguidos: Will, Koga, Bruno, Karen y Lance.
#define MAP_WILL 301
u32 diyLevelCap(void)
{
    u8 *profile = (u8 *)SaveData_GetTrainerInfo(SaveData_Ptr());
    u32 cap = pending(profile[0x1A], gConfig.johto), room = mapId() - MAP_WILL;
    if (cap) return cap;
    if (!gameClear()) return ON(LEAGUE) ? gConfig.league[room < 5 ? room : 0] : gConfig.leagueCap;
    cap = pending(profile[0x1F], gConfig.kanto);
    return cap ? cap : 100;
}

static u32 tradeCap(u32 count) { return gConfig.countCap[count - 1]; }
#else
static u32 tradeCap(u32 count) { return gConfig.caps[count - 1]; }

static int leagueRoom(u32 map)
{
    switch (map) {
    case MAP_HEADER_POKEMON_LEAGUE_BERTHA_ROOM: return 1;
    case MAP_HEADER_POKEMON_LEAGUE_FLINT_ROOM: return 2;
    case MAP_HEADER_POKEMON_LEAGUE_LUCIAN_ROOM: return 3;
    case MAP_HEADER_POKEMON_LEAGUE_CHAMPION_ROOM: return 4;
    }
    return 0;
}

u32 diyLevelCap(void)
{
    u32 count = badges();
    if (count < 8) {
        u16 change = *VarsFlags_GetVarAddress(flags(), VAR_CAP_CHANGE);
        return gConfig.caps[count] + (change && (change & 0xFF) == count ? (change >> 8) - 128 : 0);
    }
    if (!ON(LEAGUE) || SystemFlag_CheckGameCompleted(flags())) return 100;
    return gConfig.league[leagueRoom(mapId())];
}
#endif

// ---- Tiendas

static BOOL inLeagueShop(void)
{
    u32 map = mapId();
#ifdef JUEGO_HG
    return map == MAP_WILL - 1;
#else
    return map == MAP_HEADER_POKEMON_LEAGUE_NORTH_POKECENTER_1F || map == MAP_HEADER_POKEMON_LEAGUE_SOUTH_POKECENTER_1F;
#endif
}

static BOOL onSale(const u16 *items, int count, u16 item)
{
    for (int i = 0; i < count; i++)
        if (items[i] == item) return TRUE;
    return FALSE;
}

static int stock(const u16 *items, u16 *copy, int max)
{
    int n = 0;
    BOOL filter = ON(LEAGUE) && !inLeagueShop();
    for (; *items != SHOP_ITEM_END && n < max; items++)
        if (!filter || (*items != ITEM_FULL_RESTORE && *items != ITEM_MAX_ELIXIR)) copy[n++] = *items;
    return n;
}

#ifdef JUEGO_HG
#define START_SHOP(list) Shop_Start(task, fs, list, type, count, 0, 0)
#else
#define START_SHOP(list) Shop_Start(task, fs, list, type, count)
#endif

void diyCommonMart(FieldTask *task, FieldSystem *fs, u16 *items, u8 type, BOOL count)
{
    u16 list[64];
    int n = stock(items, list, 58);
    if (ON(QUICK_BALLS) && badges() >= 3 && !onSale(list, n, ITEM_QUICK_BALL)) list[n++] = ITEM_QUICK_BALL;
    if (ON(MART_CANDIES) && !onSale(list, n, ITEM_RARE_CANDY)) list[n++] = ITEM_RARE_CANDY;
    if (ON(LEAGUE) && inLeagueShop()) {
        if (!onSale(list, n, ITEM_FULL_RESTORE)) list[n++] = ITEM_FULL_RESTORE;
        if (!onSale(list, n, ITEM_MAX_ELIXIR)) list[n++] = ITEM_MAX_ELIXIR;
    }
    list[n] = SHOP_ITEM_END;
    START_SHOP(list);
}

void diySpecialMart(FieldTask *task, FieldSystem *fs, u16 *items, u8 type, BOOL count)
{
#ifdef JUEGO_HG
    if (inLeagueShop()) { diyCommonMart(task, fs, items, type, count); return; } // Aquí la de la Liga es una tienda de estas.
#endif
    u16 list[64];
    list[stock(items, list, 62)] = SHOP_ITEM_END;
    START_SHOP(list[0] == SHOP_ITEM_END ? items : list);
}

// ---- Variocolores: hasta ocho intentos, así que son variocolores de verdad para cualquier programa.

static BOOL isMineShiny(Pokemon *mon)
{
    return Pokemon_IsPersonalityShiny(TrainerInfo_ID(SaveData_GetTrainerInfo(SaveData_Ptr())), Pokemon_GetValue(mon, MON_DATA_PERSONALITY, NULL));
}

void diyWildNature(Pokemon *mon, u16 species, u8 level, u8 ivs, u8 nature)
{
    for (int i = 0; i < 8; i++) {
        sub_02074044(mon, species, level, ivs, nature);
        if (isMineShiny(mon)) return;
    }
}

void diyWildGender(Pokemon *mon, u16 species, u8 level, u8 ivs, u8 gender, u8 nature, u8 letter)
{
    for (int i = 0; i < 8; i++) {
        sub_02074088(mon, species, level, ivs, gender, nature, letter);
        if (isMineShiny(mon)) return;
    }
}

// Regalos y Huevos. Se respeta la naturaleza heredada con Piedra Eterna: solo cambia lo que no la toca.
void diyGiftMon(Pokemon *mon, int species, int level, int ivs, BOOL fixed, u32 personality, int source, u32 otid)
{
    u32 id = TrainerInfo_ID(SaveData_GetTrainerInfo(SaveData_Ptr())), pid = personality;
    u8 nature = Pokemon_GetNatureOf(personality);
    for (int i = 0; i < 7 && !(fixed && Pokemon_IsPersonalityShiny(id, pid)); ) {
        pid = LCRNG_Next() | ((u32)LCRNG_Next() << 16);
        if (fixed && Pokemon_GetNatureOf(pid) != nature) continue;
        i++;
        if (Pokemon_IsPersonalityShiny(id, pid)) { personality = pid; fixed = TRUE; break; }
    }
    Pokemon_InitWith(mon, species, level, ivs, fixed, personality, source, otid);
}

// ---- Huevos: 50 pasos por ciclo y dos ciclos, o uno con Cuerpo Llama o Escudo Magma.

int diyEggCycle(FieldSystem *fs) { return 50; }

int diyEggSubtract(Party *party)
{
    int left = Party_GetEggCyclesToSubtract(party) == 2 ? 0 : 1;
    for (int i = 0; i < Party_GetCurrentCount(party); i++) {
        Pokemon *mon = Party_GetPokemonBySlotIndex(party, i);
        if (Pokemon_GetValue(mon, MON_DATA_IS_EGG, NULL) && (int)Pokemon_GetValue(mon, MON_DATA_FRIENDSHIP, NULL) > left)
            Pokemon_SetValue(mon, MON_DATA_FRIENDSHIP, &left);
    }
    return 1;
}

#if !defined(JUEGO_DP) && !defined(JUEGO_HG)
// Un Huevo nace siempre al nivel 1: el de la ruleta y el de las cartas, al que indica la experiencia que ya trae.
void diyHatch(Pokemon *egg, enum HeapID heap)
{
    u32 experience = Pokemon_GetValue(egg, MON_DATA_EXPERIENCE, NULL);
    Egg_CreateHatchedMon(egg, heap);
    if (experience <= (u32)Pokemon_GetValue(egg, MON_DATA_EXPERIENCE, NULL)) return;
    Pokemon_SetValue(egg, MON_DATA_EXPERIENCE, &experience);
    Pokemon_CalcLevelAndStats(egg);
}
#endif

// ---- MO sin enseñarlas

static int slotFor(Party *party, u16 move, Pokemon *only)
{
    int count = Party_GetCurrentCount(party), able = -1;
    u16 item = 0;
    for (u16 i = ITEM_HM01; i <= ITEM_HM08; i++)
        if (Item_MoveForTMHM(i) == move) item = i;
    if (move == MOVE_FLASH)
        for (u16 i = ITEM_TM01; i <= ITEM_TM92; i++)
            if (Item_MoveForTMHM(i) == move) item = i;
    BOOL owned = item && Bag_CanRemoveItem(SaveData_GetBag(SaveData_Ptr()), item, 1, HEAP_ID_FIELD3);
    for (int i = 0; i < count; i++) {
        Pokemon *mon = Party_GetPokemonBySlotIndex(party, i);
        if (only && mon != only) continue;
        // Se descifra una sola vez: el juego pregunta por Cascada mientras se anda.
        BOOL open = Pokemon_EnterDecryptionContext(mon), knows = FALSE;
        if (!Pokemon_GetValue(mon, MON_DATA_IS_EGG, NULL)) {
            for (int m = 0; m < 4 && !knows; m++) knows = Pokemon_GetValue(mon, MON_DATA_MOVE1 + m, NULL) == move;
            if (!knows && able < 0 && owned && Pokemon_CanLearnTM(mon, Item_TMHMNumber(item))) able = i;
        }
        Pokemon_ExitDecryptionContext(mon, open);
        if (knows) return i;
    }
    return able;
}

BOOL diyFindSlotWithMove(ScriptContext *ctx)
{
    u16 *dest = ScriptContext_GetVarPointer(ctx);
    u16 move = ScriptContext_GetVar(ctx);
    int slot = slotFor(SaveData_GetParty(SAVE_OF(ctx->fieldSystem)), move, NULL);
    *dest = slot < 0 ? MAX_PARTY_SIZE : slot;
    return FALSE;
}

int diyPartyHasMove(Party *party, u16 move)
{
    // Cascada se pregunta treinta veces por segundo: vale lo que se vio hace medio segundo.
    static int last;
    static u8 left;
    if (move == MOVE_WATERFALL && left) { left--; return last; }
    int slot = slotFor(party, move, NULL);
    if (slot < 0) slot = PARTY_SLOT_NONE;
    if (move == MOVE_WATERFALL) { last = slot; left = 15; }
    return slot;
}

// Volar, Destello y Despejar no se usan hablando con nada: se añaden al menú del Pokémon que pueda aprenderlas.
u8 diyPartyMenu(PartyMenuApplication *app, u8 *entries)
{
#ifdef JUEGO_HG
    static const u16 moves[] = { MOVE_FLY, MOVE_FLASH };
#else
    static const u16 moves[] = { MOVE_FLY, MOVE_FLASH, MOVE_DEFOG };
#endif
    u8 count = GetContextMenuEntriesForPartyMon(app, entries);
    Party *party = PARTY_OF(app);
    Pokemon *mon = Party_GetPokemonBySlotIndex(party, PARTY_SLOT(app));
    if (Pokemon_GetValue(mon, MON_DATA_IS_EGG, NULL)) return count;
    int known = count - 4;
    for (u32 i = 0; i < sizeof moves / 2 && known >= 0 && known < 4; i++) {
        BOOL knows = FALSE;
        for (int m = 0; m < 4; m++)
            if (Pokemon_GetValue(mon, MON_DATA_MOVE1 + m, NULL) == moves[i]) knows = TRUE;
        if (knows || slotFor(party, moves[i], mon) < 0) continue;
#ifdef JUEGO_HG
        entries[count] = GetFieldMoveIndex(moves[i]); // Aquí van detrás de Salir.
#else
        for (int e = count; e > 1 + known; e--) entries[e] = entries[e - 1];
        entries[1 + known] = GetFieldMoveIndex(moves[i]);
#endif
        PartyMenu_SetKnownFieldMove(app, moves[i], known);
        known++;
        count++;
    }
    return count;
}

// ---- Curaciones tras el rival. Cada objeto del rival da un crédito de su nivel, del 1 al 5.

static int medicine(u16 item)
{
    static const u8 list[][2] = {
        { ITEM_POTION, 1 }, { ITEM_ANTIDOTE, 1 }, { ITEM_BURN_HEAL, 1 }, { ITEM_ICE_HEAL, 1 }, { ITEM_AWAKENING, 1 },
        { ITEM_PARLYZ_HEAL, 1 }, { ITEM_FRESH_WATER, 1 }, { ITEM_ENERGYPOWDER, 1 }, { ITEM_HEAL_POWDER, 1 },
        { ITEM_BERRY_JUICE, 1 }, { ITEM_CHERI_BERRY, 1 }, { ITEM_CHESTO_BERRY, 1 }, { ITEM_PECHA_BERRY, 1 },
        { ITEM_RAWST_BERRY, 1 }, { ITEM_ASPEAR_BERRY, 1 }, { ITEM_ORAN_BERRY, 1 }, { ITEM_PERSIM_BERRY, 1 },
        { ITEM_SUPER_POTION, 2 }, { ITEM_FULL_HEAL, 2 }, { ITEM_SODA_POP, 2 }, { ITEM_LEMONADE, 2 },
        { ITEM_MOOMOO_MILK, 2 }, { ITEM_ETHER, 2 }, { ITEM_LAVA_COOKIE, 2 }, { ITEM_OLD_GATEAU, 2 },
        { ITEM_LEPPA_BERRY, 2 }, { ITEM_LUM_BERRY, 2 }, { ITEM_SITRUS_BERRY, 2 }, { ITEM_HYPER_POTION, 3 },
        { ITEM_ENERGY_ROOT, 3 }, { ITEM_MAX_ETHER, 3 }, { ITEM_ELIXIR, 3 }, { ITEM_MAX_POTION, 4 },
        { ITEM_MAX_ELIXIR, 4 }, { ITEM_REVIVE, 4 }, { ITEM_FULL_RESTORE, 5 }, { ITEM_MAX_REVIVE, 5 },
        { ITEM_REVIVAL_HERB, 5 }, { ITEM_SACRED_ASH, 5 },
    };
    for (u32 i = 0; i < sizeof list / 2; i++)
        if (list[i][0] == item) return list[i][1];
    return 0;
}

int diyOpponentItem(BattleSystem *bs, BattleContext *ctx, int attacker)
{
    if (BattleSystem_GetBattlerSide(bs, attacker)) gBattle.credits[medicine(OPPONENT_ITEM(ctx, attacker))]++;
    return BattleSystem_RandomOpponent(bs, ctx, attacker);
}

void diyUseMedicine(BattleSystem *bs, u16 item, u16 category, enum HeapID heap)
{
    int level = medicine(item);
    for (int i = level; level && i < 6; i++)
        if (gBattle.credits[i]) { gBattle.credits[i]--; break; }
    UseBagItem(bs, item, category, heap);
}

static int refuse(BattleBag *bag, const u16 *text)
{
    String_CopyChars(BAG_TEXT(bag), text);
    BattleBagText_DisplayMessage(bag);
    BAG_STATE(bag) = TASK_STATE_CLEAR_ERROR_MESSAGE;
    return TASK_STATE_AWAITING_TEXT_FINISH;
}

int diyBattleBag(BattleBag *bag)
{
    u16 item = BAG_ITEM(bag);
    if (BAG_POCKET(bag) == BATTLE_POCKET_INDEX_POKE_BALLS) {
        if (ON(NUZLOCKE) && gBattle.blocked) return refuse(bag, txtSpent);
    } else if (ON(HEALING) && medicine(item)) {
        int i = medicine(item);
        while (i < 6 && !gBattle.credits[i]) i++;
        if (i == 6) return refuse(bag, txtHealing);
    }
    return TryUseItem(bag);
}

// ---- Nuzlocke y muerte permanente

#ifdef JUEGO_HG
#define HG_BATTLES (1 << 12 | 1 << 13) // El concurso de bichos y la casa de entrenadores.
#else
#define HG_BATTLES 0
#endif
#define ODD_BATTLE (BATTLE_TYPE_LINK | BATTLE_TYPE_SAFARI | BATTLE_TYPE_FRONTIER | BATTLE_TYPE_PAL_PARK | BATTLE_TYPE_CATCH_TUTORIAL | HG_BATTLES)

static BOOL active(Bag *bag)
{
    if (VarsFlags_CheckFlag(flags(), FLAG_ACTIVE)) return TRUE;
    for (u16 i = ITEM_MASTER_BALL; i <= ITEM_CHERISH_BALL; i++)
        if (Bag_CanRemoveItem(bag, i, 1, HEAP_ID_FIELD3)) { VarsFlags_SetFlag(flags(), FLAG_ACTIVE); return TRUE; }
    return FALSE;
}

static BOOL familyOwned(u16 species)
{
    Pokedex *dex = SaveData_GetPokedex(SaveData_Ptr());
    u16 family = gConfig.family[species];
    for (u16 i = 1; i <= 493; i++)
        if (gConfig.family[i] == family && Pokedex_HasCaughtSpecies(dex, i)) return TRUE;
    return FALSE;
}

void diyBattleStart(FieldSystem *fs, FieldBattleDTO *dto)
{
    u8 *clear = (u8 *)&gBattle;
    for (u32 i = 0; i < sizeof gBattle; i++) clear[i] = 0;
    BOOL playing = active(SaveData_GetBag(SAVE_OF(fs)));
    if (ON(NUZLOCKE) && playing && !(dto->battleType & (ODD_BATTLE | BATTLE_TYPE_TRAINER))) {
        u32 label = MapHeader_GetMapLabelTextID(MAP_OF(fs));
        u8 zone = label < ZONES ? ZONE_OF(label) : NO_ZONE;
        Pokemon *wild = Party_GetPokemonBySlotIndex(dto->parties[1], 0);
        BOOL shiny = Pokemon_IsShiny(wild);
        if (zone != NO_ZONE) {
            BOOL spent = VarsFlags_CheckFlag(flags(), FLAG_ZONE + zone);
            gBattle.zone = zone;
            gBattle.blocked = spent && !shiny;
            gBattle.counts = !spent && !shiny && !(dto->battleType & BATTLE_TYPE_DOUBLES);
            gBattle.duplicate = ON(DUPLICATES) && familyOwned(Pokemon_GetValue(wild, MON_DATA_SPECIES, NULL));
        }
    }
    FieldSystem_StartBattleProcess(fs, dto);
}

// Junto al cartel con el nombre del lugar, otro dice si aún da captura. Solo donde salen Pokémon salvajes, en ese mapa o en
// otro del mismo lugar. En Prado Aromaflor solo salen con miel, y eso no lo dice el mapa.
#define FLOAROMA_MEADOW 58
static u8 placeZone(u32 label)
{
    if (label >= ZONES || ZONE_OF(label) == NO_ZONE) return NO_ZONE;
#ifndef JUEGO_HG
    if (label == FLOAROMA_MEADOW) return ZONE_OF(label);
#endif
    for (int map = 0; map < MAP_HEADER_COUNT; map++)
        if (MapHeader_GetMapLabelTextID(map) == label && MapHeader_HasWildEncounters(map)) return ZONE_OF(label);
    return NO_ZONE;
}

#ifdef JUEGO_HG
#define POPUP_ROWS 4
#define POPUP_Y 8
#define POPUP_COLOR TEXT_COLOR(1, 2, 0)
#else
#define POPUP_ROWS 5
#define POPUP_Y 16
#define POPUP_COLOR TEXT_COLOR(3, 2, 0)
#endif
void diyMapName(MapNamePopUp *popup, const String *name)
{
    u8 zone = placeZone(POPUP_LABEL(popup));
    Window *window = POPUP_WINDOW(popup);
    if (zone != NO_ZONE && active(SaveData_GetBag(SaveData_Ptr()))) {
        u32 *tiles = window->pixels;
        String *state = String_Init(24, HEAP_ID_FIELD1);
        String_CopyChars(state, VarsFlags_CheckFlag(flags(), FLAG_ZONE + zone) ? txtGone : txtFree);
        int width = Font_CalcStringWidth(FONT_SYSTEM, state, 0);
#ifdef JUEGO_DP
        // Aquí el cartel es tan ancho como el nombre: un remate a cada lado y el centro repetido. El otro va justo después.
        int end = 0, middle = (width + 11) / 8;
        for (int x = 0; x < 32; x++)
            for (int i = 0; i < 8; i++)
                if (tiles[(32 + x) * 8 + i]) end = x + 1;
        if (end > 2 && end + middle + 2 <= 32) {
            for (int y = 0; y < 3; y++)
                for (int x = 0; x < middle + 2; x++)
                    for (int i = 0; i < 8; i++)
                        tiles[(y * 32 + end + x) * 8 + i] = tiles[(y * 32 + (x == 0 ? 0 : x <= middle ? 1 : end - 1)) * 8 + i];
            int left = end * 8 + ((middle + 2) * 8 - width) / 2;
            Text_AddPrinterWithParamsAndColor(window, FONT_SYSTEM, state, left, 3, TEXT_SPEED_INSTANT, TEXT_COLOR(1, 2, 0), NULL);
        }
#else
        // El cartel ocupa 17 de las 32 casillas de su ventana: en las otras 15 va otro igual, sin dos del centro.
        for (int y = 0; y < POPUP_ROWS; y++)
            for (int x = 0; x < 15 * 8; x++) tiles[(y * 32 + 17) * 8 + x] = tiles[y * 32 * 8 + x + (x < 13 * 8 ? 0 : 16)];
        int left = 17 * 8 + (15 * 8 - width) / 2;
        Text_AddPrinterWithParamsAndColor(window, FONT_SYSTEM, state, left, POPUP_Y, TEXT_SPEED_INSTANT, POPUP_COLOR, NULL);
#endif
        String_Free(state);
    }
    MapNamePopUp_PrintMapName(popup, name);
}

static void bury(SaveData *save, Party *party)
{
    PCBoxes *boxes = SaveData_GetPCBoxes(save);
    int count = Party_GetCurrentCount(party), alive = 0, dead = 0;
    for (int i = 0; i < count; i++) {
        Pokemon *mon = Party_GetPokemonBySlotIndex(party, i);
        if (Pokemon_GetValue(mon, MON_DATA_IS_EGG, NULL)) continue;
        if (Pokemon_GetValue(mon, MON_DATA_HP, NULL)) alive++;
        else dead++;
    }
    if (!dead) return;
    if (!alive) SoftReset(0);
    for (int i = count - 1; i >= 0; i--) {
        Pokemon *mon = Party_GetPokemonBySlotIndex(party, i);
        if (Pokemon_GetValue(mon, MON_DATA_IS_EGG, NULL) || Pokemon_GetValue(mon, MON_DATA_HP, NULL)) continue;
        u32 item = Pokemon_GetValue(mon, MON_DATA_HELD_ITEM, NULL), none = 0;
        if (item && !Item_IsMail(item) && Bag_TryAddItem(SaveData_GetBag(save), item, 1, HEAP_ID_FIELD3))
            Pokemon_SetValue(mon, MON_DATA_HELD_ITEM, &none);
        BoxPokemon *box = Pokemon_GetBoxPokemon(mon);
        if (PCBoxes_TryStoreBoxMonInBox(boxes, DEAD_BOX, box)) {
            String *name = String_Init(16, HEAP_ID_FIELD3);
            String_CopyChars(name, txtDead);
            PCBoxes_RenameBox(boxes, DEAD_BOX, name);
            String_Free(name);
        } else if (!PCBoxes_TryStoreBoxMon(boxes, box)) {
            continue;
        }
        Party_RemovePokemonBySlotIndex(party, i);
    }
}

void diyBattleEnd(const FieldBattleDTO *dto, FieldSystem *fs)
{
    FieldBattleDTO_UpdateFieldSystem(dto, fs);
    if (dto->battleType & ODD_BATTLE) return;
    if (gBattle.counts && ((dto->resultMask & 0xF) == BATTLE_RESULT_CAPTURED_MON || !gBattle.duplicate))
        VarsFlags_SetFlag(flags(), FLAG_ZONE + gBattle.zone);
    if (ON(PERMADEATH) && active(SaveData_GetBag(SAVE_OF(fs)))) bury(SAVE_OF(fs), SaveData_GetParty(SAVE_OF(fs)));
}

// ---- Mochila inicial y Viales

void diyBagInit(Bag *bag)
{
    gConfig.bagInit(bag);
    BagItem *medicines = MEDICINE_OF(bag);
    if (ON(STARTING_CANDIES)) { medicines->item = ITEM_RARE_CANDY; medicines->quantity = 999; medicines++; }
    if (ON(VIALS)) { medicines->item = VIAL; medicines->quantity = VIAL_COUNT; }
    if (ON(HEART_SCALES)) { bag->items[0].item = ITEM_HEART_SCALE; bag->items[0].quantity = 999; }
}

void diyHealParty(Party *party)
{
    Party_HealAllMembers(party);
    if (!ON(VIALS)) return;
    Bag *bag = SaveData_GetBag(SaveData_Ptr());
    int have = Bag_GetItemQuantity(bag, VIAL, HEAP_ID_FIELD3);
    if (have < VIAL_COUNT) Bag_TryAddItem(bag, VIAL, VIAL_COUNT - have, HEAP_ID_FIELD3);
}

// ---- Intercambios prodigiosos. La especie sale de la partida y del número de intercambio: reiniciar no la cambia.

#ifdef JUEGO_HG
#define NPC_TRADE 0 // Bellsprout por Onix, en Ciudad Malva.
#else
#define NPC_TRADE NPC_TRADE_KAZZA_ABRA
#endif

static u16 *tradesDone(void) { return VarsFlags_GetVarAddress(flags(), VAR_TRADES); }

static u32 roll(u32 *seed)
{
    *seed = *seed * 1103515245 + 24691;
    return *seed >> 16;
}

static u8 gOwned[62]; // Familias que ya se han tenido.

static BOOL owned(u32 species) { return gOwned[gConfig.family[species] >> 3] >> (gConfig.family[species] & 7) & 1; }

static BOOL offered(u32 species, u32 level) { return gConfig.tradeLevel[species] && gConfig.tradeLevel[species] <= level && level < gConfig.tradeEvolves[species]; }

NPCTradeData *diyTradeInit(enum HeapID heap, u32 id)
{
    NPCTradeData *data = NPCTrade_Init(heap, id);
    if (id != NPC_TRADE) return data;
    NPCTradeMon *mon = data->npcTradeMon;
    u32 count = badges(), done = *tradesDone(), trainer = TrainerInfo_ID(SaveData_GetTrainerInfo(SaveData_Ptr()));
    mon->species = 0;
    if (done >= 2 * count) return data;
    u32 level = tradeCap(count), total = 0, seed = trainer ^ (done * 0x9E3779B9);
    Pokedex *dex = SaveData_GetPokedex(SaveData_Ptr());
    for (u32 i = 0; i < sizeof gOwned; i++) gOwned[i] = 0;
    for (u32 i = 1; i <= 493; i++)
        if (Pokedex_HasCaughtSpecies(dex, i)) gOwned[gConfig.family[i] >> 3] |= 1 << (gConfig.family[i] & 7);
    BOOL fresh = FALSE;
    for (u32 i = 1; i <= 493 && !fresh; i++) fresh = offered(i, level) && !owned(i);
    // Dos vueltas: la primera suma los pesos y la segunda elige.
    u32 goal = 0;
    for (int pass = 0; pass < 2; pass++) {
        if (pass) { roll(&seed); roll(&seed); goal = ((roll(&seed) << 15) ^ roll(&seed)) % total; }
        for (u32 i = 1; i <= 493; i++) {
            if (!offered(i, level) || (fresh && owned(i))) continue;
            u32 weight = 20 + (count - 1) * gConfig.tradeTier[i];
            if (!pass) total += weight;
            else if (goal < weight) { mon->species = i; break; }
            else goal -= weight;
        }
        if (!total) return data;
    }
    u32 *ivs = &mon->hpIV;
    for (int i = 0; i < 6; i++) ivs[i] = roll(&seed) & 31;
    do mon->personality = (roll(&seed) << 16) ^ roll(&seed) ^ (roll(&seed) << 8);
    while (Pokemon_IsPersonalityShiny(mon->otID, mon->personality));
    mon->heldItem = 0;
    return data;
}

#ifdef JUEGO_HG
#define CREATE_TRADE(level) NPCTrade_CreateMon(mon, trade, level, id, map, met, heap)
void diyTradeCreate(Pokemon *mon, NPCTradeMon *trade, u32 level, u32 id, u32 map, u32 met, enum HeapID heap)
#else
#define CREATE_TRADE(level) NPCTrade_CreateMon(mon, trade, level, id, heap, map)
void diyTradeCreate(Pokemon *mon, NPCTradeMon *trade, u32 level, u32 id, enum HeapID heap, u32 map)
#endif
{
    if (id != NPC_TRADE) { CREATE_TRADE(level); return; }
    u32 count = badges(), done = (*tradesDone())++;
    CREATE_TRADE(count ? tradeCap(count) : level);
    u32 first = TrainerInfo_ID(SaveData_GetTrainerInfo(SaveData_Ptr())) & 0xFFFF;
    MessageLoader *names = MessageLoader_Init(MSG_LOADER_LOAD_ON_DEMAND, MSG_NARC, TRADE_NAMES_BANK, heap);
    String *name = MessageLoader_GetNewString(names, 2 * MAX_NPC_TRADES + (first + done * 37) % gConfig.tradeNames);
    Pokemon_SetValue(mon, MON_DATA_NICKNAME_STRING, name);
    String_Free(name);
    MessageLoader_Free(names);
}

static BOOL needsHealing(Party *party)
{
    for (int i = 0; i < Party_GetCurrentCount(party); i++) {
        Pokemon *mon = Party_GetPokemonBySlotIndex(party, i);
        if (Pokemon_GetValue(mon, MON_DATA_IS_EGG, NULL)) continue;
        if (Pokemon_GetValue(mon, MON_DATA_HP, NULL) < Pokemon_GetValue(mon, MON_DATA_MAX_HP, NULL) ||
            Pokemon_GetValue(mon, MON_DATA_STATUS, NULL)) return TRUE;
        for (int m = 0; m < 4; m++)
            if (Pokemon_GetValue(mon, MON_DATA_MOVE1 + m, NULL) &&
                Pokemon_GetValue(mon, MON_DATA_MOVE1_PP + m, NULL) < Pokemon_GetValue(mon, MON_DATA_MOVE1_MAX_PP + m, NULL)) return TRUE;
    }
    return FALSE;
}

BOOL diyUseItemInBag(BagController *controller, u16 item)
{
    if (item != VIAL) return UseItemInBag(controller, item);
    Party *party = SaveData_GetParty(SaveData_Ptr());
    BOOL needed = needsHealing(party);
    if (needed) {
        Party_HealAllMembers(party);
        Sound_PlayEffect(SE_HEAL);
    }
    USED_COUNT(controller) = needed; // Los que se gastan.
    String_CopyChars(USED_TEXT(controller), needed ? txtVial : txtNoNeed);
    return TRUE;
}
