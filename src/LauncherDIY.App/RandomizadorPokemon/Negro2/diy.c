// Reglas de Launcher DIY para Pokémon Negro, Blanco, Negro 2 y Blanco 2 (USA) y para Boundless Black 2 v1.1.0, que es un parche
// de Negro 2. Se compila con Compilar.py, que deja el resultado en DiyPokemonBlackCode.java, DiyPokemonWhiteCode.java,
// DiyPokemonBlack2Code.java, DiyPokemonWhite2Code.java y DiyPokemonBoundlessCode.java. Va al principio de la memoria libre.
// ORIGINAL es que no lleva el parche, y PRIMEROS, que es Negro o Blanco.
// Los nombres del juego son los de la descompilación pública pokebw2; las cabeceras y direcciones no se guardan en el proyecto.
// No hay descompilación de Negro y Blanco: sus direcciones, en ganchos.py, son las de las mismas funciones, y aquí está lo que
// guardan en otro sitio.
#include "types.h"
#include "app/bag/bag_item_menu.h"
#include "app/party_list/party_list.h"
#include "battle/battle_result.h"
#include "battle/select/select_bag_main.h"
#include "communication/communication_field_trade.h"
#include "constants/battle.h"
#include "constants/items.h"
#include "constants/moves.h"
#include "constants/pokemon.h"
#include "constants/sound.h"
#include "gfl/archive/archive_arc_tool.h"
#include "gfl/heap/heap.h"
#include "gfl/text/text_string_buffer.h"
#include "pml/pml_item.h"
#include "pml/pml_pokemon_party.h"
#include "system/battle/battle_setup.h"
#include "system/game/game_data.h"
#include "system/game/game_event_work.h"
#include "system/game/game_system.h"
#include "system/player/player_my_status.h"
#include "system/save_data/save_data_bag.h"
#include "system/save_data/save_data_box.h"
#include "system/save_data/save_data_pokedex.h"
#include "system/save_data/save_data_save_control.h"
#include "field/event/event_hm_event.h"
#include "field/player/player_state.h"

enum {
    MART_CANDIES = 1 << 0, QUICK_BALLS = 1 << 1, HEALING = 1 << 2, PERMADEATH = 1 << 3, NUZLOCKE = 1 << 4,
    DUPLICATES = 1 << 5, LEAGUE = 1 << 6, VIALS = 1 << 7, HEART_SCALES = 1 << 8, STARTING_CANDIES = 1 << 9,
};

#ifdef ORIGINAL
#define SPECIES 649
#else
#define SPECIES 1085
#endif
#define PLACES 176
#define NO_ZONE 0xFF
#define VIAL ITEM_BERRY_JUICE
#define VIAL_COUNT 2
#define DEAD_BOX 7 // La última de las ocho que hay siempre.
#ifdef PRIMEROS
#define ARC_TRADES 165
#else
#define ARC_TRADES 163
#endif

#ifdef ORIGINAL
#include "constants/flags.h"
#include "field/encounter/encounter_pokemon_set.h"
#include "system/ui/ui_key_info.h"
#ifdef PRIMEROS
// Ni los guiones, ni los mapas ni el código las usan.
#define VAR_ZONES 0x40E8 // Ocho.
#define VAR_TRADES 0x40F0
#define VAR_OFFERED 0x40F1 // Si queda algún intercambio: se lo dice al guion.
#define VAR_ACTIVE 0x40F2
#else
// Las últimas variables que guarda la partida: ni los guiones ni el código las usan.
#define VAR_ZONES 0x41A0 // Ocho.
#define VAR_TRADES 0x41A8
#define VAR_ACTIVE 0x41AA
#endif
#else
// Variables que el parche guarda en la partida y que ninguno de sus guiones usa.
#define VAR_STORY_CAP 0x5001 // Esta es suya: el tope que marca la historia.
#define VAR_ZONES 0x51A0     // Ocho.
#define VAR_TRADES 0x51A8
// Lo que mueven el tope las cartas de medalla: medallas que se tienen en el byte bajo y 128 más el cambio en el alto. La escribe
// Launcher DIY en la partida (MelonGame.cs).
#define VAR_CAP_CHANGE 0x51A9
#define VAR_ACTIVE 0x51AA
#endif

// Lo escribe el adaptador Java al crear la variante.
typedef struct DiyConfig {
    u32 magic;
    u32 options;
    u8 caps[9];
    u8 story[100]; // Tope de la historia -> el de esta variante.
    u8 league[5];  // Los cuatro del Alto Mando y el Campeón, ya con el margen.
    u8 leagueZone[5]; // En Negro y Blanco, el último es el lugar del castillo de N.
    u8 leaguePlace;
    u8 tradeOffer; // Archivo del intercambio prodigioso; el siguiente tiene las tablas.
    u8 wildZones;  // Las zonas con número menor tienen Pokémon salvajes.
    u16 tradeNameFirst, tradeNameCount;
    u8 zone[PLACES]; // Nombre de lugar -> número de zona.
#ifdef ORIGINAL
    u8 levels[3][8]; // Los topes por medallas en Fácil, Normal y Desafío.
#endif
} DiyConfig;

