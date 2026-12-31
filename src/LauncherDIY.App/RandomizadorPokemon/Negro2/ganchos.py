"""Dónde se engancha cada función de diy.c: (opciones, overlay o -1, dirección, tipo, función del juego, función de diy.c)."""

# Funciones y tablas del propio parche (Boundless Black 2 v1.1.0), que no están en la descompilación: (dirección, es función).
PARCHE = {
    'hackArcRead': (0x0221AAF4, True),    # Lee un archivo: lo usa para la lista de objetos de las tiendas.
    'hackBagEnabled': (0x0221B080, True),  # Si se puede abrir la mochila en el combate.
    'hackNoBag': (0x0221B030, True),      # Si la dificultad la prohíbe contra entrenadores.
    'hackChangeHeldItem': (0x01FFF20C, True),  # Gasta el objeto que lleva un Pokémon, con los efectos que añade el parche.
    'hackFieldUses': (0x022215BC, False),  # Objetos que se usan desde la mochila.
}

# Funciones internas del juego con el mismo nombre en varios overlays: el overlay que interesa.
ELEGIR = {}

GANCHOS = [
    ('LEVEL', -1, 0x02215714, 'saltar', None, 'diyLevelCap'),
    ('FixedBattleStyle', 167, 0x02199AD0, 'uno', 'Config_GetBattleStyle'),
    ('FixedBattleStyle', 167, 0x0219BDCE, 'uno', 'Config_GetBattleStyle'),
    ('ShinyRate', 12, 0x021572E0, 'bl', 'PML_GenPID', 'diyGenPid'),
    ('ShinyRate', 36, 0x021BE27E, 'bl', 'PML_GenPID', 'diyGenPid'),
    ('FastEggs', 36, 0x02182304, 'bl', 'PassPower_ApplyHatch', 'diyEggSteps'),
    ('FastEggs', 36, 0x02182318, 'bl', 'PokemonParty_UtilUpdateHatchSteps', 'diyEggCycle'),
    ('MartRareCandies QuickBalls LeagueRules', 36, 0x021AC754, 'bl', 'GFL_ArcSystemReadHeapNew', 'diyShopCounts'),
    ('MartRareCandies QuickBalls LeagueRules', 36, 0x021AC77C, 'bl', 'hackArcRead', 'diyShopItems'),
    ('HealingAfterOpponent NuzlockeAssist', 286, 0x021F63F4, 'bl', 'BattleBagMain_CheckUse', 'diyBattleBag'),
    ('HealingAfterOpponent', 168, 0x021E0316, 'bl', 'hackBagEnabled', 'diyBagEnabled'),
    ('HealingAfterOpponent', 167, 0x021A08B8, 'bl', 'UseBagItem', 'diyUseItem'),
    ('HealingAfterOpponent', 167, 0x021A5C86, 'bl', 'hackChangeHeldItem', 'diyHeldItem'),
    ('HealingAfterOpponent NuzlockeAssist Permadeath', 12, 0x02168504, 'bl', 'EventBattleCall_Setup', 'diyBattleStart'),
    ('HealingAfterOpponent NuzlockeAssist Permadeath', 12, 0x02168756, 'bl', 'EventBattleCall_Setup', 'diyBattleStart'),
    ('NuzlockeAssist Permadeath', 12, 0x02168CEE, 'bl', 'EventBattleCall_SyncGameDataOnReturn', 'diyBattleEnd'),
    ('NuzlockeAssist', 36, 0x021B57E8, 'bl', 'PlaceName_LoadMessage', 'diyPlaceName'),
    ('NuzlockeAssist', 36, 0x021B5A50, 'bl', 'GFL_StringBufCreate', 'diyPlaceBuffer'),
    ('HeartScales Vials', -1, 0x0208F294, 'puntero', 'BagSave_Init', 'diyBagInit'),
    ('HeartScales Vials', 279, 0x021E8BF6, 'bl', 'BagSave_Init', 'diyBagInit'),
    ('Vials', 12, 0x0215627C, 'bl', 'PokemonParty_RecoverAll', 'diyHealParty'),
    ('Vials', 142, 0x0219A59C, 'bl', 'ItemMenu_FindFieldUse', 'diyFieldUse'),
    ('Vials', 142, 0x0219A5AA, 'bl', 'ItemMenu_FindFieldUse', 'diyFieldUse'),
    ('WonderTrades', 33, 0x0217A8AC, 'bl', 'FieldTradeInput_Create', 'diyTradeStart'),
    ('WonderTrades', 36, 0x021AF89E, 'bl', 'FieldTradeInput_Create', 'diyTradePreview'),
]

