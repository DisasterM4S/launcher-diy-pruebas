; DllBattle.cro, Pokémon Y USA. Assemble at CRO offset 0xCD3B0 (after the level cap bridge at 0xCD380).
; Same routines as OmegaRubyHealing.s with the offsets of Y: hooks at 0x4B28 (target), 0xF9D8 (repeat),
; 0x2E7AC (announce), 0x2E85C, 0x2E8A0 and 0x2EA24 (spend, stub 0x3B4) and 0x669E0 (execute; the refusal
; skips 0x194 bytes, as in Omega Ruby). The credit table lives past the original BSS end (0x660918).
; r0 to check_credit is an item ID. It returns -1 for unrestricted objects.
; Medicine has a level from 1 (Potion, Antidote...) to 5 (Full Restore, Max Revive). Each item the
; opponent uses adds one credit of its level; the player may spend a credit on medicine of that level
; or lower, taking the lowest credit that is enough. Credits are bytes 1-5 of the table at 0x6610E0.
b confirm_target
b confirm_repeat
b announce_use
b spend_item
b execute_item
heal_on:
    ; Patched to 0 when only the Nuzlocke ball lock is wanted: medicine is then unrestricted.
    .word 1

confirm_target:
    ; r4 is the item and r5 the command menu of the Pokémon choosing.
    push {r0, r1, r2, r3, ip, lr}
    mov r0, r4
    mov r1, r5
    bl check_reserved
    cmp r0, #0
    pop {r0, r1, r2, r3, ip, lr}
    beq #0x4c84
    ldr r0, [r5, #0xc8]
    b #0x4b2c

confirm_repeat:
    ; Last used item: r5 is the item and r4 the command menu.
    push {r0, r1, r2, r3, ip, lr}
    mov r0, r5
    mov r1, r4
    bl check_reserved
    cmp r0, #0
    pop {r0, r1, r2, r3, ip, lr}
    beq #0xfb30
    add r1, r0, r2
    b #0xf9dc

check_reserved:
    ; Credit left after the items already chosen by the other Pokémon this
    ; turn. Command words sit at +0xF4; an item command has type 2 in bits
    ; 0-6 and the item ID in bits 7-16. +0xBC holds the number of Pokémon the
    ; player commands and +0xBD the one choosing now. Every other restricted
    ; item queued this turn takes one credit. Returns 0 to refuse.
    push {r4, r5, r6, lr}
    mov r4, r1
    mov r5, r0
    bl check_credit
    cmn r0, #1
    beq reserved_done
    mov r6, r0
    ldrb r2, [r4, #0xbc]
    ldrb r3, [r4, #0xbd]
    cmp r2, #6
    movhi r2, #6
reserved_next:
    subs r2, r2, #1
    bmi reserved_left
    cmp r2, r3
    beq reserved_next
    add r1, r4, r2, lsl #2
    ldr r1, [r1, #0xf4]
    and ip, r1, #0x7f
    cmp ip, #2
    bne reserved_next
    lsl r1, r1, #15
    lsr r0, r1, #22
    bl credit_level
    cmp r0, #0
    subne r6, r6, #1
    b reserved_next
reserved_left:
    movs r0, r6
    movlt r0, #0
reserved_done:
    pop {r4, r5, r6, pc}

announce_use:
    ; The server has dispatched the item and is about to announce its use.
    ; r8 identifies the acting party. Odd parties are on the opposing side.
    tst r8, #1
    beq announce
    push {r0, r1, lr}
    mov r0, r5
    bl credit_level
    cmp r0, #0
    beq announce_pop
    ldr r1, =0x006610e0
    ldrb lr, [r1, r0]
    cmp lr, #255
    addlo lr, lr, #1
    strblo lr, [r1, r0]
announce_pop:
    pop {r0, r1, lr}
announce:
    b #0x6b5e0

spend_item:
    ; The game calls the real inventory decrement only for a consumed item.
    ; Spend the lowest credit of the item's level or higher.
    push {r0, r1, r2, lr}
    mov r0, r1
    bl credit_level
    cmp r0, #0
    beq spend_done
    ldr r1, =0x006610e0
spend_find:
    cmp r0, #6
    bhs spend_done
    ldrb r2, [r1, r0]
    cmp r2, #0
    subne r2, r2, #1
    strbne r2, [r1, r0]
    bne spend_done
    add r0, r0, #1
    b spend_find
spend_done:
    pop {r0, r1, r2, lr}
    b #0x3b4

execute_item:
    ; Check again before dispatch in case several commands were queued.
    ldrb ip, [r2, #0x19]
    cmp ip, #5
    bhi launch
    push {r0, r1, lr}
    mov r0, r3
    bl check_credit
    cmp r0, #0
    pop {r0, r1, lr}
    addeq lr, lr, #0x194
    bxeq lr
launch:
    b #0x2e61c

check_credit:
    ; Poké Balls (1-16, 492-500, 576) are refused while Launcher DIY sets the
    ; byte at the start of the credit table (no item uses ID 0). Medicine
    ; returns the credits of its level and above. Changes only r0 and r1.
    cmp r0, #17
    blo ball
    cmp r0, #492
    blo medicine
    cmp r0, #500
    bls ball
    cmp r0, #576
    beq ball
medicine:
    push {r2, lr}
    bl credit_level
    cmp r0, #0
    mvneq r0, #0
    popeq {r2, pc}
    ldr r1, =0x006610e0
    add r1, r1, r0
    rsb r2, r0, #6
    mov r0, #0
sum:
    ldrb lr, [r1], #1
    add r0, r0, lr
    subs r2, r2, #1
    bne sum
    cmp r0, #255
    movhi r0, #255
    pop {r2, pc}
ball:
    cmp r0, #0
    beq unrestricted
    ldr r1, =0x006610e0
    ldrb r0, [r1]
    cmp r0, #0
    movne r0, #0
    bxne lr
unrestricted:
    mvn r0, #0
    bx lr

credit_level:
    ; Level of restricted medicine, 0 when the rule is off or the item is free. Changes r0 and r1.
    ldr r1, heal_on
    cmp r1, #0
    moveq r0, #0
    bxeq lr
level_of:
    ; Item r0 to its medicine level from the table, 0 when absent. Keeps r1-r3.
    push {r1, r2, r3, lr}
    adr r1, levels
    mov r2, #43
level_next:
    subs r2, r2, #1
    movmi r0, #0
    bmi level_done
    ldrh r3, [r1], #2
    lsl lr, r3, #20
    cmp r0, lr, lsr #20
    bne level_next
    lsr r0, r3, #12
level_done:
    pop {r1, r2, r3, pc}

levels:
    ; Level in bits 12-15, item ID in bits 0-11.
    ; 1: Potion, Antidote, Burn Heal, Ice Heal, Awakening, Paralyze Heal, Fresh Water, Energy Powder,
    ;    Heal Powder, Berry Juice, Sweet Heart, Cheri, Chesto, Pecha, Rawst, Aspear, Oran, Persim.
    .short 0x1011, 0x1012, 0x1013, 0x1014, 0x1015, 0x1016, 0x101e, 0x1022, 0x1024, 0x102b, 0x1086
    .short 0x1095, 0x1096, 0x1097, 0x1098, 0x1099, 0x109b, 0x109c
    ; 2: Super Potion, Full Heal, Soda Pop, Lemonade, Moomoo Milk, Ether, Lava Cookie, Old Gateau,
    ;    Leppa, Lum, Sitrus, Rage Candy Bar, Casteliacone, Lumiose Galette, Shalour Sable.
    .short 0x201a, 0x201b, 0x201f, 0x2020, 0x2021, 0x2026, 0x202a, 0x2036, 0x209a, 0x209d, 0x209e
    .short 0x21f8, 0x224f, 0x22c4, 0x22c5
    ; 3: Hyper Potion, Energy Root, Max Ether, Elixir.
    .short 0x3019, 0x3023, 0x3027, 0x3028
    ; 4: Max Potion, Max Elixir, Revive, Revival Herb.
    .short 0x4018, 0x4029, 0x401c, 0x4025
    ; 5: Full Restore, Max Revive.
    .short 0x5017, 0x501d
    .align 2

; reset
; Static battle return hook at 0x3C7430 (ldr r0, [r4, #0x18]). Assemble at 0x13c9e0, in the unreached
; function that also holds the permadeath routines (PokemonYPermadeath.s).
push {r0-r3}
mrs r3, cpsr
ldr r0, =0x006610e0
mov r1, #0
mov r2, #178
clear:
str r1, [r0], #4
subs r2, r2, #1
bne clear
msr cpsr_f, r3
pop {r0-r3}
ldr r0, [r4, #0x18]
b #0x3c7434