// Tablas, en su propio archivo: se leen cuando hacen falta. Nivel mínimo al que se ofrece (0, nunca), nivel en el que ya
// habría evolucionado y rareza.
typedef struct Tables {
    u16 family[SPECIES + 1];
    u8 level[SPECIES + 1], evolves[SPECIES + 1], tier[SPECIES + 1];
} Tables;

__attribute__((section(".config"), used)) volatile DiyConfig gConfig = { .magic = 0x50594944 };

#define ON(option) (gConfig.options & (option))

TEXTO(txtSpent, "Ya gastaste tu oportunidad en esta zona.")
TEXTO(txtFree, "   Captura libre")
TEXTO(txtGone, "   Captura gastada")
TEXTO(txtHealing, "Aún no puedes curar: espera a que\nel rival use un objeto así.")
#ifndef ORIGINAL
TEXTO(txtOnlyHealing, "Contra entrenadores, de la mochila\nsolo puedes usar curas.")
#endif
TEXTO(txtVial, "¡El Vial ha curado a todo el equipo!")
TEXTO(txtNoNeed, "Tu equipo ya está en plena forma.")
TEXTO(txtDead, "Muertos")

static struct {
    u8 credits[6];
    u8 blocked, counts, duplicate, zone, trainer;
} gBattle;

extern GameSystem *g_GameSystem;

// Del juego, sin cabecera.
typedef struct BattleCall {
    GameSystem *gsys;
    GameData *data;
    BattleSetup *setup;
} BattleCall;

// Junto al nombre del lugar: es el cartel que sale al entrar.
typedef struct PlaceSign {
    u8 before[0x1C];
    StringBuf *name;
    u8 count, season;
#ifdef PRIMEROS
    u8 between[0x24];
#endif
    u16 zone;
} PlaceSign;

// Lo que Negro y Blanco guardan en otro sitio.
#ifdef PRIMEROS
#define AT(type, base, offset) (*(type *)((u8 *)(base) + (offset)))
#define RESULT(setup) AT(u32, setup, 0x8C)
#define MENU_TEXT(work) AT(StringBuf *, work, 0x528)
#define MENU_STATE(work) AT(ItemMenuState, work, 0x4F8)
#define LIST_MODE(work) AT(u32, AT(u8 *, work, 0x280), 0x34)
#define LIST_FLAGS(work) AT(u16, AT(u8 *, work, 0x280), 0x1E)
#else
#define RESULT(setup) (setup)->result
#define MENU_TEXT(work) (work)->expandBuf
#define MENU_STATE(work) (work)->state
#define LIST_MODE(work) (work)->param->mode
#define LIST_FLAGS(work) (work)->param->action.flags
#endif

void PokemonParty_UtilUpdateHatchSteps(PokemonParty *party);
u8 GetClientIDFromMonID(u8 id);
u8 GetMonID(void *mon);
u8 GetPlayerClientID(void *mainModule);
BOOL IsAllyClientID(u8 a, u8 b);
u16 GetBattleMonHeldItem(void *mon);
u8 UseBagItem(void *flow, void *mon, u16 item, u8 param, u8 slot);
void BattleBagBmp_OpenMessage(BattleBagWork *work);
int BattleBagMain_CheckUse(BattleBagWork *work);
void EventBattleCall_Setup(void *work, GameSystem *gsys, BattleSetup *setup);
void EventBattleCall_SyncGameDataOnReturn(BattleCall *work, GameData *data);
void PlaceName_LoadMessage(PlaceSign *sign);
void OS_ResetSystem(u32 parameter);
void ItemMenu_SubItem(ItemMenuWork *work, u32 count);
void ItemMenu_StateShowMessage(ItemMenuWork *work);
s32 ItemMenu_FindFieldUse(u16 item);
void GFL_SoundSEPlay(u32 sound);
#ifdef ORIGINAL
void ServerControl_ChangeHeldItem(void *flow, void *mon, u16 item, BOOL consume);
#define hackChangeHeldItem ServerControl_ChangeHeldItem
u32 GetZoneEasyChallengeModeLevelAdjust(u16 zone);
u32 FieldEncounter_GenPID(const EncounterManager *manager, void *personal, void *param);
#define hackArcRead GFL_ArcSystemReadHeapNew
extern u8 sItemMenuFieldUses[];
#ifdef PRIMEROS
BOOL Item_IsMachine(u16 item);
void Egg_SetPID(void *parents, u32 *egg);
extern u16 *gShopLists[];
extern u8 gShopCounts[];
#endif
#define hackFieldUses sItemMenuFieldUses
void PokemonListMenu_SetItems(PokemonListWork *work, PokemonListMenu *menu, const u32 *items);
#else
void hackChangeHeldItem(void *flow, void *mon, u16 item, BOOL consume);
void *hackArcRead(u32 arc, u32 file, HeapID heap);
extern u8 hackFieldUses[];
BOOL hackNoBag(void);
BOOL IsBagEnabled(void *mainModule);
#endif

