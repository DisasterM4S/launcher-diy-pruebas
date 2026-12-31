; MO sin enseñarlas en Oro, Plata y Cristal. Compilar.py lo ensambla con los símbolos de cada edición.
SECTION "Overworld", ROMX[$7C00], BANK[3]
; Replaces the start of CheckPartyMove (move in d): when nobody knows the move of an HM that is in the pack, the first
; Pokémon that can learn it will do. The badge is asked for elsewhere.
PartyMove::
	call .original
	ret nc
	ld hl, .moves
	ld e, 0
.find
	ld a, [hli]
	and a
	jr z, .no
	cp d
	jr z, .found
	inc e
	jr .find
.found
	ld d, 0
	ld hl, wTMsHMs + 50
	add hl, de
	ld a, [hl]
	and a
	jr z, .no
	ld a, [wCurSpecies]
	push af
	ld d, e
	ld e, 0
.party
	ld c, e
	ld b, 0
	ld hl, wPartySpecies
	add hl, bc
	ld a, [hl]
	and a
	jr z, .nobody
	cp -1
	jr z, .nobody
	cp EGG
	jr z, .skip
	call CanLearn
	jr c, .yes
.skip
	inc e
	jr .party
.nobody
	pop af
	ld [wCurSpecies], a
.no
	scf
	ret
.yes
	pop af
	ld [wCurSpecies], a
	ld a, e
	ld [wCurPartyMon], a
	xor a
	ret
.original
	ld e, 0
	xor a
	jp CheckPartyMove + 3
.moves
	db $0F, $13, $39, $46, $94, $FA, $7F, 0 ; Cut, Fly, Surf, Strength, Flash, Whirlpool, Waterfall

MACRO can_learn
; Carry when the species in a learns the HM in d, from 0.
	ld [wCurSpecies], a
	call GetBaseData
	ld hl, wBaseTMHM + 6
	ld a, d
	add 2
	cp 8
	jr c, .byte
	inc hl
	sub 8
.byte
	ld b, a
	inc b
	ld a, [hl]
.shift
	rrca
	dec b
	jr nz, .shift
	ret
ENDM

CanLearn:
	can_learn

SECTION "Menu", ROMX[$7D00], BANK[9]
; Replaces the entry "STATS" of the menu of a Pokémon: before it come Fly outside and Flash in caves, towers and ruins. The other
; HMs are used by talking to the obstacle.
Menu::
	ld a, [wLinkMode]
	and a
	jr nz, .stats
	ld a, [wEnvironment]
	call CheckOutdoorMap
	ld de, $0102 ; HM and entry of the menu
	ld b, 1 << 5
	jr z, .chosen
	ld a, [wEnvironment]
	cp 3 ; a building
	jr z, .stats
	cp 6 ; a gate
	jr z, .stats
	ld de, $0406
	ld b, 1 << 0
.chosen
	ld a, [wJohtoBadges]
	and b
	jr z, .stats
	ld a, [wMonSubmenuCount]
	cp 4
	jr nc, .stats
	ld hl, wMonSubmenuItems
	ld c, 4
.known
	ld a, [hli]
	cp e
	jr z, .stats
	dec c
	jr nz, .known
	push de
	ld e, d
	ld d, 0
	ld hl, wTMsHMs + 50
	add hl, de
	ld a, [hl]
	pop de
	and a
	jr z, .stats
	ld a, [wCurSpecies]
	push af
	ld a, [wCurPartySpecies]
	call CanLearnToo
	pop bc
	ld a, b
	ld [wCurSpecies], a
	jr nc, .stats
	ld a, e
	call AddMonMenuItem
.stats
	ld a, MONMENUITEM_STATS
	jp AddMonMenuItem

CanLearnToo:
	can_learn
