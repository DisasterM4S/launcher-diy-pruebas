// MO sin enseñarlas en Rubí, Zafiro, Esmeralda, Rojo Fuego y Verde Hoja. Compilar.py lo compila con los símbolos de cada juego.
// Each function replaces the one of the game with the same name.
typedef unsigned char u8;
typedef unsigned short u16;
typedef unsigned int u32;
typedef struct { u8 data[100]; } Mon;
typedef struct { u8 (*use)(void); u32 message; } FieldMove;

enum { SPECIES = 11, HELD_ITEM = 12, MOVE_1 = 13, IS_EGG = 45, PARTY = 6 };

extern Mon gPlayerParty[PARTY];
extern u16 gSpecialVar_Result, gSpecialVar_0x8004;
extern u32 GetMonData(Mon *mon, int field, void *data);
extern u8 MonKnowsMove(Mon *mon, u16 move);
extern u32 CanMonLearnTMHM(Mon *mon, u8 machine);
extern u8 CheckBagHasItem(u16 item, u16 count);
extern u8 FlagGet(u16 flag);
extern u8 ItemIsMail(u16 item);
extern u16 ScriptReadHalfword(void *script);
extern u8 TestPlayerAvatarFlags(u8 flags);
extern u32 gPostMenuFieldCallback, FIELD_CALLBACK;
extern const u16 sFieldMoves[];
extern const FieldMove sFieldMoveCursorCallbacks[];

// The moves of the HMs, in order.
static const u16 machines[8] = { 15, 19, 57, 70, 148, 249, 127, 291 };

// Whether the HM of the move is in the Bag and the Pokémon can learn it.
static int could_use(Mon *mon, u16 move)
{
    for (int i = 0; i < 8; i++)
        if (machines[i] == move)
            return CheckBagHasItem(339 + i, 1) && CanMonLearnTMHM(mon, 50 + i);
    return 0;
}

// The Pokémon of the party that knows the move or, failing that, the one that could use its HM. PARTY if there is none.
static int user(u16 move)
{
    for (int able = 0; able < 2; able++)
        for (int i = 0; i < PARTY; i++)
        {
            Mon *mon = &gPlayerParty[i];
            if (!GetMonData(mon, SPECIES, 0))
                break;
            if (!GetMonData(mon, IS_EGG, 0) && (able ? could_use(mon, move) : MonKnowsMove(mon, move)))
                return i;
        }
    return PARTY;
}

__attribute__((section(".text.a"))) int ScrCmd_checkpartymove(void *script)
{
    int i = user(ScriptReadHalfword(script));
    gSpecialVar_Result = i;
    if (i < PARTY)
        gSpecialVar_0x8004 = GetMonData(&gPlayerParty[i], SPECIES, 0);
    return 0;
}

__attribute__((section(".text.b"))) int PartyHasMonWithSurf(void)
{
    return !TestPlayerAvatarFlags(8) && user(57) < PARTY;
}

// The field moves of a Pokémon: those it knows and then those of the HMs it could use right here, up to four in all.
static int field_moves(Mon *mon, u8 *list)
{
    int count = 0;
    for (int i = 0; i < 4; i++)
    {
        u16 move = GetMonData(mon, MOVE_1 + i, 0);
        for (int j = 0; j < MOVES; j++)
            if (sFieldMoves[j] == move)
            {
                list[count++] = FIRST + j;
                break;
            }
    }
    for (int j = 0; j < HMS && count < 4; j++)
    {
        if (!FlagGet(BADGES + j) || MonKnowsMove(mon, sFieldMoves[j]) || !could_use(mon, sFieldMoves[j]))
            continue;
        u32 menu = gPostMenuFieldCallback, field = FIELD_CALLBACK;
        if (sFieldMoveCursorCallbacks[j].use() == 1)
            list[count++] = FIRST + j;
        gPostMenuFieldCallback = menu;
        FIELD_CALLBACK = field;
    }
    return count;
}

#ifdef RUBY
extern u8 sPokeMenuOptionsNo, sPokeMenuOptionsOrder[8], gLastFieldPokeMenuOpened;

__attribute__((section(".text.c"))) void Menu(void)
{
    Mon *mon = &gPlayerParty[gLastFieldPokeMenuOpened];
    u8 *list = sPokeMenuOptionsOrder;
    int egg = GetMonData(mon, IS_EGG, 0), count = egg ? 0 : field_moves(mon, list);
    list[count++] = 0; // summary
    if (egg || GetMonData(&gPlayerParty[1], SPECIES, 0))
        list[count++] = 1; // switch
    if (!egg)
        list[count++] = ItemIsMail(GetMonData(mon, HELD_ITEM, 0)) ? 7 : 2;
    list[count++] = 3; // cancel
    sPokeMenuOptionsNo = count;
}
#else
extern struct { u8 head[15], actions[8], count; } *sPartyMenuInternal;
extern u8 InBattlePike(void);

__attribute__((section(".text.c"))) void Menu(Mon *party, u8 slot)
{
    Mon *mon = &party[slot];
    u8 *list = sPartyMenuInternal->actions;
    int count = 1;
    list[0] = 0; // summary
    count += field_moves(mon, list + 1);
#ifdef EMERALD
    if (!InBattlePike())
#endif
    {
        if (GetMonData(&party[1], SPECIES, 0))
            list[count++] = 1; // switch
        list[count++] = ItemIsMail(GetMonData(mon, HELD_ITEM, 0)) ? 6 : 3;
    }
    list[count++] = 2; // cancel
    sPartyMenuInternal->count = count;
}
#endif