static GameData *game(void) { return GSYS_GetGameData(g_GameSystem); }
static u16 *var(u16 number) { return EventWork_GetWorkPtr(GameData_GetEventWork(game()), number); }
static u32 badges(void) { return getBadgeCount(getTrainerCardDataBlkAddress(game())); }
static u32 zoneId(void) { return PlayerState_GetZoneID(GameData_GetPlayerState(game())); }
static u32 get(PartyPkm *mon, PkmField field) { return PokemonParty_GetParam(mon, field, NULL); }

#ifdef PRIMEROS
// ---- Límite de nivel. Como en Negro 2, sin dificultades: tras el Alto Mando viene el castillo de N, y no el Campeón.

u32 diyLevelCap(void)
{
    if (!g_GameSystem || !game()) return 100;
    u32 count = badges(), most = 0, zone = zoneId();
    if (count < 8) return gConfig.levels[0][count];
    if (EventWork_FlagGet(GameData_GetEventWork(game()), EVENT_FLAG_GAME_CLEARED)) return 100;
    if (ZoneData_GetPlaceNameID(zone) == gConfig.leagueZone[4]) return gConfig.league[4];
    for (int i = 0; i < 4; i++) {
        if (gConfig.leagueZone[i] == zone) return gConfig.league[i];
        if (gConfig.league[i] > most) most = gConfig.league[i];
    }
    return most;
}
#elif defined(ORIGINAL)
// ---- Límite de nivel. DiyPokemonLevelCapDs lo pone donde hace falta: esta función lo sustituye cuando la Liga tiene sus reglas.

u32 diyLevelCap(void)
{
    if (!g_GameSystem || !game()) return 100;
    u32 count = badges(), mode = GetGameDifficulty(getKeyInfoSaveBlk(GameData_GetSaveControl(game()))), most = 0, zone = zoneId();
    if (mode > 2) mode = 1;
    if (count < 8) return gConfig.levels[mode][count];
    if (EventWork_FlagGet(GameData_GetEventWork(game()), EVENT_FLAG_GAME_CLEARED)) return 100;
    for (int i = 0; i < 5; i++) {
        // En Fácil y en Desafío, el juego suma o resta a los rivales los niveles que dice cada sala.
        s32 level = gConfig.league[i], change = (s16)GetZoneEasyChallengeModeLevelAdjust(gConfig.leagueZone[i]);
        level += mode == 0 ? -change : mode == 2 ? change : 0;
        if (level > 100) level = 100;
        if (gConfig.leagueZone[i] == zone) return level;
        if (i < 4 && level > most) most = level;
    }
    return most;
}
#else
// ---- Límite de nivel. El parche ya tiene el suyo, por medallas y por la historia: aquí solo cambian los números.

u32 diyLevelCap(void)
{
    if (!g_GameSystem || !game()) return 0;
    u32 story = *var(VAR_STORY_CAP), count = badges();
    if (story > 99) return 0;
    if (count > 8) count = 8;
    if (count == 8 && ON(LEAGUE)) {
        u32 zone = zoneId(), most = 0;
        for (int i = 0; i < 5; i++) {
            if (gConfig.leagueZone[i] == zone) return gConfig.league[i];
            if (i < 4 && gConfig.league[i] > most) most = gConfig.league[i];
        }
        return most;
    }
    u32 cap = gConfig.caps[count];
    if (gConfig.story[story] > cap) cap = gConfig.story[story];
    u32 change = *var(VAR_CAP_CHANGE);
    if (change && (change & 0xFF) == count) cap += (change >> 8) - 128;
    return cap > 100 ? 100 : cap;
}
#endif

// ---- Tiendas: la lista de cada una y cuántos objetos tiene.

#ifndef PRIMEROS
static u8 *gCounts;

u8 *diyShopCounts(u32 arc, u32 file, HeapID heap)
{
    return gCounts = GFL_ArcSystemReadHeapNew(arc, file, heap);
}
#endif

static BOOL onSale(const u16 *items, int count, u16 item)
{
    for (int i = 0; i < count; i++)
        if (items[i] == item) return TRUE;
    return FALSE;
}

static BOOL inLeague(void) { return ON(LEAGUE) && ZoneData_GetPlaceNameID(zoneId()) == gConfig.leaguePlace; }