# Negro 2 y Blanco 2 sin el parche: los mismos sitios. Donde el parche llama a una función suya, el juego llama a esta.
ORIGINAL = {
    0x021AC77C: 'GFL_ArcSystemReadHeapNew',
    0x021A5C86: 'ServerControl_ChangeHeldItem',
}
# El límite de nivel lo pone DiyPokemonLevelCapDs, y la mochila siempre se puede abrir.
SIN_PARCHE = {0x02215714, 0x021E0316}
SOLO_ORIGINAL = [
    ('ShinyRate', 36, 0x021A0E04, 'bl', 'FieldEncounter_GenPID', 'diyWildPid'),
    ('FieldHms', 36, 0x021828FC, 'bl', 'GameData_FindPartyPkmByMove', 'diyPartyWithMove'),
    ('FieldHms', 36, 0x02182ED8, 'bl', 'GameData_FindPartyPkmByMove', 'diyPartyWithMove'),
    ('FieldHms', 12, 0x021568A4, 'bl', 'CheckPokemonMoveLearned_NonEgg', 'diyKnowsMove'),
    ('FieldHms', 165, 0x0219FB5C, 'bl', 'PokemonListMenu_SetItems', 'diyListMenu'),
    ('FieldHms', 165, 0x0219FCE2, 'bl', 'PokemonList_GetHMResult', 'diyListResult'),
    ('FieldHms', 165, 0x0219D5AA, 'bl', 'PokemonList_GetHMResult', 'diyListResult'),
    ('FieldHms', 165, 0x0219FE24, 'bl', 'PokemonParty_GetParam', 'diyListMove'),
]


def del_juego():
    """Los ganchos de Negro 2 original."""
    iguales = [g[:4] + (ORIGINAL.get(g[2], g[4]),) + g[5:] for g in GANCHOS if g[2] not in SIN_PARCHE]
    return iguales + SOLO_ORIGINAL


