// Tipos y funciones del juego que usa diy.c. Las cabeceras son las de pret/pokeplatinum.
#include <nitro.h>
#include "generated/items.h"
#include "constants/fieldmap.h"
#include "generated/moves.h"
#include "generated/pokemon_data_params.h"
#include "constants/battle.h"
#include "constants/items.h"
#include "applications/party_menu/defs.h"
#include "applications/party_menu/main.h"
#include "bag.h"
#include "battle/battle_context.h"
#include "battle/battle_lib.h"
#include "battle/battle_system.h"
#include "battle_sub_menus/battle_bag.h"
#include "battle_sub_menus/battle_bag_utils.h"
#include "field/field_system.h"
#include "field_battle_data_transfer.h"
#include "field_overworld_state.h"
#include "field_script_context.h"
#include "field_task.h"
#include "heap.h"
#include "item.h"
#include "map_header.h"
#include "math_util.h"
#include "party.h"
#include "pc_boxes.h"
#include "pokedex.h"
#include "pokemon.h"
#include "save_player.h"
#include "savedata/save_table.h"
#include "string_gf.h"
#include "system_flags.h"
#include "trainer_info.h"
#include "vars_flags.h"
#include "message.h"
#include "narc.h"
#include "generated/text_banks.h"
#include "overlay006/npc_trade.h"
#include "overlay005/daycare.h"
#include "overlay005/map_name_popup.h"
#include "font.h"
#include "text.h"

enum { TASK_STATE_CLEAR_ERROR_MESSAGE = 8, TASK_STATE_AWAITING_TEXT_FINISH = 9 };

#undef LARGEST_POCKET_SIZE
#define LARGEST_POCKET_SIZE 165
#include "applications/bag/defs.h"
#include "applications/bag/main.h"

SaveData *SaveData_Ptr(void);
void SoftReset(int parameter);
void Sound_PlayEffect(u16 effect);
#ifdef JUEGO_HG
void Shop_Start(FieldTask *task, FieldSystem *fs, u16 *items, int type, BOOL count, int unused1, int unused2);
void NPCTrade_CreateMon(Pokemon *mon, NPCTradeMon *trade, u32 level, u32 id, u32 map, u32 met, enum HeapID heap);
#else
void Shop_Start(FieldTask *task, FieldSystem *fs, u16 *items, u8 type, BOOL count);
void NPCTrade_CreateMon(Pokemon *mon, NPCTradeMon *trade, u32 level, u32 id, enum HeapID heap, u32 map);
#endif
void FieldSystem_StartBattleProcess(FieldSystem *fs, FieldBattleDTO *dto);
void Party_HealAllMembers(Party *party);
// Funciones internas de otros archivos del juego.
int Party_GetEggCyclesToSubtract(Party *party);
u8 GetContextMenuEntriesForPartyMon(PartyMenuApplication *app, u8 *entries);
u8 GetFieldMoveIndex(u16 move);
void PartyMenu_SetKnownFieldMove(PartyMenuApplication *app, u16 move, u8 entry);
void UseBagItem(BattleSystem *bs, u16 item, u16 category, enum HeapID heap);
void BattleBagText_DisplayMessage(BattleBag *bag);
u8 TryUseItem(BattleBag *bag);
BOOL UseItemInBag(BagController *controller, u16 item);
u16 ScriptContext_ReadHalfWord(ScriptContext *ctx);
u16 *FieldSystem_GetVarPointer(FieldSystem *fs, u16 id);
u16 FieldSystem_TryGetVar(FieldSystem *fs, u16 id);
#define ScriptContext_GetVarPointer(ctx) FieldSystem_GetVarPointer((ctx)->fieldSystem, ScriptContext_ReadHalfWord(ctx))
#define ScriptContext_GetVar(ctx) FieldSystem_TryGetVar((ctx)->fieldSystem, ScriptContext_ReadHalfWord(ctx))
void MapNamePopUp_PrintMapName(MapNamePopUp *popup, const String *name);

#ifdef JUEGO_DP
// Diamante y Perla numeran uno menos los datos del Pokémon desde el mote, y su menú del equipo es 4 bytes más corto.
#define MON_DATA_NICKNAME_STRING 118
#define MON_DATA_STATUS 159
#define MON_DATA_HP 162
#define MON_DATA_MAX_HP 163
#define PARTY_SLOT(app) (((u8 *)(app))[0xB25])
#define TRADE_NAMES_BANK 326
#undef MAP_HEADER_COUNT
#define MAP_HEADER_COUNT 559
#elif defined(JUEGO_HG)
// HeartGold comparte los números de los datos del Pokémon, pero sus estructuras cambian de sitio.
#define PARTY_SLOT(app) (((u8 *)(app))[0xC65])
#define PARTY_OF(app) (**(Party ***)((u8 *)(app) + 0x654))
#define TRADE_NAMES_BANK 200
#define MSG_NARC 27
#undef MAP_HEADER_COUNT
#define MAP_HEADER_COUNT 540
#undef MAX_NPC_TRADES
#define MAX_NPC_TRADES 13
#define SAVE_OF(fs) (*(SaveData **)((u8 *)(fs) + 0xC))
#define MAP_OF(fs) (**(u32 **)((u8 *)(fs) + 0x20))
#define MEDICINE_OF(bag) ((BagItem *)((u8 *)(bag) + 0x520))
#define OPPONENT_ITEM(ctx, attacker) (((u16 *)((u8 *)(ctx) + 0x3D6))[(attacker) >> 1])
#define USED_COUNT(app) (*(u16 *)((u8 *)(app) + 0x680))
#define USED_TEXT(app) (*(String **)((u8 *)(app) + 0x5E4))
#define POPUP_LABEL(popup) (*(u32 *)((u8 *)(popup) + 0x18))
#define POPUP_WINDOW(popup) ((Window *)((u8 *)(popup) + 0x20))
#define BAG_TEXT(bag) (*(String **)((u8 *)(bag) + 0x18))
#define BAG_STATE(bag) (((u8 *)(bag))[0x114B])
#define BAG_POCKET(bag) (((u8 *)(bag))[0x114D])
#define BAG_ITEM(bag) (*(u16 *)(*(u8 **)(bag) + 0x1C))
#else
#define PARTY_SLOT(app) ((app)->currPartySlot)
#define TRADE_NAMES_BANK TEXT_BANK_NPC_TRADE_NAMES
#endif

#ifndef JUEGO_HG
#define PARTY_OF(app) ((app)->partyMenu->party)
#define MSG_NARC NARC_INDEX_MSGDATA__PL_MSG
#define SAVE_OF(fs) ((fs)->saveData)
#define MAP_OF(fs) ((fs)->location->mapHeaderID)
#define MEDICINE_OF(bag) ((bag)->medicine)
#define OPPONENT_ITEM(ctx, attacker) ((ctx)->aiContext.usedItem[(attacker) >> 1])
#define USED_COUNT(app) ((app)->selectedItemCount)
#define USED_TEXT(app) ((app)->stringBuffer)
#define POPUP_LABEL(popup) ((popup)->entryID)
#define POPUP_WINDOW(popup) (&(popup)->window)
#define BAG_TEXT(bag) ((bag)->string)
#define BAG_STATE(bag) ((bag)->queuedState)
#define BAG_POCKET(bag) ((bag)->currentBattlePocket)
#define BAG_ITEM(bag) ((bag)->context->selectedBattleBagItem)
#endif