// Copia la lista en otra, que tiene sitio para cuatro más. Devuelve cuántos quedan.
static inline __attribute__((always_inline)) int fillShop(u16 *list, const u16 *items, int count, BOOL common, BOOL league)
{
    int n = 0;
    for (int i = 0; i < count; i++)
        if (!ON(LEAGUE) || league || (items[i] != ITEM_FULL_RESTORE && items[i] != ITEM_MAX_ELIXIR)) list[n++] = items[i];
    if (common) {
        if (ON(QUICK_BALLS) && badges() >= 3 && !onSale(list, n, ITEM_QUICK_BALL)) list[n++] = ITEM_QUICK_BALL;
        if (ON(MART_CANDIES) && !onSale(list, n, ITEM_RARE_CANDY)) list[n++] = ITEM_RARE_CANDY;
        if (league && !onSale(list, n, ITEM_FULL_RESTORE)) list[n++] = ITEM_FULL_RESTORE;
        if (league && !onSale(list, n, ITEM_MAX_ELIXIR)) list[n++] = ITEM_MAX_ELIXIR;
    }
    return n;
}

#ifdef PRIMEROS
// Las listas están en el programa: mientras una tienda está abierta, su fila de la tabla apunta aquí. Al abrir otra, la de antes
// vuelve a como estaba, si el juego no ha vuelto a cargar la tabla.
static struct {
    u16 *before;
    u16 list[36];
    u8 count, index;
} gShop;

__attribute__((used)) BOOL diyShopList(u32 index)
{
    if (gShop.before && gShopLists[gShop.index] == gShop.list) {
        gShopLists[gShop.index] = gShop.before;
        gShopCounts[gShop.index] = gShop.count;
    }
    int count = gShopCounts[index], n = count <= 32 ? fillShop(gShop.list, gShopLists[index], count, index < 6, inLeague()) : 0;
    if (n) {
        gShop.before = gShopLists[index];
        gShop.count = count;
        gShop.index = index;
        gShopLists[index] = gShop.list;
        gShopCounts[index] = n;
    }
    return Item_IsMachine(gShopLists[index][0]);
}

// Donde el juego mira si el primer objeto es una MT. El número de la tienda está en r4.
__attribute__((naked)) void diyShopOpen(void)
{
    asm("push {r3, lr}\n mov r0, r4\n bl diyShopList\n pop {r3, pc}");
}
#else
u16 *diyShopItems(u32 arc, u32 file, HeapID heap)
{
    u16 *items = hackArcRead(arc, file, heap);
    int count = gCounts[file];
    BOOL common = file < 6, league = inLeague();
    u16 *list = GFL_HeapAllocate(heap, (count + 5) * sizeof(u16), FALSE, "diy", 1);
    int n = fillShop(list, items, count, common, league);
    if (!n) { GFL_HeapFree(list); return items; }
    gCounts[file] = n;
    GFL_HeapFree(items);
    return list;
}
#endif

// ---- Variocolores: los regalos y los Huevos, con los mismos dieciséis intentos que da el parche a los salvajes.

u32 diyGenPid(u32 id, u16 species, u16 form, u32 sex, u32 ability, u32 rare)
{
    u32 pid = PML_GenPID(id, species, form, sex, ability, rare);
    for (int i = 0; i < 15 && rare == PID_RARE_RANDOM && !PML_UtilPIDIsRare(id, pid); i++)
        pid = PML_GenPID(id, species, form, sex, ability, rare);
    return pid;
}

#ifdef ORIGINAL
// Los salvajes: el juego retoca un bit del número después de sacarlo, así que se repite la función entera.
u32 diyWildPid(const EncounterManager *manager, void *personal, void *param)
{
    u32 pid = FieldEncounter_GenPID(manager, personal, param);
    for (int i = 0; i < 15 && !PML_UtilPIDIsRare(manager->trainerId, pid); i++) pid = FieldEncounter_GenPID(manager, personal, param);
    return pid;
}
#endif

#ifdef PRIMEROS
// Los Huevos: aquí su número sale al azar, sin contar con nada más. El del Entrenador ya está puesto.
void diyEggPid(void *parents, u32 *egg)
{
    Egg_SetPID(parents, egg);
    for (int i = 0; i < 15 && !PML_UtilPIDIsRare(egg[0x30 / 4], egg[0x34 / 4]); i++) Egg_SetPID(parents, egg);
}
#endif

// ---- Huevos: 50 pasos por ciclo y dos ciclos, o uno con Cuerpo Llama o Escudo Magma.

u32 diyEggSteps(u32 steps) { return 1311; }

void diyEggCycle(PokemonParty *party)
{
    for (int i = 0; i < PokemonParty_GetPkmCount(party); i++) {
        PartyPkm *mon = PokemonParty_GetPkm(party, i);
        if (get(mon, PKM_PARAM_IS_EGG) && get(mon, PKM_PARAM_HAPPINESS) > 2) PokemonParty_SetParam(mon, PKM_PARAM_HAPPINESS, 2);
    }
    PokemonParty_UtilUpdateHatchSteps(party);
}