# Negro y Blanco, que no tienen descompilación: la misma función de Negro 2, encontrada comparando el código. Nombre -> (overlay o -1,
# clase, dirección en Negro, dirección en Blanco). La clase es 't' (Thumb), 'a' (ARM) o 'd' (datos).
PRIMEROS = {
    'BagSave_AddItem': (-1, 't', 0x02007E50, 0x02007E50),
    'BagSave_SubItem': (-1, 't', 0x02007F1C, 0x02007F1C),
    'BagSave_CheckAmount': (-1, 't', 0x02007F68, 0x02007F68),
    'BagSave_GetItemCountByID': (-1, 't', 0x02007FB8, 0x02007FB8),
    'BagSave_Init': (-1, 't', 0x02007CB8, 0x02007CB8),
    'BoxSaveAccessor_InsertPkm': (-1, 't', 0x020074D8, 0x020074D8),
    'BoxSaveAccessor_InsertPkmCore': (-1, 't', 0x0200752C, 0x0200752C),
    'getBoxNameFromStringBuffer': (-1, 't', 0x02007898, 0x02007898),
    'EventWork_FlagGet': (-1, 't', 0x020142E8, 0x02014304),
    'EventWork_GetWorkPtr': (-1, 't', 0x020143CC, 0x020143E8),
    'GFL_ArcSystemReadHeapNew': (-1, 'a', 0x02048F60, 0x02048F78),
    'GFL_ArcSystemReadHeapNewRange': (-1, 'a', 0x02048F88, 0x02048FA0),
    'GFL_HeapAllocate': (-1, 'a', 0x02030734, 0x0203074C),
    'GFL_HeapFree': (-1, 'a', 0x020307B0, 0x020307C8),
    'GFL_StringBufAppend': (-1, 'a', 0x02045AFC, 0x02045B14),
    'GFL_StringBufCreate': (-1, 'a', 0x020457B0, 0x020457C8),
    'GFL_StringBufFree': (-1, 'a', 0x02045808, 0x02045820),
    'GFL_StringBufGetCharCount': (-1, 'a', 0x020458F8, 0x02045910),
    'GFL_StringBufLoadString': (-1, 'a', 0x02045924, 0x0204593C),
    'OS_ResetSystem': (-1, 'a', 0x02087BCC, 0x02087BE4),
    'GFL_SoundSEPlay': (-1, 't', 0x020061E4, 0x020061E4),
    'GSYS_GetGameData': (-1, 't', 0x020120F4, 0x020120F4),
    'GameData_GetBag': (-1, 't', 0x0201292C, 0x0201292C),
    'GameData_GetBoxSaveAccessor': (-1, 't', 0x0201293C, 0x0201293C),
    'GameData_GetEventWork': (-1, 't', 0x0201296C, 0x0201296C),
    'GameData_GetParty': (-1, 't', 0x02012934, 0x02012934),
    'GameData_GetPlayerState': (-1, 't', 0x020127A4, 0x020127A4),
    'GameData_GetPokedex': (-1, 't', 0x0200CA1C, 0x0200CA1C),
    'GetGameDataPlayerInfo': (-1, 't', 0x02012944, 0x02012944),
    'getTrainerCardDataBlkAddress': (-1, 't', 0x02012F08, 0x02012F08),
    'getBadgeCount': (-1, 't', 0x0200C258, 0x0200C258),
    'getIDAsUInt': (-1, 't', 0x02008530, 0x02008530),
    'PlayerState_GetZoneID': (-1, 't', 0x02012AC8, 0x02012AC8),
    'PokemonDex_IsCaught': (-1, 't', 0x0200CED4, 0x0200CED4),
    'ZoneData_GetPlaceNameID': (-1, 't', 0x02013E4C, 0x02013E68),
    'PML_GenPID': (-1, 't', 0x020186C8, 0x020186E4),
    'PML_UtilPIDIsRare': (-1, 't', 0x02017ED8, 0x02017EF4),
    'PokemonParty_GetBoxPkm': (-1, 't', 0x020185F4, 0x02018610),
    'PokemonParty_GetParam': (-1, 't', 0x02017E1C, 0x02017E38),
    'PokemonParty_SetParam': (-1, 't', 0x02017E40, 0x02017E5C),
    'PokemonParty_GetPkm': (-1, 't', 0x0201AB28, 0x0201AB44),
    'PokemonParty_GetPkmCount': (-1, 't', 0x0201AA18, 0x0201AA34),
    'PokemonParty_IsRare': (-1, 't', 0x02017EAC, 0x02017EC8),
    'PokemonParty_RecoverAll': (-1, 't', 0x0201BA34, 0x0201BA50),
    'PokemonParty_RemovePkm': (-1, 't', 0x0201A9C8, 0x0201A9E4),
    'Config_GetBattleStyle': (-1, 't', 0x020083C8, 0x020083C8),
    'PassPower_ApplyHatch': (-1, 't', 0x02010FF4, 0x02010FF4),
    'Item_IsMachine': (-1, 't', 0x02021288, 0x020212A4),
    'g_GameSystem': (-1, 'd', 0x02146248, 0x02146268),
    'PokemonParty_UtilUpdateHatchSteps': (21, 't', 0x0218AA74, 0x0218AA94),
    'FieldTradeInput_Create': (21, 't', 0x021CBFB0, 0x021CBFC8),
    'FieldEncounter_GenPID': (21, 't', 0x021A9D30, 0x021A9D50),
    'PlaceName_LoadMessage': (21, 't', 0x021BCAB0, 0x021BCAC8),
    'Egg_SetPID': (21, 't', 0x021C4024, 0x021C403C),
    'gShopLists': (21, 'd', 0x021DE1A8, 0x021DE1C8),
    'gShopCounts': (21, 'd', 0x021D95DE, 0x021D95F6),
    'GetBattleMonHeldItem': (93, 't', 0x021D5B40, 0x021D5B60),
    'GetClientIDFromMonID': (93, 't', 0x021B8DDC, 0x021B8DFC),
    'GetMonID': (93, 't', 0x021D5440, 0x021D5460),
    'GetPlayerClientID': (93, 't', 0x021B8FF4, 0x021B9014),
    'IsAllyClientID': (93, 't', 0x021B902C, 0x021B904C),
    'UseBagItem': (93, 't', 0x021CB730, 0x021CB750),
    'ServerControl_ChangeHeldItem': (93, 't', 0x021C2250, 0x021C2270),
    'BattleBagBmp_OpenMessage': (197, 't', 0x0220B904, 0x0220B924),
    'BattleBagMain_CheckUse': (197, 't', 0x0220D11C, 0x0220D13C),
    'ItemMenu_FindFieldUse': (70, 't', 0x021B6EC8, 0x021B6EE8),
    'ItemMenu_StateShowMessage': (70, 't', 0x021B6AD8, 0x021B6AF8),
    'ItemMenu_SubItem': (70, 't', 0x021B7D20, 0x021B7D40),
    'sItemMenuFieldUses': (70, 'd', 0x021BB9C4, 0x021BB9E4),
    'PML_ItemGetTMMoveID': (-1, 't', 0x020212B0, 0x020212CC),
    'PML_ItemGetTMBitMask': (-1, 't', 0x0202130C, 0x02021328),
    'canPkmLearnTM_Wrapper': (-1, 't', 0x020188AC, 0x020188C8),
    'GameData_FindPartyPkmByMove': (21, 't', 0x0218B630, 0x0218B650),
    'CheckPokemonMoveLearned_NonEgg': (10, 't', 0x0215B500, 0x0215B520),
    'PokemonListMenu_SetItems': (91, 't', 0x021BBC04, 0x021BBC24),
    'PokemonList_GetHMResult': (91, 't', 0x021B99E4, 0x021B9A04),
    'EventBattleCall_Setup': (10, 't', 0x0216F02C, 0x0216F04C),
    'EventBattleCall_SyncGameDataOnReturn': (10, 't', 0x0216EFF0, 0x0216F010),
}

