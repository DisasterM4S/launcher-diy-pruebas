@ Pokemon Y: field moves without teaching them (MO sin ensenarlas).
@ Field check, assembled at 0x13cb00 (unreached code in static code.bin).
@ r0: Pokemon, r1: move. For the six Kalos field machines, look for the item in
@ the bag and use the TM/HM compatibility check; other moves use the original
@ learned-move check (0x4a1ab0).
field_check:
    adr r2, table
loop:
    ldrh r3, [r2], #2
    cmp r3, #0
    beq #0x4a1ab0
    cmp r3, r1
    ldrh r3, [r2], #2
    bne loop
    push {r4, r5, r6, lr}
    sub sp, sp, #8
    mov r4, r0
    mov r5, r3
    ldr r0, global
    ldr r0, [r0]
    cmp r0, #0
    beq fail
    ldr r0, [r0, #0xc]
    cmp r0, #0
    beq fail
    ldr r0, [r0, #0x1c]
    cmp r0, #0
    beq fail
    ldr r0, [r0]
    cmp r0, #0
    beq fail
    add r0, r0, #0x2d4
    mov r1, r5
    mov r2, sp
    bl #0x4af5ac            @ find bag entry by item
    cmp r0, #0
    beq fail
    ldrh r1, [r0]
    cmp r1, r5
    bne fail
    ldrh r0, [r0, #2]
    cmp r0, #0
    beq fail
    mov r0, r5
    bl #0x39f530            @ item -> machine index
    mov r1, r0
    mov r0, r4
    bl #0x399328            @ machine compatibility
    b done
fail:
    mov r0, #0
done:
    add sp, sp, #8
    pop {r4, r5, r6, pc}
global:
    .word 0x005ae748
table:
    @ move, item: Cut, Fly, Surf, Strength, Waterfall (HM01-05), Rock Smash (TM94).
    .short 0x000f, 0x01a4, 0x0013, 0x01a5, 0x0039, 0x01a6, 0x0046, 0x01a7
    .short 0x007f, 0x01a8, 0x00f9, 0x026b, 0x0000, 0x0000

@ DllPokeList.cro, assembled at 0x106b0: party menu entry i -> move.
@ Entry 0 is a virtual Fly; learned Fly is hidden to avoid a duplicate.
menu:
    push {r4, r5, r6, lr}
    mov r4, r0
    cmp r1, #0
    bne learned
    mov r5, #0x13
    b check
learned:
    sub r1, r1, #1
    bl #0x604               @ original: get move
    mov r5, r0
    cmp r5, #0x13
    beq none
    cmp r5, #0
    beq none
check:
    mov r0, r4
    mov r1, r5
    ldr ip, field
    blx ip
    cmp r0, #0
    movne r0, r5
    pop {r4, r5, r6, pc}
none:
    mov r0, #0
    pop {r4, r5, r6, pc}
field:
    .word 0x0013cb00