// ---- Curaciones tras el rival. Cada objeto del rival, de la mochila o la baya que se come, da un crédito de su nivel, del 1 al 5.

static int medicine(u32 item)
{
    // Desde la Poción (17) hasta la Ceniza Sagrada (44) y las bayas desde la Zreza (149) hasta la Zidra (158).
    static const u8 potions[] = { 1, 1, 1, 1, 1, 1, 5, 4, 3, 2, 2, 4, 5, 1, 2, 2, 2, 1, 3, 1, 5, 2, 3, 3, 4, 2, 1, 5 };
    static const u8 berries[] = { 1, 1, 1, 1, 1, 2, 1, 1, 2, 2 };
    if (item >= 17 && item <= 44) return potions[item - 17];
    if (item >= 149 && item <= 158) return berries[item - 149];
    return item == ITEM_OLD_GATEAU || item == ITEM_CASTELIACONE ? 2 : item == ITEM_SWEET_HEART ? 1 : 0;
}

u32 diyUseItem(void *flow, void *mon, u32 item, u32 param, u32 slot)
{
    int level = medicine(item);
    if (level) {
        void *main = *(void **)flow;
        if (GetClientIDFromMonID(GetMonID(mon)) != GetPlayerClientID(main)) gBattle.credits[level]++;
        else
            for (int i = level; i < 6; i++)
                if (gBattle.credits[i]) { gBattle.credits[i]--; break; }
    }
    return UseBagItem(flow, mon, item, param, slot);
}

// Un Pokémon gasta el objeto que lleva. Las bayas que solo curan al que las lleva (Higog, 159, a Pabaya, 163) valen como la Zidra.
void diyHeldItem(void *flow, void *mon, u32 item, u32 consume)
{
    u32 held = GetBattleMonHeldItem(mon);
    int level = held >= 159 && held <= 163 ? 2 : medicine(held);
    if (level && !IsAllyClientID(GetClientIDFromMonID(GetMonID(mon)), GetPlayerClientID(*(void **)flow))) gBattle.credits[level]++;
    hackChangeHeldItem(flow, mon, item, consume);
}

static int refuse(BattleBagWork *work, const u16 *text)
{
    GFL_StringBufLoadString(work->stringBuf, text);
    BattleBagBmp_OpenMessage(work);
    work->nextSequence = BATTLE_BAG_STATE_CLOSE_MESSAGE;
    return BATTLE_BAG_STATE_PRINT_MESSAGE;
}

#ifndef ORIGINAL
// En Normal y en Desafío, el parche quita la mochila contra entrenadores. Con esta opción se abre, pero solo para curar.
BOOL diyBagEnabled(void *mainModule) { return IsBagEnabled(mainModule); }
#endif

int diyBattleBag(BattleBagWork *work)
{
#ifndef ORIGINAL
    if (ON(HEALING) && gBattle.trainer && !medicine(work->param->item) && hackNoBag()) return refuse(work, txtOnlyHealing);
#endif
    if (work->pocket == BATTLE_BAG_POCKET_BALLS) {
        if (ON(NUZLOCKE) && gBattle.blocked) return refuse(work, txtSpent);
    } else if (ON(HEALING) && medicine(work->param->item)) {
        int i = medicine(work->param->item);
        while (i < 6 && !gBattle.credits[i]) i++;
        if (i == 6) return refuse(work, txtHealing);
    }
    return BattleBagMain_CheckUse(work);
}

// ---- Nuzlocke y muerte permanente. Empiezan con las primeras Poké Balls.

static BOOL active(void)
{
    if (*var(VAR_ACTIVE)) return TRUE;
    BagSave *bag = GameData_GetBag(game());
    BOOL has = FALSE;
    for (u16 i = ITEM_MASTER_BALL; i <= ITEM_CHERISH_BALL && !has; i++) has = BagSave_CheckAmount(bag, i, 1, HEAPID_TAIL(4));
    if (has) *var(VAR_ACTIVE) = 1;
    return has;
}

static BOOL spent(u32 zone) { return *var(VAR_ZONES + (zone >> 4)) >> (zone & 15) & 1; }
static u32 zoneOf(u32 place) { return place < PLACES ? gConfig.zone[place] : NO_ZONE; }

static BOOL familyOwned(u32 species)
{
    if (species > SPECIES) return FALSE;
    PokemonDexSave *dex = GameData_GetPokedex(game());
    u16 *family = GFL_ArcSystemReadHeapNewRange(ARC_TRADES, gConfig.tradeOffer + 1, HEAPID_TAIL(4), 0, sizeof(((Tables *)0)->family));
    BOOL owned = FALSE;
    for (u32 i = 1; i <= SPECIES && !owned; i++) owned = family[i] == family[species] && PokemonDex_IsCaught(dex, i);
    GFL_HeapFree(family);
    return owned;
}

