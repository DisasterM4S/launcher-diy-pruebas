; MO sin enseñarlas en Rojo, Azul y Amarillo. Compilar.py lo ensambla con los símbolos de cada edición.
; Replaces the call to GetMonFieldMoves: after the moves that the Pokémon knows come those of the HMs in the Bag that it
; can learn, with their badge, where they are of use. The menu has room for four.
SECTION "Moves", ROMX[$7D00], BANK[1]
Moves::
	call GetMonFieldMoves
	ld a, [wCurSpecies]
	push af
	ld a, [wWhichPokemon]
	ld c, a
	ld b, 0
	ld hl, wPartySpecies
	add hl, bc
	ld a, [hl]
	ld [wCurSpecies], a
	call GetMonHeader
	pop af
	ld [wCurSpecies], a
	ld hl, .machines
.next
	ld a, [hli] ; item, 0 at the end
	and a
	ret z
	ld b, a
	ld a, [hli] ; bit of the badge
	ld c, a
	ld a, [hli] ; bit of the learnset
	ld d, a
	ld a, [hli] ; name
	ld e, a
	push hl
	call .add
	pop hl
	jr .next

.add
	ld a, [wNumFieldMoves]
	cp 4
	ret nc
	ld a, [wObtainedBadges]
	and c
	ret z
	ld a, [wMonHLearnset + 6]
	and d
	ret z
	ld a, e
	cp 2 ; Fly: outside
	jr nz, .notFly
	push de
	push bc
	call CheckIfInOutsideMap
	pop bc
	pop de
	ret nz
.notFly
	ld a, e
	cp 6 ; Flash: in the dark
	jr nz, .notFlash
	ld a, [wMapPalOffset]
	and a
	ret z
.notFlash
	ld hl, wFieldMoves
	ld c, 4
.known
	ld a, [hli]
	cp e
	ret z
	dec c
	jr nz, .known
	push de
	call IsItemInBag
	pop de
	ret z
	ld hl, wNumFieldMoves
	ld c, [hl]
	inc [hl]
	ld b, 0
	ld hl, wFieldMoves
	add hl, bc
	ld [hl], e
	ld a, e
	cp 5 ; Strength is longer than the others
	ret nz
	ld hl, wFieldMovesLeftmostXCoord
	ld a, [hl]
	cp $0A
	ret c
	ld [hl], $0A
	ret

.machines
	db $C4, 1 << 1, 1 << 2, 1 ; Cut
	db $C6, 1 << 4, 1 << 4, 4 ; Surf
	db $C5, 1 << 2, 1 << 3, 2 ; Fly
	db $C8, 1 << 0, 1 << 6, 6 ; Flash
	db $C7, 1 << 3, 1 << 5, 5 ; Strength
	db 0