# (opciones, overlay o -1, dirección en Negro, dirección en Blanco, tipo, función del juego, función de diy.c)
GANCHOS_PRIMEROS = [
    ('FixedBattleStyle', 93, 0x021B6310, 0x021B6330, 'uno', 'Config_GetBattleStyle'),
    ('FixedBattleStyle', 93, 0x021B85CC, 0x021B85EC, 'uno', 'Config_GetBattleStyle'),
    ('ShinyRate', 10, 0x0215C43C, 0x0215C45C, 'bl', 'PML_GenPID', 'diyGenPid'),
    ('ShinyRate', 21, 0x021C39B8, 0x021C39D0, 'bl', 'Egg_SetPID', 'diyEggPid'),
    ('ShinyRate', 21, 0x021A96D4, 0x021A96F4, 'bl', 'FieldEncounter_GenPID', 'diyWildPid'),
    ('FastEggs', 21, 0x0218AAE8, 0x0218AB08, 'bl', 'PassPower_ApplyHatch', 'diyEggSteps'),
    ('FastEggs', 21, 0x0218AAFC, 0x0218AB1C, 'bl', 'PokemonParty_UtilUpdateHatchSteps', 'diyEggCycle'),
    ('MartRareCandies QuickBalls LeagueRules', 21, 0x021B3910, 0x021B3930, 'bl', 'Item_IsMachine', 'diyShopOpen'),
    ('HealingAfterOpponent NuzlockeAssist', 197, 0x0220D0C4, 0x0220D0E4, 'bl', 'BattleBagMain_CheckUse', 'diyBattleBag'),
    ('HealingAfterOpponent', 93, 0x021BCE20, 0x021BCE40, 'bl', 'UseBagItem', 'diyUseItem'),
    ('HealingAfterOpponent', 93, 0x021C21D6, 0x021C21F6, 'bl', 'ServerControl_ChangeHeldItem', 'diyHeldItem'),
    ('HealingAfterOpponent NuzlockeAssist Permadeath', 10, 0x0216E6D4, 0x0216E6F4, 'bl', 'EventBattleCall_Setup', 'diyBattleStart'),
    ('HealingAfterOpponent NuzlockeAssist Permadeath', 10, 0x0216E88C, 0x0216E8AC, 'bl', 'EventBattleCall_Setup', 'diyBattleStart'),
    ('NuzlockeAssist Permadeath', 10, 0x0216EC8C, 0x0216ECAC, 'bl', 'EventBattleCall_SyncGameDataOnReturn', 'diyBattleEnd'),
    ('NuzlockeAssist', 21, 0x021BCCA2, 0x021BCCBA, 'bl', 'PlaceName_LoadMessage', 'diyPlaceName'),
    ('NuzlockeAssist', 21, 0x021BD014, 0x021BD02C, 'bl', 'GFL_StringBufCreate', 'diyPlaceBuffer'),
    ('HeartScales Vials', -1, 0x0209DB5C, 0x0209DB74, 'puntero', 'BagSave_Init', 'diyBagInit'),
    ('Vials', 10, 0x0215B5B4, 0x0215B5D4, 'bl', 'PokemonParty_RecoverAll', 'diyHealParty'),
    ('Vials', 70, 0x021B6FA4, 0x021B6FC4, 'bl', 'ItemMenu_FindFieldUse', 'diyFieldUse'),
    ('Vials', 70, 0x021B6FB4, 0x021B6FD4, 'bl', 'ItemMenu_FindFieldUse', 'diyFieldUse'),
    ('WonderTrades', 21, 0x021CC3D4, 0x021CC3EC, 'bl', 'FieldTradeInput_Create', 'diyTradeStart'),
    ('WonderTrades', 21, 0x021B64D4, 0x021B64F4, 'bl', 'FieldTradeInput_Create', 'diyTradePreview'),
    ('FieldHms', 21, 0x0218B028, 0x0218B048, 'bl', 'GameData_FindPartyPkmByMove', 'diyPartyWithMove'),
    ('FieldHms', 21, 0x0218B5F2, 0x0218B612, 'bl', 'GameData_FindPartyPkmByMove', 'diyPartyWithMove'),
    ('FieldHms', 10, 0x0215BB38, 0x0215BB58, 'bl', 'CheckPokemonMoveLearned_NonEgg', 'diyKnowsMove'),
    ('FieldHms', 91, 0x021BBB00, 0x021BBB20, 'bl', 'PokemonListMenu_SetItems', 'diyListMenu'),
    ('FieldHms', 91, 0x021BBC74, 0x021BBC94, 'bl', 'PokemonList_GetHMResult', 'diyListResult'),
    ('FieldHms', 91, 0x021B9616, 0x021B9636, 'bl', 'PokemonList_GetHMResult', 'diyListResult'),
    ('FieldHms', 91, 0x021BBDAC, 0x021BBDCC, 'bl', 'PokemonParty_GetParam', 'diyListMove'),
]