void diyBattleStart(void *work, GameSystem *gsys, BattleSetup *setup)
{
    EventBattleCall_Setup(work, gsys, setup);
    u8 *clear = (u8 *)&gBattle;
    for (u32 i = 0; i < sizeof gBattle; i++) clear[i] = 0;
    gBattle.trainer = setup->battleType == BTL_TYPE_TRAINER;
    if (!active() || !ON(NUZLOCKE) || setup->battleType != BTL_TYPE_WILD) return;
    u32 zone = zoneOf(ZoneData_GetPlaceNameID(zoneId()));
    if (zone == NO_ZONE) return;
    PartyPkm *wild = PokemonParty_GetPkm(setup->party[1], 0);
    BOOL shiny = PokemonParty_IsRare(wild);
    gBattle.zone = zone;
    gBattle.blocked = spent(zone) && !shiny;
    gBattle.counts = !spent(zone) && !shiny && setup->battleStyle == BTL_STYLE_SINGLE;
    gBattle.duplicate = ON(DUPLICATES) && familyOwned(get(wild, PKM_PARAM_SPECIES));
}

// Junto al nombre del lugar, si aún da captura. Solo donde salen Pokémon salvajes.
StringBuf *diyPlaceBuffer(u32 size, HeapID heap) { return GFL_StringBufCreate(48, heap); }

void diyPlaceName(PlaceSign *sign)
{
    sign->count = 0;
    PlaceName_LoadMessage(sign);
    if (!sign->count) return;
    u32 zone = zoneOf(ZoneData_GetPlaceNameID(sign->zone));
    if (zone >= gConfig.wildZones || !active()) return;
    for (const u16 *c = spent(zone) ? txtGone : txtFree; *c != 0xFFFF; c++) GFL_StringBufAppend(sign->name, *c);
    sign->count = GFL_StringBufGetCharCount(sign->name);
}

static void bury(GameData *data)
{
    PokemonParty *party = GameData_GetParty(data);
    BoxSaveAccessor *boxes = GameData_GetBoxSaveAccessor(data);
    int count = PokemonParty_GetPkmCount(party), alive = 0, dead = 0;
    for (int i = 0; i < count; i++) {
        PartyPkm *mon = PokemonParty_GetPkm(party, i);
        if (get(mon, PKM_PARAM_IS_EGG)) continue;
        if (get(mon, PKM_PARAM_HP)) alive++;
        else dead++;
    }
    if (!dead) return;
    if (!alive) OS_ResetSystem(0);
    for (int i = count - 1; i >= 0; i--) {
        PartyPkm *mon = PokemonParty_GetPkm(party, i);
        if (get(mon, PKM_PARAM_IS_EGG) || get(mon, PKM_PARAM_HP)) continue;
        u32 item = get(mon, PKM_PARAM_ITEM);
        if (item && !(item >= ITEM_GREET_MAIL && item <= ITEM_BRIDGE_MAIL_M) &&
            BagSave_AddItem(GameData_GetBag(data), item, 1, HEAPID_TAIL(4))) PokemonParty_SetParam(mon, PKM_PARAM_ITEM, 0);
        BoxPkm *box = PokemonParty_GetBoxPkm(mon);
        if (BoxSaveAccessor_InsertPkmCore(boxes, DEAD_BOX, box)) {
            StringBuf *name = GFL_StringBufCreate(16, HEAPID_TAIL(4));
            GFL_StringBufLoadString(name, txtDead);
            getBoxNameFromStringBuffer(boxes, DEAD_BOX, name);
            GFL_StringBufFree(name);
        } else if (!BoxSaveAccessor_InsertPkm(boxes, box)) {
            continue;
        }
        PokemonParty_RemovePkm(party, i);
    }
}

void diyBattleEnd(BattleCall *call, GameData *data)
{
    EventBattleCall_SyncGameDataOnReturn(call, data);
    u32 type = call->setup->battleType;
    if (type != BTL_TYPE_WILD && type != BTL_TYPE_TRAINER) return;
    if (gBattle.counts && (RESULT(call->setup) == BATTLE_RESULT_CAPTURE || !gBattle.duplicate))
        *var(VAR_ZONES + (gBattle.zone >> 4)) |= 1 << (gBattle.zone & 15);
    if (ON(PERMADEATH) && active()) bury(data);
}

// ---- Mochila inicial y Viales

void diyBagInit(BagSave *bag)
{
    BagSave_Init(bag);
    BagItem *medicines = bag->medicine;
    if (ON(STARTING_CANDIES)) { medicines->item = ITEM_RARE_CANDY; medicines->count = 999; medicines++; }
    if (ON(VIALS)) { medicines->item = VIAL; medicines->count = VIAL_COUNT; }
    if (ON(HEART_SCALES)) { bag->items[0].item = ITEM_HEART_SCALE; bag->items[0].count = 999; }
}

void diyHealParty(PokemonParty *party)
{
    PokemonParty_RecoverAll(party);
    BagSave *bag = GameData_GetBag(game());
    int have = BagSave_GetItemCountByID(bag, VIAL, HEAPID_TAIL(4));
    if (have < VIAL_COUNT) BagSave_AddItem(bag, VIAL, VIAL_COUNT - have, HEAPID_TAIL(4));
}

static BOOL needsHealing(PokemonParty *party)
{
    for (int i = 0; i < PokemonParty_GetPkmCount(party); i++) {
        PartyPkm *mon = PokemonParty_GetPkm(party, i);
        if (get(mon, PKM_PARAM_IS_EGG)) continue;
        if (get(mon, PKM_PARAM_HP) < get(mon, PKM_PARAM_MAX_HP) || get(mon, PKM_PARAM_STATUS)) return TRUE;
        for (int m = 0; m < 4; m++)
            if (get(mon, PKM_PARAM_MOVE1 + m) && get(mon, PKM_PARAM_MOVE1_PP + m) < get(mon, PKM_PARAM_MOVE1_MAX_PP + m)) return TRUE;
    }
    return FALSE;
}

static void useVial(ItemMenuWork *work)
{
    PokemonParty *party = GameData_GetParty(work->gameData);
    BOOL needed = needsHealing(party);
    if (needed) {
        PokemonParty_RecoverAll(party);
        ItemMenu_SubItem(work, 1);
        GFL_SoundSEPlay(SEQ_SE_RECOVERY);
    }
    GFL_StringBufLoadString(MENU_TEXT(work), needed ? txtVial : txtNoNeed);
    MENU_STATE(work) = ItemMenu_StateShowMessage;
}

// La mochila llama a la función que hay en la fila que se le dice de su tabla: la de los Viales cae más allá, aquí. El
// relleno la pone a un número entero de filas: la tabla del parche empieza en una dirección acabada en 4 o en C, y la del
// juego en 0, o en 4 en Negro y Blanco.
#if defined(ORIGINAL) && !defined(PRIMEROS)
#define PADDING 2
#else
#define PADDING 1
#endif
__attribute__((aligned(8), used)) static const struct { u32 padding[PADDING]; u16 item, count; void (*use)(ItemMenuWork *); } gVialUse = { { 0 }, VIAL, 1, useVial };

s32 diyFieldUse(u32 item)
{
    if (item == VIAL) return ((u32)&gVialUse.item - (u32)hackFieldUses) >> 3;
    return ItemMenu_FindFieldUse(item);
}

// ---- Intercambios prodigiosos. La especie sale de la partida y del número de intercambio: reiniciar no la cambia.

static u32 roll(u32 *seed)
{
    *seed = *seed * 1103515245 + 24691;
    return *seed >> 16;
}

static BOOL offered(const Tables *t, u32 i, u32 level) { return t->level[i] && t->level[i] <= level && level < t->evolves[i]; }

static void fillOffer(FieldTradeOfferData *offer, HeapID heap)
{
    u32 count = badges(), done = *var(VAR_TRADES), trainer = getIDAsUInt(GetGameDataPlayerInfo(game()));
    offer->species = 0;
    if (count > 8) count = 8;
    if (done >= 2 * count) return;
    u32 level = gConfig.caps[count - 1], seed = trainer ^ (done * 0x9E3779B9);
    Tables *t = GFL_ArcSystemReadHeapNew(ARC_TRADES, gConfig.tradeOffer + 1, heap);
    PokemonDexSave *dex = GameData_GetPokedex(game());
    // Las familias que ya se han tenido, un bit cada una.
    static u8 owned[(SPECIES >> 3) + 1];
    for (u32 i = 0; i < sizeof owned; i++) owned[i] = 0;
    for (u32 i = 1; i <= SPECIES; i++)
        if (PokemonDex_IsCaught(dex, i)) owned[t->family[i] >> 3] |= 1 << (t->family[i] & 7);
#define OWNED(i) (owned[t->family[i] >> 3] >> (t->family[i] & 7) & 1)
    BOOL fresh = FALSE;
    for (u32 i = 1; i <= SPECIES && !fresh; i++) fresh = offered(t, i, level) && !OWNED(i);
    // Dos vueltas: la primera suma los pesos y la segunda elige.
    u32 goal = 0, total = 0;
    for (int pass = 0; pass < 2; pass++) {
        if (pass) {
            if (!total) break;
            roll(&seed); roll(&seed);
            goal = ((roll(&seed) << 15) ^ roll(&seed)) % total;
        }
        for (u32 i = 1; i <= SPECIES; i++) {
            if (!offered(t, i, level) || (fresh && OWNED(i))) continue;
            u32 weight = 20 + (count - 1) * t->tier[i];
            if (!pass) total += weight;
            else if (goal < weight) { offer->species = i; break; }
            else goal -= weight;
        }
    }
    GFL_HeapFree(t);
    offer->level = level;
    for (int i = 0; i < 6; i++) offer->ivs[i] = roll(&seed) & 31;
    offer->abilitySlot = roll(&seed) & 1;
    offer->nature = roll(&seed) % 25;
    offer->nicknameMessageId = gConfig.tradeNameFirst + (trainer + done * 37) % gConfig.tradeNameCount;
}

FieldTradeInput *diyTradePreview(HeapID heap, u32 index)
{
    FieldTradeInput *input = FieldTradeInput_Create(heap, index);
    if (index == gConfig.tradeOffer) fillOffer(input->offerData, heap);
#ifdef PRIMEROS
    if (index == gConfig.tradeOffer) *var(VAR_OFFERED) = input->offerData->species != 0;
#endif
    return input;
}

FieldTradeInput *diyTradeStart(HeapID heap, u32 index)
{
    FieldTradeInput *input = diyTradePreview(heap, index);
    if (index == gConfig.tradeOffer) (*var(VAR_TRADES))++;
    return input;
}

#ifdef ORIGINAL
// ---- MO sin enseñarlas. El parche ya lo trae. En Teselia no piden medalla.

// La MO que enseña el movimiento, o la MT de Destello, si está en la mochila.
static u16 machineFor(u16 move)
{
    u16 first = move == MOVE_FLASH ? ITEM_TM01 : ITEM_HM01, last = move == MOVE_FLASH ? ITEM_TM92 : ITEM_HM06;
    for (u16 item = first; item <= last; item++)
        if (PML_ItemGetTMMoveID(item) == move) return BagSave_GetItemCountByID(GameData_GetBag(game()), item, HEAPID_TAIL(4)) ? item : 0;
    return 0;
}

// El primero del equipo que lo sabe; si nadie lo sabe, el primero que puede aprenderlo teniendo la máquina; si no, 6.
u32 diyPartyWithMove(GameData *data, u16 move)
{
    PokemonParty *party = GameData_GetParty(data);
    u32 count = PokemonParty_GetPkmCount(party), able = PARTY_SIZE;
    u16 item = machineFor(move);
    for (u32 i = 0; i < count; i++) {
        PartyPkm *mon = PokemonParty_GetPkm(party, i);
        if (get(mon, PKM_PARAM_IS_EGG)) continue;
        for (int m = 0; m < 4; m++)
            if (get(mon, PKM_PARAM_MOVE1 + m) == move) return i;
        if (item && able == PARTY_SIZE && canPkmLearnTM_Wrapper(mon, PML_ItemGetTMBitMask(item))) able = i;
    }
    return able;
}

// Los guiones preguntan Pokémon a Pokémon, y se quedan con el primero que diga que sí.
BOOL diyKnowsMove(PartyPkm *mon, u16 move)
{
    u32 slot = diyPartyWithMove(game(), move);
    return slot < PARTY_SIZE && PokemonParty_GetPkm(GameData_GetParty(game()), slot) == mon;
}

// Volar y Destello no se usan hablando con nada: donde sirven, ocupan en el menú del Pokémon el sitio de un movimiento suyo que no
// se usa fuera de combate.
static PokemonListWork *gList;

void diyListMenu(PokemonListWork *work, PokemonListMenu *menu, const u32 *items)
{
    gList = work;
    PokemonListMenu_SetItems(work, menu, items);
}

static u16 listMove(PartyPkm *mon, u32 slot)
{
    u32 flags = LIST_FLAGS(gList);
    u16 move = flags & 1 << HM_EVENT_FLY ? MOVE_FLY : flags & 1 << HM_EVENT_FLASH ? MOVE_FLASH : 0, item;
    if (!move || get(mon, PKM_PARAM_IS_EGG)) return 0;
    u32 first = 4;
    for (u32 m = 0; m < 4; m++) {
        if (get(mon, PKM_PARAM_MOVE1 + m) == move) return 0;
        if (first == 4 && !PokemonList_GetHMResult(mon, m)) first = m;
    }
    return slot == first && (item = machineFor(move)) && canPkmLearnTM_Wrapper(mon, PML_ItemGetTMBitMask(item)) ? move : 0;
}

u32 diyListResult(PartyPkm *mon, u8 slot)
{
    u32 result = PokemonList_GetHMResult(mon, slot);
    if (result) return result;
    u16 move = listMove(mon, slot);
    return move == MOVE_FLY ? PARTY_LIST_RESULT_FLY : move == MOVE_FLASH ? PARTY_LIST_RESULT_FLASH : result;
}

// El nombre que sale en el menú. Al usar un objeto, los movimientos son los suyos.
u32 diyListMove(PartyPkm *mon, PkmField field, void *data)
{
    u32 slot = field - PKM_PARAM_MOVE1;
    u16 move = LIST_MODE(gList) == PARTY_LIST_MODE_USE_ITEM || PokemonList_GetHMResult(mon, slot) ? 0 : listMove(mon, slot);
    return move ? move : PokemonParty_GetParam(mon, field, data);
}
#endif
